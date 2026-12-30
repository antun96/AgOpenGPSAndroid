using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace AgOpenGPS.Mobile.Core.Guidance
{
    /// <summary>
    /// ISOXML (ISO 11783-10 task data, TASKDATA.XML): the format of ISOBUS terminals and farm
    /// software. Fields are partfields (PFD) with polygons (PLN): the boundary with its holes,
    /// obstacles and the headland; guidance lines are guidance patterns (GPN, version 4) or
    /// guidance line strings (version 3).
    /// </summary>
    public static class IsoXml
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ISO 11783-10 codes used here.
        private const int PolygonBoundary = 1, PolygonObstacle = 6, PolygonMainfield = 9, PolygonHeadland = 10;
        private const int LineExterior = 1, LineInterior = 2, LineGuidance = 5, LineObstacle = 9;
        private const int PointOther = 2, PointGuidanceA = 6, PointGuidanceB = 7, PointGuidanceCentre = 8, PointGuidance = 9;
        private const int PatternAB = 1, PatternCurve = 3, PatternPivot = 4;

        /// <summary>True when the text looks like ISOXML task data.</summary>
        public static bool IsIsoXml(string text) =>
            text != null && (text.Contains("<ISO11783_TaskData") || text.Contains("<XFC"));

        /// <summary>True when the bytes are a zip file (as task data is often handed over).</summary>
        public static bool IsZip(byte[] data) => data != null && data.Length > 4 && data[0] == 0x50 && data[1] == 0x4B;

        // ---------------------------------------------------------------- import

        /// <summary>Fields from a zip holding TASKDATA.XML (and any files it refers to).</summary>
        public static List<ImportedField> ParseZip(byte[] zip)
        {
            var texts = new List<string>();
            using (var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
                foreach (ZipArchiveEntry e in archive.Entries)
                {
                    if (!e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
                    using (var r = new StreamReader(e.Open(), Encoding.UTF8)) texts.Add(r.ReadToEnd());
                }
            if (!texts.Any(IsIsoXml)) throw new FormatException("No ISOXML task data (TASKDATA.XML) in the zip file");
            return Parse(texts);
        }

        /// <summary>
        /// Fields from TASKDATA.XML and the files it refers to (XFR), given as texts. Fields that come
        /// without a boundary are skipped.
        /// </summary>
        public static List<ImportedField> Parse(IEnumerable<string> xmlTexts)
        {
            var result = new List<ImportedField>();
            bool externalMissing = false;
            int partfields = 0;
            foreach (string text in xmlTexts)
            {
                XDocument doc;
                try { doc = XDocument.Parse(text); }
                catch (System.Xml.XmlException ex) { throw new FormatException("Damaged ISOXML: " + ex.Message); }
                if (doc.Root == null) continue;
                if (doc.Root.Elements("XFR").Any(x => (string)x.Attribute("A") is string a && a.StartsWith("PFD", StringComparison.Ordinal)))
                    externalMissing = true;
                foreach (XElement pfd in doc.Root.Elements("PFD"))
                {
                    partfields++;
                    ImportedField f = ReadPartfield(pfd);
                    if (f != null) result.Add(f);
                }
            }
            if (result.Count == 0)
                throw new FormatException(externalMissing && partfields == 0
                    ? "The fields are in separate files: import the whole TASKDATA folder as a zip file"
                    : "No fields with a boundary in this ISOXML file");
            return result;
        }

        public static List<ImportedField> Parse(string xml) => Parse(new[] { xml });

        private static ImportedField ReadPartfield(XElement pfd)
        {
            var f = new ImportedField { Name = ((string)pfd.Attribute("C") ?? "").Trim() };
            if (f.Name.Length == 0) f.Name = (string)pfd.Attribute("A") ?? "ISOXML";

            List<TrackPoint> outer = null;
            double outerArea = 0;
            foreach (XElement pln in pfd.Elements("PLN"))
            {
                int type = Int(pln, "A");
                foreach (XElement lsg in pln.Elements("LSG"))
                {
                    int lineType = Int(lsg, "A");
                    List<TrackPoint> pts = Points(lsg);
                    if (pts.Count < 3) continue;
                    if ((type == PolygonBoundary || type == PolygonMainfield) && lineType == LineExterior)
                    {
                        // Several exteriors (or a boundary and a mainfield): keep the biggest.
                        double area = new Field { Boundary = pts }.AreaHectares;
                        if (outer == null || area > outerArea) { outer = pts; outerArea = area; }
                    }
                    else if ((type == PolygonBoundary || type == PolygonMainfield) && lineType == LineInterior) f.Holes.Add(pts);
                    else if (type == PolygonObstacle || lineType == LineObstacle) f.Holes.Add(pts);
                    else if (type == PolygonHeadland && lineType == LineInterior) f.Headland = pts; // the inner edge of the headland
                    else if (type == PolygonHeadland && lineType == LineExterior && f.Headland.Count == 0) f.Headland = pts;
                }
            }
            if (outer == null) return null;
            f.Boundary = outer;
            // A headland polygon whose exterior is just the boundary again says nothing: drop it.
            if (f.Headland.Count >= 3 && Math.Abs(new Field { Boundary = f.Headland }.AreaHectares - outerArea) < 1e-4) f.Headland = new List<TrackPoint>();

            // Guidance, version 4: groups of patterns.
            foreach (XElement gpn in pfd.Elements("GGP").SelectMany(g => g.Elements("GPN")))
            {
                AbLine line = ReadPattern(gpn);
                if (line != null) f.Lines.Add(line);
            }
            // Guidance, version 3: guidance line strings right under the partfield.
            foreach (XElement lsg in pfd.Elements("LSG").Where(l => Int(l, "A") == LineGuidance))
            {
                AbLine line = LineFromPoints(Points(lsg), (string)lsg.Attribute("B"), straight: Points(lsg).Count == 2);
                if (line != null) f.Lines.Add(line);
            }
            return f;
        }

        private static AbLine ReadPattern(XElement gpn)
        {
            string name = (string)gpn.Attribute("B");
            int type = Int(gpn, "C");
            List<XElement> pnts = gpn.Elements("LSG").SelectMany(l => l.Elements("PNT")).ToList();
            if (type == PatternPivot)
            {
                XElement c = pnts.FirstOrDefault(p => Int(p, "A") == PointGuidanceCentre) ?? pnts.FirstOrDefault();
                double radius = Num(gpn, "H") / 1000.0; // millimetres
                if (c == null) return null;
                double lat = Num(c, "C"), lon = Num(c, "D");
                XElement onCircle = pnts.FirstOrDefault(p => Int(p, "A") == PointGuidanceA);
                double bLat, bLon;
                if (onCircle != null) { bLat = Num(onCircle, "C"); bLon = Num(onCircle, "D"); }
                else
                {
                    if (!(radius > 1)) return null;
                    new LocalPlane(lat, lon).ToWgs84(new GeoPoint(radius, 0), out bLat, out bLon);
                }
                return new AbLine
                {
                    Name = string.IsNullOrWhiteSpace(name) ? "Pivot" : name.Trim(),
                    Kind = LineKind.Pivot,
                    LatitudeA = lat, LongitudeA = lon, LatitudeB = bLat, LongitudeB = bLon,
                };
            }
            List<TrackPoint> pts = pnts.Select(p => new TrackPoint(Num(p, "C"), Num(p, "D")))
                .Where(p => !double.IsNaN(p.Latitude) && !double.IsNaN(p.Longitude)).ToList();
            if (type == PatternAB || type == 2) // AB, or A+ (A and a heading) given with two points
            {
                XElement a = pnts.FirstOrDefault(p => Int(p, "A") == PointGuidanceA), b = pnts.FirstOrDefault(p => Int(p, "A") == PointGuidanceB);
                if (a != null && b != null)
                    pts = new List<TrackPoint> { new TrackPoint(Num(a, "C"), Num(a, "D")), new TrackPoint(Num(b, "C"), Num(b, "D")) };
                else if (pts.Count > 2) pts = new List<TrackPoint> { pts[0], pts[pts.Count - 1] };
                return LineFromPoints(pts, name, straight: true);
            }
            if (type == PatternCurve) return LineFromPoints(pts, name, straight: pts.Count == 2);
            return null; // spiral and others are not supported
        }

        private static AbLine LineFromPoints(List<TrackPoint> pts, string name, bool straight)
        {
            if (pts.Count < 2) return null;
            return new AbLine
            {
                Name = string.IsNullOrWhiteSpace(name) ? "AB" : name.Trim(),
                Kind = straight ? LineKind.Straight : LineKind.Curve,
                LatitudeA = pts[0].Latitude, LongitudeA = pts[0].Longitude,
                LatitudeB = pts[pts.Count - 1].Latitude, LongitudeB = pts[pts.Count - 1].Longitude,
                Points = straight ? new List<TrackPoint>() : pts,
            };
        }

        private static List<TrackPoint> Points(XElement lsg)
        {
            var pts = lsg.Elements("PNT").Select(p => new TrackPoint(Num(p, "C"), Num(p, "D")))
                .Where(p => !double.IsNaN(p.Latitude) && !double.IsNaN(p.Longitude)).ToList();
            // Rings are often closed by repeating the first point: open them.
            if (pts.Count > 3 && Math.Abs(pts[0].Latitude - pts[pts.Count - 1].Latitude) < 1e-10
                && Math.Abs(pts[0].Longitude - pts[pts.Count - 1].Longitude) < 1e-10)
                pts.RemoveAt(pts.Count - 1);
            return pts;
        }

        private static int Int(XElement e, string attr) => int.TryParse((string)e.Attribute(attr), NumberStyles.Integer, Inv, out int v) ? v : -1;

        private static double Num(XElement e, string attr) =>
            double.TryParse((string)e.Attribute(attr), NumberStyles.Float, Inv, out double v) ? v : double.NaN;

        // ---------------------------------------------------------------- export

        /// <summary>
        /// TASKDATA.XML (version 4) with the fields: boundary with obstacles as interiors, a headland
        /// set by hand, and the guidance lines of each field.
        /// </summary>
        public static string ToTaskData(IEnumerable<Field> fields, Func<string, IEnumerable<AbLine>> linesOf, string software = "Centriranje")
            => ToTaskData(fields, linesOf, null, null, software);

        /// <summary>
        /// TASKDATA.XML with fields and, for each job, a completed task (TSK) on its field: the times
        /// worked (TIM, one per track piece), the products used (PDT, PAN) and, as comments (CAN), the
        /// work type, doses, worked area, implement and note.
        /// </summary>
        public static string ToTaskData(IEnumerable<Field> fields, Func<string, IEnumerable<AbLine>> linesOf,
            IEnumerable<Job> jobs, Func<string, List<TrackPiece>> trackOf, string software = "Centriranje")
        {
            var root = new XElement("ISO11783_TaskData",
                new XAttribute("VersionMajor", "4"), new XAttribute("VersionMinor", "2"),
                new XAttribute("ManagementSoftwareManufacturer", software), new XAttribute("ManagementSoftwareVersion", "1"),
                new XAttribute("DataTransferOrigin", "1"));
            int pfdNo = 0, plnNo = 0, lsgNo = 0, ggpNo = 0, gpnNo = 0;
            var pfdOfField = new Dictionary<string, string>();
            foreach (Field f in fields)
            {
                if (!f.HasBoundary) continue;
                pfdNo++;
                if (f.Id != null) pfdOfField[f.Id] = "PFD" + pfdNo;
                var pfd = new XElement("PFD", new XAttribute("A", "PFD" + pfdNo), new XAttribute("C", Clip(f.Name)),
                    new XAttribute("D", ((long)Math.Round(f.AreaHectares * 10000)).ToString(Inv)));

                var boundary = new XElement("PLN", new XAttribute("A", PolygonBoundary.ToString(Inv)), new XAttribute("B", Clip(f.Name)),
                    new XAttribute("C", ((long)Math.Round(f.AreaHectares * 10000)).ToString(Inv)), new XAttribute("E", "PLN" + ++plnNo));
                boundary.Add(Ring(f.Boundary, LineExterior, ++lsgNo));
                if (f.Holes != null) foreach (List<TrackPoint> h in f.Holes.Where(h => h != null && h.Count >= 3)) boundary.Add(Ring(h, LineInterior, ++lsgNo));
                pfd.Add(boundary);

                if (f.HasCustomHeadland)
                {
                    // The headland strip: the boundary outside, the headland line inside.
                    var headland = new XElement("PLN", new XAttribute("A", PolygonHeadland.ToString(Inv)), new XAttribute("E", "PLN" + ++plnNo));
                    headland.Add(Ring(f.Boundary, LineExterior, ++lsgNo));
                    headland.Add(Ring(f.Headland, LineInterior, ++lsgNo));
                    pfd.Add(headland);
                }

                List<AbLine> lines = (linesOf?.Invoke(f.Id) ?? Enumerable.Empty<AbLine>()).ToList();
                if (lines.Count > 0)
                {
                    var ggp = new XElement("GGP", new XAttribute("A", "GGP" + ++ggpNo), new XAttribute("B", Clip(f.Name)));
                    foreach (AbLine l in lines)
                    {
                        XElement gpn = Pattern(l, ++gpnNo, ++lsgNo);
                        if (gpn != null) ggp.Add(gpn);
                    }
                    if (ggp.Elements("GPN").Any()) pfd.Add(ggp);
                }
                root.Add(pfd);
            }

            if (jobs != null) AddTasks(root, jobs.OrderBy(j => j.StartUtc).ToList(), pfdOfField, trackOf);
            var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
            var sb = new StringBuilder();
            using (var w = new Utf8Writer(sb)) doc.Save(w);
            return sb.ToString();
        }

        private static void AddTasks(XElement root, List<Job> jobs, Dictionary<string, string> pfdOfField, Func<string, List<TrackPiece>> trackOf)
        {
            // Products first (they are referenced by the tasks), one per name.
            var pdtOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in jobs.SelectMany(j => j.Inputs ?? new List<JobInput>()).Select(i => (i.Product ?? "").Trim()).Where(n => n.Length > 0))
            {
                if (pdtOf.ContainsKey(name)) continue;
                string id = "PDT" + (pdtOf.Count + 1);
                pdtOf[name] = id;
                root.Add(new XElement("PDT", new XAttribute("A", id), new XAttribute("B", Clip(name))));
            }
            int tskNo = 0;
            foreach (Job j in jobs)
            {
                string title = j.StartUtc.ToLocalTime().ToString("yyyy-MM-dd", Inv) + " " + (string.IsNullOrEmpty(j.WorkType) ? j.FieldName : j.WorkType);
                var tsk = new XElement("TSK", new XAttribute("A", "TSK" + ++tskNo), new XAttribute("B", Clip(title)));
                if (j.FieldId != null && pfdOfField.TryGetValue(j.FieldId, out string pfd)) tsk.Add(new XAttribute("E", pfd));
                tsk.Add(new XAttribute("G", "4")); // completed

                // Effective working times: one per track piece, or the whole job.
                List<TrackPiece> pieces = trackOf?.Invoke(j.Id) ?? new List<TrackPiece>();
                var times = pieces.Where(p => p.EndUtc > p.StartUtc).Select(p => (p.StartUtc, p.EndUtc)).ToList();
                if (times.Count == 0) times.Add((j.StartUtc, j.EndUtc > j.StartUtc ? j.EndUtc : j.StartUtc));
                foreach (var (start, end) in times)
                    tsk.Add(new XElement("TIM", new XAttribute("A", IsoTime(start)), new XAttribute("B", IsoTime(end)),
                        new XAttribute("C", ((long)Math.Round((end - start).TotalSeconds)).ToString(Inv)), new XAttribute("D", "4")));

                foreach (JobInput i in j.Inputs ?? new List<JobInput>())
                    if (pdtOf.TryGetValue((i.Product ?? "").Trim(), out string pdt)) tsk.Add(new XElement("PAN", new XAttribute("A", pdt)));

                // What the numbers mean, as free comments farm software shows with the task.
                var comments = new List<string>();
                if (!string.IsNullOrEmpty(j.WorkType)) comments.Add("Work: " + j.WorkType);
                comments.Add(string.Format(Inv, "Worked: {0:0.00} ha, {1} h:mm working", j.Hectares, JobLog.Duration(j.WorkingSeconds)));
                if (!string.IsNullOrEmpty(j.ImplementName)) comments.Add(string.Format(Inv, "Implement: {0}, {1:0.00} m", j.ImplementName, j.ImplementWidth));
                if (!string.IsNullOrEmpty(j.Crop)) comments.Add("Crop: " + j.Crop);
                foreach (JobInput i in j.Inputs ?? new List<JobInput>())
                    comments.Add(string.Format(Inv, "{0}: {1:0.###} {2}, total {3:0.##} {4}{5}", i.Product, i.Dose, i.Unit, i.Total(j.Hectares), i.TotalUnit,
                        string.IsNullOrEmpty(i.Target) ? "" : ", against " + i.Target));
                if (j.WaterLitersPerHa.HasValue) comments.Add(string.Format(Inv, "Spray water: {0:0} l/ha", j.WaterLitersPerHa.Value));
                if (!string.IsNullOrEmpty(j.Note)) comments.Add("Note: " + j.Note);
                // A free comment holds at most 32 characters: longer ones go on in the next comments.
                foreach (string c in comments)
                    foreach (string part in Split32(c)) tsk.Add(new XElement("CAN", new XAttribute("C", part)));
                root.Add(tsk);
            }
        }

/// <summary>Pieces of at most 32 characters, cut at spaces where possible.</summary>
        internal static List<string> Split32(string text)
        {
            var parts = new List<string>();
            string rest = (text ?? "").Trim();
            while (rest.Length > 32)
            {
                int cut = rest.LastIndexOf(' ', 32);
                if (cut < 10) cut = 32;
                parts.Add(rest.Substring(0, cut).TrimEnd());
                rest = rest.Substring(cut).TrimStart();
            }
            if (rest.Length > 0) parts.Add(rest);
            return parts;
        }

                private static string IsoTime(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ", Inv);

        /// <summary>A zip with TASKDATA/TASKDATA.XML, ready to unzip onto a USB stick for a terminal.</summary>
        public static byte[] ToZip(IEnumerable<Field> fields, Func<string, IEnumerable<AbLine>> linesOf)
            => ToZip(ToTaskData(fields, linesOf));

        /// <summary>A zip with TASKDATA/TASKDATA.XML holding the given task data.</summary>
        public static byte[] ToZip(string xml)
        {
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    ZipArchiveEntry e = zip.CreateEntry("TASKDATA/TASKDATA.XML");
                    using (var s = e.Open())
                    {
                        byte[] b = new UTF8Encoding(false).GetBytes(xml);
                        s.Write(b, 0, b.Length);
                    }
                }
                return ms.ToArray();
            }
        }

        private static XElement Ring(List<TrackPoint> pts, int lineType, int id)
        {
            var lsg = new XElement("LSG", new XAttribute("A", lineType.ToString(Inv)), new XAttribute("F", "LSG" + id));
            foreach (TrackPoint p in pts) lsg.Add(Point(PointOther, p.Latitude, p.Longitude));
            lsg.Add(Point(PointOther, pts[0].Latitude, pts[0].Longitude)); // closed ring
            return lsg;
        }

        private static XElement Point(int type, double lat, double lon) =>
            new XElement("PNT", new XAttribute("A", type.ToString(Inv)),
                new XAttribute("C", lat.ToString("0.#########", Inv)), new XAttribute("D", lon.ToString("0.#########", Inv)));

        private static XElement Pattern(AbLine l, int id, int lsgId)
        {
            var gpn = new XElement("GPN", new XAttribute("A", "GPN" + id), new XAttribute("B", Clip(l.Name)));
            var lsg = new XElement("LSG", new XAttribute("A", LineGuidance.ToString(Inv)), new XAttribute("F", "LSG" + lsgId));
            switch (l.Kind)
            {
                case LineKind.Straight:
                    gpn.Add(new XAttribute("C", PatternAB.ToString(Inv)));
                    lsg.Add(Point(PointGuidanceA, l.LatitudeA, l.LongitudeA), Point(PointGuidanceB, l.LatitudeB, l.LongitudeB));
                    break;
                case LineKind.Pivot:
                    gpn.Add(new XAttribute("C", PatternPivot.ToString(Inv)), new XAttribute("H", ((long)Math.Round(l.PivotRadius * 1000)).ToString(Inv)));
                    lsg.Add(Point(PointGuidanceCentre, l.LatitudeA, l.LongitudeA), Point(PointGuidanceA, l.LatitudeB, l.LongitudeB));
                    break;
                default:
                    // Curve, route and boundary loop: a curve through their points.
                    if (l.Points == null || l.Points.Count < 2) return null;
                    gpn.Add(new XAttribute("C", PatternCurve.ToString(Inv)));
                    for (int i = 0; i < l.Points.Count; i++)
                    {
                        int type = i == 0 ? PointGuidanceA : i == l.Points.Count - 1 ? PointGuidanceB : PointGuidance;
                        lsg.Add(Point(type, l.Points[i].Latitude, l.Points[i].Longitude));
                    }
                    break;
            }
            gpn.Add(lsg);
            return gpn;
        }

        private static string Clip(string s)
        {
            s = (s ?? "").Trim();
            return s.Length <= 32 ? s : s.Substring(0, 32); // designators are at most 32 characters
        }

        /// <summary>A StringWriter that declares UTF-8 (not UTF-16) in the XML header.</summary>
        private sealed class Utf8Writer : StringWriter
        {
            public Utf8Writer(StringBuilder sb) : base(sb, CultureInfo.InvariantCulture) { }
            public override Encoding Encoding => new UTF8Encoding(false);
        }
    }
}
