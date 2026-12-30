using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using AgOpenGPS.Mobile.Core.Guidance;

namespace AgOpenGPS.Mobile.Core
{
    /// <summary>The job log (what was done on the fields) as JSON, for other programs.</summary>
    public static class JobExport
    {
        public const string Type = "CentriranjeJobLog";

        /// <summary>
        /// All jobs with every detail: field, times, area, implement, work type, note, products with
        /// dose and total, spray water, and the track pieces (WGS84 longitude, latitude).
        /// </summary>
        public static string ToJson(IEnumerable<Job> jobs, Func<string, Field> fieldOf, Func<string, List<TrackPiece>> trackOf, DateTime nowUtc)
        {
            var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
            {
                w.WriteStartObject();
                w.WriteString("type", Type);
                w.WriteNumber("version", 1);
                w.WriteString("exported", nowUtc.ToString("o", CultureInfo.InvariantCulture));
                w.WriteStartArray("jobs");
                foreach (Job j in jobs.OrderBy(j => j.StartUtc))
                {
                    w.WriteStartObject();
                    w.WriteString("id", j.Id);
                    w.WriteString("start", j.StartUtc.ToString("o", CultureInfo.InvariantCulture));
                    w.WriteString("end", j.EndUtc.ToString("o", CultureInfo.InvariantCulture));
                    w.WriteNumber("working_s", Math.Round(j.WorkingSeconds));
                    w.WriteNumber("worked_ha", Math.Round(j.Hectares, 4));
                    w.WriteNumber("distance_m", Math.Round(j.WorkingMeters));
                    if (!double.IsNaN(j.AverageSpeedKmh)) w.WriteNumber("speed_kmh", Math.Round(j.AverageSpeedKmh, 1));
                    w.WriteString("work_type", j.WorkType ?? "");
                    w.WriteString("note", j.Note ?? "");

                    w.WriteStartObject("field");
                    w.WriteString("id", j.FieldId ?? "");
                    w.WriteString("name", j.FieldName ?? "");
                    w.WriteString("crop", j.Crop ?? "");
                    Field f = j.FieldId == null ? null : fieldOf?.Invoke(j.FieldId);
                    if (f != null && f.HasBoundary) w.WriteNumber("area_ha", Math.Round(f.AreaHectares, 4));
                    w.WriteEndObject();

                    w.WriteStartObject("implement");
                    w.WriteString("name", j.ImplementName ?? "");
                    w.WriteNumber("width_m", Math.Round(j.ImplementWidth, 3));
                    w.WriteEndObject();

                    if (j.WaterLitersPerHa.HasValue) w.WriteNumber("water_l_per_ha", j.WaterLitersPerHa.Value);
                    w.WriteStartArray("products");
                    foreach (JobInput i in j.Inputs ?? new List<JobInput>())
                    {
                        w.WriteStartObject();
                        w.WriteString("product", i.Product ?? "");
                        w.WriteNumber("dose", i.Dose);
                        w.WriteString("unit", i.Unit ?? "");
                        w.WriteString("target", i.Target ?? "");
                        w.WriteNumber("total", Math.Round(i.Total(j.Hectares), 3));
                        w.WriteString("total_unit", i.TotalUnit);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();

                    w.WriteStartArray("track");
                    foreach (TrackPiece p in trackOf?.Invoke(j.Id) ?? new List<TrackPiece>())
                    {
                        w.WriteStartObject();
                        w.WriteString("start", p.StartUtc.ToString("o", CultureInfo.InvariantCulture));
                        w.WriteString("end", p.EndUtc.ToString("o", CultureInfo.InvariantCulture));
                        w.WriteStartArray("points");
                        foreach (TrackPoint t in p.Points)
                        {
                            w.WriteStartArray();
                            w.WriteNumberValue(Math.Round(t.Longitude, 8));
                            w.WriteNumberValue(Math.Round(t.Latitude, 8));
                            w.WriteEndArray();
                        }
                        w.WriteEndArray();
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
    }
}
