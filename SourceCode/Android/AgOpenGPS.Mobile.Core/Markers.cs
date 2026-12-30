using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using AgOpenGPS.Mobile.Core.Guidance;

namespace AgOpenGPS.Mobile.Core
{
    /// <summary>What a field marker marks (English names; translated where shown).</summary>
    public enum MarkerKind
    {
        Stone,
        WetSpot,
        Pole,
        Drain,
        Other,
    }

    /// <summary>A point in a field to remember and to be warned about: a stone, a wet spot, a pole...</summary>
    public sealed class FieldMarker
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        /// <summary>The field it belongs to; null for a marker set without an open field.</summary>
        public string FieldId { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public MarkerKind Kind { get; set; } = MarkerKind.Stone;
        public string Note { get; set; } = "";
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

        public static string KindName(MarkerKind k)
        {
            switch (k)
            {
                case MarkerKind.Stone: return "Stone";
                case MarkerKind.WetSpot: return "Wet spot";
                case MarkerKind.Pole: return "Pole";
                case MarkerKind.Drain: return "Drain";
                default: return "Other";
            }
        }
    }

    /// <summary>The field markers, in one JSON file. Thread safe.</summary>
    public sealed class MarkerStore
    {
        private readonly string _path;
        private readonly object _lock = new object();
        private MarkerFile _data = new MarkerFile();

        public MarkerStore(string path)
        {
            _path = path;
            Load();
        }

        public IReadOnlyList<FieldMarker> All { get { lock (_lock) return _data.Markers.ToList(); } }

        /// <summary>The markers of a field (null: those set without a field).</summary>
        public IReadOnlyList<FieldMarker> For(string fieldId)
        {
            lock (_lock) return _data.Markers.Where(m => m.FieldId == fieldId).ToList();
        }

        public FieldMarker Add(FieldMarker m)
        {
            lock (_lock)
            {
                m.Note = (m.Note ?? "").Trim();
                _data.Markers.Add(m);
                SaveLocked();
                return m;
            }
        }

        public void Update(string id, MarkerKind kind, string note)
        {
            lock (_lock)
            {
                FieldMarker m = _data.Markers.FirstOrDefault(x => x.Id == id);
                if (m == null) return;
                m.Kind = kind;
                m.Note = (note ?? "").Trim();
                SaveLocked();
            }
        }

        public void Delete(string id)
        {
            lock (_lock)
            {
                _data.Markers.RemoveAll(m => m.Id == id);
                SaveLocked();
            }
        }

        public void DeleteForField(string fieldId)
        {
            lock (_lock)
            {
                _data.Markers.RemoveAll(m => m.FieldId == fieldId);
                SaveLocked();
            }
        }

        private void Load()
        {
            try
            {
                if (_path == null || !File.Exists(_path)) return;
                MarkerFile data = JsonSerializer.Deserialize(File.ReadAllText(_path), MarkerJson.Default.MarkerFile);
                if (data?.Markers != null) _data = data;
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                _data = new MarkerFile();
            }
        }

        private void SaveLocked()
        {
            if (_path == null) return;
            try
            {
                string dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = _path + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(_data, MarkerJson.Default.MarkerFile));
                File.Move(tmp, _path, true);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Storage full or gone: kept in memory, saved with the next change.
            }
        }

        internal sealed class MarkerFile
        {
            public int Version { get; set; } = 1;
            public List<FieldMarker> Markers { get; set; } = new List<FieldMarker>();
        }
    }

    /// <summary>
    /// Warns once when the tractor approaches a marker: within <see cref="WarnMeters"/> and roughly
    /// ahead (or very close, whatever the heading). The same marker warns again only after the
    /// tractor was more than <see cref="RearmMeters"/> away from it.
    /// </summary>
    public sealed class MarkerWatch
    {
        public const double WarnMeters = 15.0;
        public const double CloseMeters = 4.0;
        public const double RearmMeters = 30.0;
        /// <summary>"Ahead" = within this many degrees of the heading.</summary>
        public const double AheadDegrees = 60.0;

        private readonly HashSet<string> _warned = new HashSet<string>();

        /// <summary>The markers to warn about now (each once), nearest first, with their distance.</summary>
        public List<(FieldMarker Marker, double Meters)> Update(IEnumerable<FieldMarker> markers, double latitude, double longitude,
            double headingDeg, double speedKmh)
        {
            var result = new List<(FieldMarker, double)>();
            if (markers == null || double.IsNaN(latitude) || double.IsNaN(longitude)) return result;
            var plane = new LocalPlane(latitude, longitude);
            bool moving = !double.IsNaN(speedKmh) && Math.Abs(speedKmh) >= 0.5;
            foreach (FieldMarker m in markers)
            {
                GeoPoint p = plane.ToLocal(m.Latitude, m.Longitude);
                double d = Math.Sqrt(p.Northing * p.Northing + p.Easting * p.Easting);
                if (d > RearmMeters)
                {
                    _warned.Remove(m.Id);
                    continue;
                }
                if (_warned.Contains(m.Id) || d > WarnMeters || !moving) continue;
                bool ahead = d <= CloseMeters;
                if (!ahead && !double.IsNaN(headingDeg))
                {
                    double bearing = LocalPlane.Wrap360(LocalPlane.ToDeg(Math.Atan2(p.Easting, p.Northing)));
                    ahead = Math.Abs(LocalPlane.AngleDiff(bearing, headingDeg)) <= AheadDegrees;
                }
                if (!ahead) continue;
                _warned.Add(m.Id);
                result.Add((m, d));
            }
            return result.OrderBy(r => r.Item2).ToList();
        }
    }

    /// <summary>How long the rest of a field will take.</summary>
    public static class WorkEstimate
    {
        /// <summary>A job needs this much working time before its own pace is trusted.</summary>
        public const double MinJobSeconds = 300;
        /// <summary>Share of the theoretical rate (speed x width) that is real work: turns, overlaps, stops.</summary>
        public const double FieldEfficiency = 0.8;

        /// <summary>
        /// Hours to work <paramref name="leftHectares"/>: at the current job's own pace once it ran
        /// for 5 minutes, else from the speed and width with typical losses. NaN when it cannot tell
        /// (nothing left, standing still and no job pace).
        /// </summary>
        public static double HoursLeft(double leftHectares, Job current, double speedKmh, double widthMeters)
        {
            if (double.IsNaN(leftHectares) || leftHectares <= 0) return double.NaN;
            double haPerHour = double.NaN;
            if (current != null && current.WorkingSeconds >= MinJobSeconds && current.Hectares > 0)
                haPerHour = current.Hectares / (current.WorkingSeconds / 3600.0);
            else if (!double.IsNaN(speedKmh) && Math.Abs(speedKmh) >= 1 && widthMeters > 0)
                haPerHour = Math.Abs(speedKmh) * widthMeters / 10.0 * FieldEfficiency; // km/h x m / 10 = ha/h
            return double.IsNaN(haPerHour) || haPerHour <= 0 ? double.NaN : leftHectares / haPerHour;
        }

        /// <summary>"1 h 10 min", "25 min", "over 24 h".</summary>
        public static string Format(double hours)
        {
            if (double.IsNaN(hours)) return "";
            if (hours > 24) return "> 24 h";
            int minutes = (int)Math.Round(hours * 60);
            if (minutes < 60) return Math.Max(1, minutes) + " min";
            return (minutes / 60) + " h " + (minutes % 60).ToString("00") + " min";
        }
    }

    // Source-generated serializer: works with Android's trimming, no reflection.
    [JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
    [JsonSerializable(typeof(MarkerStore.MarkerFile))]
    internal partial class MarkerJson : JsonSerializerContext
    {
    }
}
