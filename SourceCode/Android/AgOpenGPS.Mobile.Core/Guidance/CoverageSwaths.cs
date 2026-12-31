using System;
using System.Collections.Generic;
using System.IO;

namespace AgOpenGPS.Mobile.Core.Guidance
{
    /// <summary>One point of a worked strip: its left and right edge, and how the planter rows sowed the stretch up to it.</summary>
    public readonly struct SwathSample
    {
        public SwathSample(GeoPoint left, GeoPoint right, byte[] rows)
        {
            Left = left;
            Right = right;
            Rows = rows;
        }

        public GeoPoint Left { get; }
        public GeoPoint Right { get; }
        /// <summary>Row colours (CoverageMap.Quality*) for the stretch from the previous sample to this one, left to right; null without a planter.</summary>
        public byte[] Rows { get; }
    }

    /// <summary>
    /// The worked strips as shapes, for drawing smooth edges when zoomed in (the cell grid stays for
    /// counting). Each run is one continuous stretch of work. Points are kept only every
    /// <see cref="MaxGapMeters"/>, at a bend of <see cref="MaxTurnDegrees"/> or where a row changes
    /// colour, so a straight pass needs few. Not thread safe: <see cref="CoverageMap"/> locks it.
    /// </summary>
    internal sealed class CoverageSwaths
    {
        public const double MaxGapMeters = 2.0;
        public const double MaxTurnDegrees = 2.0;

        private sealed class Run
        {
            public readonly List<SwathSample> Points = new List<SwathSample>();
            public double MinN = double.MaxValue, MaxN = double.MinValue, MinE = double.MaxValue, MaxE = double.MinValue;

            public void Add(SwathSample s)
            {
                Points.Add(s);
                Grow(s.Left);
                Grow(s.Right);
            }

            private void Grow(GeoPoint p)
            {
                MinN = Math.Min(MinN, p.Northing); MaxN = Math.Max(MaxN, p.Northing);
                MinE = Math.Min(MinE, p.Easting); MaxE = Math.Max(MaxE, p.Easting);
            }
        }

        private readonly List<Run> _runs = new List<Run>();
        private SwathSample? _tail; // the newest point, not kept yet: the strip reaches the tractor

        public int RunCount => _runs.Count;
        public int PointCount { get { int n = 0; foreach (Run r in _runs) n += r.Points.Count; return n; } }

        public void Clear()
        {
            _runs.Clear();
            _tail = null;
        }

        private static bool Same(GeoPoint a, GeoPoint b) => Math.Abs(a.Northing - b.Northing) < 1e-6 && Math.Abs(a.Easting - b.Easting) < 1e-6;

        private static bool SameRows(byte[] a, byte[] b)
        {
            if (a == null || b == null) return a == b;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static double Direction(SwathSample s) => Math.Atan2(s.Right.Northing - s.Left.Northing, s.Right.Easting - s.Left.Easting);
        private static double Width(SwathSample s) => s.Left.DistanceTo(s.Right);
        private static GeoPoint Mid(SwathSample s) => new GeoPoint((s.Left.Northing + s.Right.Northing) / 2, (s.Left.Easting + s.Right.Easting) / 2);

        /// <summary>The strip from prevLeft-prevRight to left-right was worked, with these row colours (or null).</summary>
        public void Add(GeoPoint prevLeft, GeoPoint prevRight, GeoPoint left, GeoPoint right, byte[] rows)
        {
            var next = new SwathSample(left, right, rows == null ? null : (byte[])rows.Clone());
            Run run = _runs.Count > 0 ? _runs[_runs.Count - 1] : null;
            SwathSample? end = _tail ?? (run != null && run.Points.Count > 0 ? run.Points[run.Points.Count - 1] : (SwathSample?)null);
            bool continues = end.HasValue && Same(end.Value.Left, prevLeft) && Same(end.Value.Right, prevRight);
            if (!continues)
            {
                if (_tail.HasValue && run != null) run.Add(_tail.Value); // finish the old run where it ended
                _tail = null;
                run = new Run();
                run.Add(new SwathSample(prevLeft, prevRight, null));
                _runs.Add(run);
                _tail = next;
                return;
            }

            if (_tail.HasValue)
            {
                SwathSample t = _tail.Value;
                SwathSample kept = run.Points[run.Points.Count - 1];
                // Keep the tail as a point when what follows differs: other row colours, another width,
                // a bend, or far enough from the last kept point.
                double turn = Math.Abs(Math.IEEERemainder(Direction(next) - Direction(kept), 2 * Math.PI)) * 180 / Math.PI;
                bool keep = !SameRows(next.Rows, t.Rows) || Math.Abs(Width(next) - Width(kept)) > 0.01
                    || turn > MaxTurnDegrees || Mid(next).DistanceTo(Mid(kept)) > MaxGapMeters;
                if (keep) run.Add(t);
            }
            _tail = next;
        }

        /// <summary>
        /// The parts in view: the worked quads, and the quads of rows that warned or alarmed with
        /// their colour. Corners in a consistent turning order, so they can be joined into one shape.
        /// </summary>
        public void InView(double minN, double maxN, double minE, double maxE, List<GeoPoint[]> worked, List<(GeoPoint[] Quad, byte Quality)> rows)
        {
            for (int r = 0; r < _runs.Count; r++)
            {
                Run run = _runs[r];
                bool last = r == _runs.Count - 1 && _tail.HasValue;
                if (!last && (run.MaxN < minN || run.MinN > maxN || run.MaxE < minE || run.MinE > maxE)) continue;
                int n = run.Points.Count + (last ? 1 : 0);
                for (int k = 1; k < n; k++)
                {
                    SwathSample a = run.Points[k - 1];
                    SwathSample b = k < run.Points.Count ? run.Points[k] : _tail.Value;
                    double qMinN = Math.Min(Math.Min(a.Left.Northing, a.Right.Northing), Math.Min(b.Left.Northing, b.Right.Northing));
                    double qMaxN = Math.Max(Math.Max(a.Left.Northing, a.Right.Northing), Math.Max(b.Left.Northing, b.Right.Northing));
                    double qMinE = Math.Min(Math.Min(a.Left.Easting, a.Right.Easting), Math.Min(b.Left.Easting, b.Right.Easting));
                    double qMaxE = Math.Max(Math.Max(a.Left.Easting, a.Right.Easting), Math.Max(b.Left.Easting, b.Right.Easting));
                    if (qMaxN < minN || qMinN > maxN || qMaxE < minE || qMinE > maxE) continue;
                    worked.Add(Oriented(a.Left, a.Right, b.Right, b.Left));
                    byte[] q = b.Rows;
                    if (q == null) continue;
                    for (int i = 0; i < q.Length; i++)
                    {
                        if (q[i] != CoverageMap.QualityWarn && q[i] != CoverageMap.QualityAlarm) continue;
                        double t0 = (double)i / q.Length, t1 = (double)(i + 1) / q.Length;
                        rows.Add((Oriented(Lerp(a.Left, a.Right, t0), Lerp(a.Left, a.Right, t1), Lerp(b.Left, b.Right, t1), Lerp(b.Left, b.Right, t0)), q[i]));
                    }
                }
            }
        }

        private static GeoPoint Lerp(GeoPoint a, GeoPoint b, double t) =>
            new GeoPoint(a.Northing + (b.Northing - a.Northing) * t, a.Easting + (b.Easting - a.Easting) * t);

        /// <summary>The quad with its corners anticlockwise (east = x, north = y), so overlapping quads add up instead of cancelling.</summary>
        private static GeoPoint[] Oriented(GeoPoint a, GeoPoint b, GeoPoint c, GeoPoint d)
        {
            double area = 0;
            var q = new[] { a, b, c, d };
            for (int i = 0, j = 3; i < 4; j = i++) area += q[j].Easting * q[i].Northing - q[i].Easting * q[j].Northing;
            if (area < 0) Array.Reverse(q);
            return q;
        }

        // ---------------------------------------------------------------- file

        public void Write(BinaryWriter w)
        {
            var all = new List<Run>(_runs);
            w.Write(all.Count);
            for (int r = 0; r < all.Count; r++)
            {
                List<SwathSample> pts = all[r].Points;
                bool last = r == all.Count - 1 && _tail.HasValue;
                w.Write(pts.Count + (last ? 1 : 0));
                foreach (SwathSample s in pts) WriteSample(w, s);
                if (last) WriteSample(w, _tail.Value);
            }
        }

        private static void WriteSample(BinaryWriter w, SwathSample s)
        {
            w.Write((float)s.Left.Northing); w.Write((float)s.Left.Easting);
            w.Write((float)s.Right.Northing); w.Write((float)s.Right.Easting);
            w.Write((byte)(s.Rows?.Length ?? 0));
            if (s.Rows != null) w.Write(s.Rows);
        }

        public static CoverageSwaths Read(BinaryReader r)
        {
            var sw = new CoverageSwaths();
            int runs = r.ReadInt32();
            if (runs < 0 || runs > 10_000_000) throw new InvalidDataException("swaths");
            for (int i = 0; i < runs; i++)
            {
                int n = r.ReadInt32();
                if (n < 0 || n > 100_000_000) throw new InvalidDataException("swath");
                var run = new Run();
                for (int k = 0; k < n; k++)
                {
                    var left = new GeoPoint(r.ReadSingle(), r.ReadSingle());
                    var right = new GeoPoint(r.ReadSingle(), r.ReadSingle());
                    int rows = r.ReadByte();
                    run.Add(new SwathSample(left, right, rows == 0 ? null : r.ReadBytes(rows)));
                }
                sw._runs.Add(run);
            }
            return sw;
        }
    }
}
