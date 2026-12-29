using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AgOpenGPS.Mobile.Core.Guidance
{
    /// <summary>Where the recorded boundary lies relative to the vehicle while driving round.</summary>
    public enum BoundarySide
    {
        /// <summary>The boundary is the path of the antenna.</summary>
        Antenna,
        /// <summary>Half the working width left of the antenna (the left end of the implement).</summary>
        LeftOfImplement,
        /// <summary>Half the working width right of the antenna.</summary>
        RightOfImplement,
    }

    /// <summary>How a boundary is recorded.</summary>
    public enum BoundaryMode
    {
        /// <summary>The path driven along the edge, recorded every metre.</summary>
        Drive,
        /// <summary>Only the corners, marked one by one; joined with straight lines.</summary>
        Corners,
    }

    /// <summary>A named field: its outer boundary and (through <see cref="AbLine.FieldId"/>) its lines.</summary>
    public sealed class Field
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
        /// <summary>Closed outer boundary (the last point connects back to the first). Empty until recorded.</summary>
        public List<TrackPoint> Boundary { get; set; } = new List<TrackPoint>();
        /// <summary>
        /// Inner boundaries: obstacles inside the field (pond, trees, a pole), each a closed outline.
        /// They are not part of the field's area, and their edges count like the field edge.
        /// </summary>
        public List<List<TrackPoint>> Holes { get; set; } = new List<List<TrackPoint>>();

        /// <summary>
        /// A headland line set by hand (width per side, or edited on the map); empty = the headland
        /// width all round from the settings.
        /// </summary>
        public List<TrackPoint> Headland { get; set; } = new List<TrackPoint>();

        public bool HasCustomHeadland => Headland != null && Headland.Count >= 3;

        /// <summary>Crop this season, e.g. "Winter wheat"; empty if not given.</summary>
        public string Crop { get; set; } = "";
        /// <summary>Variety (cultivar) of the crop.</summary>
        public string Variety { get; set; } = "";
        /// <summary>The driver's notes on the field: soil, drainage, owner or lease...</summary>
        public string Note { get; set; } = "";

        public bool HasBoundary => Boundary != null && Boundary.Count >= 3;

        /// <summary>A plane at the first boundary point, or null without a boundary.</summary>
        public LocalPlane CreatePlane() => HasBoundary ? new LocalPlane(Boundary[0].Latitude, Boundary[0].Longitude) : null;

        /// <summary>The obstacles with at least 3 points, on <paramref name="plane"/>.</summary>
        public List<List<GeoPoint>> HolesLocal(LocalPlane plane)
        {
            var list = new List<List<GeoPoint>>();
            if (Holes == null) return list;
            foreach (List<TrackPoint> h in Holes)
                if (h != null && h.Count >= 3) list.Add(h.Select(p => plane.ToLocal(p.Latitude, p.Longitude)).ToList());
            return list;
        }

        /// <summary>The field's shape: the outer boundary minus the obstacles. Null without a boundary.</summary>
        public FieldShape Shape(LocalPlane plane) => !HasBoundary ? null : new FieldShape(BoundaryLocal(plane), HolesLocal(plane))
        {
            CustomHeadland = HasCustomHeadland ? Headland.Select(p => plane.ToLocal(p.Latitude, p.Longitude)).ToList() : null,
        };

        public List<GeoPoint> BoundaryLocal(LocalPlane plane)
        {
            var list = new List<GeoPoint>();
            if (Boundary != null) foreach (TrackPoint p in Boundary) list.Add(plane.ToLocal(p.Latitude, p.Longitude));
            return list;
        }

        /// <summary>
        /// A point inside the field to start from: the centre of area, or (for a crescent-shaped
        /// field whose centre lies outside) the middle of the first edge moved 2 m inwards.
        /// False without a boundary.
        /// </summary>
        public bool TryGetCentre(out double latitude, out double longitude)
        {
            latitude = longitude = double.NaN;
            LocalPlane plane = CreatePlane();
            if (plane == null) return false;
            List<GeoPoint> poly = BoundaryLocal(plane);

            double a = 0, cn = 0, ce = 0;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                double cross = poly[j].Easting * poly[i].Northing - poly[i].Easting * poly[j].Northing;
                a += cross;
                ce += (poly[j].Easting + poly[i].Easting) * cross;
                cn += (poly[j].Northing + poly[i].Northing) * cross;
            }
            var centre = Math.Abs(a) > 1e-9 ? new GeoPoint(cn / (3 * a), ce / (3 * a)) : poly[0];

            if (!Geometry.Contains(poly, centre))
            {
                GeoPoint p0 = poly[0], p1 = poly[1];
                var mid = new GeoPoint((p0.Northing + p1.Northing) / 2, (p0.Easting + p1.Easting) / 2);
                double de = p1.Easting - p0.Easting, dn = p1.Northing - p0.Northing, l = Math.Sqrt(de * de + dn * dn);
                if (l > 1e-9)
                {
                    var right = new GeoPoint(mid.Northing - de / l * 2, mid.Easting + dn / l * 2);
                    var left = new GeoPoint(mid.Northing + de / l * 2, mid.Easting - dn / l * 2);
                    centre = Geometry.Contains(poly, right) ? right : left;
                }
            }
            plane.ToWgs84(centre, out latitude, out longitude);
            return true;
        }

        public double AreaHectares
        {
            get
            {
                LocalPlane plane = CreatePlane();
                return plane == null ? 0 : Shape(plane).Area / 10000.0;
            }
        }
    }

    /// <summary>The saved fields and which one is open, kept in one JSON file.</summary>
    public sealed class FieldStore
    {
        private readonly string _path;
        private readonly object _lock = new object();
        private FieldFile _data = new FieldFile();

        public FieldStore(string path)
        {
            _path = path ?? throw new ArgumentNullException(nameof(path));
            Load();
        }

        public IReadOnlyList<Field> Fields
        {
            get { lock (_lock) return _data.Fields.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList(); }
        }

        public Field Active
        {
            get { lock (_lock) return _data.Fields.FirstOrDefault(f => f.Id == _data.ActiveId); }
        }

        public Field Create(string name)
        {
            lock (_lock)
            {
                var f = new Field { Name = string.IsNullOrWhiteSpace(name) ? NextNameLocked() : name.Trim() };
                _data.Fields.Add(f);
                _data.ActiveId = f.Id;
                Save();
                return f;
            }
        }

        public string NextName()
        {
            lock (_lock) return NextNameLocked();
        }

        private string NextNameLocked()
        {
            for (int i = 1; ; i++)
            {
                string name = "Field " + i;
                if (!_data.Fields.Any(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))) return name;
            }
        }

        public void SetActive(string id)
        {
            lock (_lock)
            {
                _data.ActiveId = _data.Fields.Any(f => f.Id == id) ? id : null;
                Save();
            }
        }

        public void Rename(string id, string name)
        {
            lock (_lock)
            {
                Field f = _data.Fields.FirstOrDefault(x => x.Id == id);
                if (f == null || string.IsNullOrWhiteSpace(name)) return;
                f.Name = name.Trim();
                Save();
            }
        }

        /// <summary>Sets crop, variety and note of a field.</summary>
        public void SetDetails(string id, string crop, string variety, string note)
        {
            lock (_lock)
            {
                Field f = _data.Fields.FirstOrDefault(x => x.Id == id);
                if (f == null) return;
                f.Crop = (crop ?? "").Trim();
                f.Variety = (variety ?? "").Trim();
                f.Note = (note ?? "").Trim();
                Save();
            }
        }

        public void SetBoundary(string id, List<TrackPoint> boundary)
        {
            lock (_lock)
            {
                Field f = _data.Fields.FirstOrDefault(x => x.Id == id);
                if (f == null) return;
                f.Boundary = boundary ?? new List<TrackPoint>();
                Save();
            }
        }

        /// <summary>Sets the field's own headland line, or (null/empty) goes back to the width all round.</summary>
        public void SetHeadland(string id, List<TrackPoint> headland)
        {
            lock (_lock)
            {
                Field f = _data.Fields.FirstOrDefault(x => x.Id == id);
                if (f == null) return;
                f.Headland = headland ?? new List<TrackPoint>();
                Save();
            }
        }

        /// <summary>Replaces the obstacles of a field.</summary>
        public void SetHoles(string id, List<List<TrackPoint>> holes)
        {
            lock (_lock)
            {
                Field f = _data.Fields.FirstOrDefault(x => x.Id == id);
                if (f == null) return;
                f.Holes = holes ?? new List<List<TrackPoint>>();
                Save();
            }
        }

        public void Delete(string id)
        {
            lock (_lock)
            {
                _data.Fields.RemoveAll(f => f.Id == id);
                if (_data.ActiveId == id) _data.ActiveId = null;
                Save();
            }
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_path)) return;
                FieldFile data = JsonSerializer.Deserialize(File.ReadAllText(_path), StoreJson.Default.FieldFile);
                if (data?.Fields != null) _data = data;
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                try { File.Copy(_path, _path + ".bad", true); } catch (IOException) { }
                _data = new FieldFile();
            }
        }

        private void Save()
        {
            string dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_data, StoreJson.Default.FieldFile));
            File.Move(tmp, _path, true);
        }

        internal sealed class FieldFile
        {
            public int Version { get; set; } = 1;
            public string ActiveId { get; set; }
            public List<Field> Fields { get; set; } = new List<Field>();
        }
    }
}
