using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS.Mobile.Core.Guidance
{
    /// <summary>One side of a field (one or more boundary edges facing about the same way).</summary>
    public sealed class FieldSide
    {
        /// <summary>First and last edge of the simplified outline (edge i runs from corner i to i+1).</summary>
        public int FirstEdge, LastEdge;
        /// <summary>Direction the side faces, outwards from the field, degrees true.</summary>
        public double FacingDegrees;
        public double LengthMeters;

        /// <summary>"North", "North-east"... (English; translated where shown).</summary>
        public string Compass => CompassName(FacingDegrees);

        public static string CompassName(double degrees)
        {
            string[] names = { "North", "North-east", "East", "South-east", "South", "South-west", "West", "North-west" };
            return names[(int)Math.Round(LocalPlane.Wrap360(degrees) / 45.0) % 8];
        }
    }

    /// <summary>
    /// Headland lines with a different width on each side of a field: the boundary is simplified
    /// to its corners, split into sides, and each side moved inwards by its own width.
    /// </summary>
    public static class HeadlandBuilder
    {
        /// <summary>
        /// A corner turning more than this starts a new side; gentler bends (a curved edge driven as
        /// many short pieces) stay in one side.
        /// </summary>
        public const double SideTurnDegrees = 25;

        /// <summary>
        /// The outline with only the points that matter (closed Douglas-Peucker): a driven boundary
        /// with a point every metre becomes its corners. Points closer than <paramref name="tolerance"/>
        /// metres to the simplified outline are dropped.
        /// </summary>
        public static List<GeoPoint> Simplify(IReadOnlyList<GeoPoint> poly, double tolerance = 0.5)
        {
            int n = poly.Count;
            if (n <= 4) return poly.ToList();
            // Split the ring at the point farthest from the first, simplify both halves.
            int far = 0;
            double best = -1;
            for (int i = 1; i < n; i++)
            {
                double d = poly[0].DistanceTo(poly[i]);
                if (d > best) { best = d; far = i; }
            }
            var keep = new bool[n];
            keep[0] = keep[far] = true;
            Mark(poly, 0, far, tolerance, keep);
            Mark(poly, far, n, tolerance, keep);
            var result = new List<GeoPoint>();
            for (int i = 0; i < n; i++) if (keep[i]) result.Add(poly[i]);
            return result.Count >= 3 ? result : poly.ToList();
        }

        // Douglas-Peucker on poly[from..to] (to may be n: the first point again).
        private static void Mark(IReadOnlyList<GeoPoint> poly, int from, int to, double tol, bool[] keep)
        {
            if (to - from < 2) return;
            GeoPoint a = poly[from], b = poly[to % poly.Count];
            int idx = -1;
            double best = tol;
            for (int i = from + 1; i < to; i++)
            {
                double d = Geometry.DistanceToSegment(poly[i], a, b);
                if (d > best) { best = d; idx = i; }
            }
            if (idx < 0) return;
            keep[idx] = true;
            Mark(poly, from, idx, tol, keep);
            Mark(poly, idx, to, tol, keep);
        }

        private static bool CounterClockwise(IReadOnlyList<GeoPoint> poly)
        {
            double signed = 0;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                signed += poly[j].Easting * poly[i].Northing - poly[i].Easting * poly[j].Northing;
            return signed > 0;
        }

        /// <summary>Outward-facing direction of edge i (corner i to i+1), degrees true.</summary>
        private static double Facing(IReadOnlyList<GeoPoint> poly, int i, bool ccw)
        {
            GeoPoint a = poly[i], b = poly[(i + 1) % poly.Count];
            double along = Math.Atan2(b.Easting - a.Easting, b.Northing - a.Northing) * 180 / Math.PI;
            // Outwards is right of a counter-clockwise outline, left of a clockwise one.
            return LocalPlane.Wrap360(along + (ccw ? 90 : -90));
        }

        /// <summary>Directions are compared with the edge about this far back along the side.</summary>
        public const double SideWindowMeters = 25;
        /// <summary>Turning more than this within <see cref="SideWindowMeters"/> starts a new side.</summary>
        public const double SideWindowTurnDegrees = 40;
        /// <summary>Sides shorter than this (the pieces of a rounded corner) join a neighbouring side.</summary>
        public const double MinSideMeters = 12;

        /// <summary>
        /// The sides of a simplified outline: runs of edges facing about the same way. A sharp corner,
        /// or a rounded one (a quick turn within <see cref="SideWindowMeters"/>), starts a new side; a
        /// long gentle bend stays one side.
        /// </summary>
        public static List<FieldSide> Sides(IReadOnlyList<GeoPoint> corners)
        {
            int n = corners.Count;
            var sides = new List<FieldSide>();
            if (n < 3) return sides;
            bool ccw = CounterClockwise(corners);
            double[] facing = Enumerable.Range(0, n).Select(i => Facing(corners, i, ccw)).ToArray();
            double[] length = Enumerable.Range(0, n).Select(i => corners[i].DistanceTo(corners[(i + 1) % n])).ToArray();

            // Start where the direction changes most within the window, so a side is not cut in two at corner 0.
            double TurnAt(int i)
            {
                double back = 0, best = 0;
                for (int k = 1; k < n && back < SideWindowMeters; k++)
                {
                    int r = (i - k + n) % n;
                    back += length[r];
                    best = Math.Max(best, Math.Abs(LocalPlane.AngleDiff(facing[i], facing[r])));
                }
                return best;
            }
            int start = 0;
            double biggest = -1;
            for (int i = 0; i < n; i++)
            {
                double t = Math.Abs(LocalPlane.AngleDiff(facing[i], facing[(i + n - 1) % n])) + 0.001 * TurnAt(i);
                if (t > biggest) { biggest = t; start = i; }
            }

            var groups = new List<List<int>>();
            List<int> current = null;
            for (int k = 0; k < n; k++)
            {
                int i = (start + k) % n;
                bool split = current == null;
                if (!split)
                {
                    // Sharp corner, or a quick turn compared with the edge about SideWindowMeters back in this side.
                    split = Math.Abs(LocalPlane.AngleDiff(facing[i], facing[current[current.Count - 1]])) > SideTurnDegrees;
                    double back = 0;
                    for (int m = current.Count - 1; m >= 0 && !split; m--)
                    {
                        back += length[current[m]];
                        if (Math.Abs(LocalPlane.AngleDiff(facing[i], facing[current[m]])) > SideWindowTurnDegrees) split = true;
                        if (back >= SideWindowMeters) break;
                    }
                }
                if (split) { current = new List<int>(); groups.Add(current); }
                current.Add(i);
            }

            // Short pieces (a rounded corner) join the neighbour that faces closest to them.
            double Len(List<int> g) => g.Sum(i => length[i]);
            double Dir(List<int> g)
            {
                double x = 0, y = 0;
                foreach (int i in g) { x += Math.Sin(facing[i] * Math.PI / 180) * length[i]; y += Math.Cos(facing[i] * Math.PI / 180) * length[i]; }
                return LocalPlane.Wrap360(Math.Atan2(x, y) * 180 / Math.PI);
            }
            while (groups.Count > 1)
            {
                int shortest = -1;
                for (int g = 0; g < groups.Count; g++)
                    if (Len(groups[g]) < MinSideMeters && (shortest < 0 || Len(groups[g]) < Len(groups[shortest]))) shortest = g;
                if (shortest < 0) break;
                int prev = (shortest + groups.Count - 1) % groups.Count, next = (shortest + 1) % groups.Count;
                double d = Dir(groups[shortest]);
                bool toPrev = Math.Abs(LocalPlane.AngleDiff(d, Dir(groups[prev]))) <= Math.Abs(LocalPlane.AngleDiff(d, Dir(groups[next])));
                if (toPrev) groups[prev].AddRange(groups[shortest]);
                else groups[next].InsertRange(0, groups[shortest]);
                groups.RemoveAt(shortest);
            }

            foreach (List<int> g in groups)
                sides.Add(new FieldSide { FirstEdge = g[0], LastEdge = g[g.Count - 1], FacingDegrees = Dir(g), LengthMeters = Len(g) });
            return sides;
        }

        /// <summary>
        /// The headland line: each edge of <paramref name="corners"/> moved inwards by the width of its
        /// side, joined at the corners. A width of 0 leaves that side without a headland.
        /// </summary>
        public static List<GeoPoint> Build(IReadOnlyList<GeoPoint> corners, IReadOnlyList<FieldSide> sides, IReadOnlyList<double> widths)
        {
            int n = corners.Count;
            var w = new double[n];
            for (int s = 0; s < sides.Count; s++)
                for (int i = sides[s].FirstEdge; ; i = (i + 1) % n)
                {
                    w[i] = Math.Max(0, widths[s]);
                    if (i == sides[s].LastEdge) break;
                }
            return Build(corners, w);
        }

        /// <summary>Each edge i moved inwards by <paramref name="edgeWidths"/>[i], joined where the moved edges meet.</summary>
        public static List<GeoPoint> Build(IReadOnlyList<GeoPoint> corners, IReadOnlyList<double> edgeWidths)
        {
            int n = corners.Count;
            bool ccw = CounterClockwise(corners);
            double maxW = edgeWidths.Max();
            // Moved edge i: point and direction.
            var p = new (double E, double N)[n];
            var d = new (double E, double N)[n];
            for (int i = 0; i < n; i++)
            {
                GeoPoint a = corners[i], b = corners[(i + 1) % n];
                double de = b.Easting - a.Easting, dn = b.Northing - a.Northing, len = Math.Sqrt(de * de + dn * dn);
                if (len < 1e-9) { de = 1; dn = 0; len = 1; }
                de /= len; dn /= len;
                // Inwards is left of a counter-clockwise outline: (-dn, de).
                double ie = ccw ? -dn : dn, inN = ccw ? de : -de;
                p[i] = (a.Easting + ie * edgeWidths[i], a.Northing + inN * edgeWidths[i]);
                d[i] = (de, dn);
            }
            var result = new List<GeoPoint>(n);
            for (int i = 0; i < n; i++)
            {
                int prev = (i + n - 1) % n;
                // Corner i: where moved edge prev meets moved edge i.
                double cross = d[prev].E * d[i].N - d[prev].N * d[i].E;
                double ce, cn;
                if (Math.Abs(cross) < 1e-6)
                {
                    ce = p[i].E; cn = p[i].N; // straight on: the moved start of edge i
                }
                else
                {
                    double t = ((p[i].E - p[prev].E) * d[i].N - (p[i].N - p[prev].N) * d[i].E) / cross;
                    ce = p[prev].E + d[prev].E * t;
                    cn = p[prev].N + d[prev].N * t;
                    // A very sharp corner would throw the point far away: keep it near.
                    double fe = ce - corners[i].Easting, fn = cn - corners[i].Northing;
                    if (Math.Sqrt(fe * fe + fn * fn) > 4 * Math.Max(1, maxW)) { ce = p[i].E; cn = p[i].N; }
                }
                result.Add(new GeoPoint(cn, ce));
            }
            return result;
        }
    }
}

namespace AgOpenGPS.Mobile.Core.Guidance
{
    /// <summary>Lines made from a field rather than driven.</summary>
    public static class FieldLines
    {
        private static double Signed(IReadOnlyList<GeoPoint> poly)
        {
            double signed = 0;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                signed += poly[j].Easting * poly[i].Northing - poly[i].Easting * poly[j].Northing;
            return signed;
        }

        /// <summary>The field's outline with the points that matter (a curved edge keeps its curve), on the field's plane.</summary>
        public static List<GeoPoint> Outline(Field field, LocalPlane plane) => HeadlandBuilder.Simplify(field.BoundaryLocal(plane), 0.3);

        /// <summary>The sides of a field to choose from (facing north, east... with their length).</summary>
        public static List<FieldSide> Sides(Field field)
        {
            if (field == null || !field.HasBoundary) return new List<FieldSide>();
            return HeadlandBuilder.Sides(Outline(field, field.CreatePlane()));
        }

        /// <summary>
        /// An open curve along one side of the field, half a pass width inside it: its passes are
        /// parallels of that edge (not rings). Null without a boundary or for a side that is not there.
        /// </summary>
        public static AbLine AlongSide(Field field, int sideIndex, double passWidth, string name)
        {
            if (field == null || !field.HasBoundary) return null;
            LocalPlane plane = field.CreatePlane();
            List<GeoPoint> corners = Outline(field, plane);
            List<FieldSide> sides = HeadlandBuilder.Sides(corners);
            if (sideIndex < 0 || sideIndex >= sides.Count) return null;
            FieldSide side = sides[sideIndex];
            int n = corners.Count;

            // The corners of that side, from its first to its last edge (it may wrap past corner 0).
            var edge = new List<GeoPoint>();
            for (int i = side.FirstEdge; ; i = (i + 1) % n)
            {
                edge.Add(corners[i]);
                if (i == side.LastEdge) { edge.Add(corners[(i + 1) % n]); break; }
            }

            // Ends that bend away from the side's main direction (a rounded corner) are left out.
            bool ccwSide = Signed(corners) > 0;
            double Facing(GeoPoint a, GeoPoint b) => LocalPlane.Wrap360(Math.Atan2(b.Easting - a.Easting, b.Northing - a.Northing) * 180 / Math.PI + (ccwSide ? 90 : -90));
            while (edge.Count > 2 && Math.Abs(LocalPlane.AngleDiff(Facing(edge[0], edge[1]), side.FacingDegrees)) > 35) edge.RemoveAt(0);
            while (edge.Count > 2 && Math.Abs(LocalPlane.AngleDiff(Facing(edge[edge.Count - 2], edge[edge.Count - 1]), side.FacingDegrees)) > 35) edge.RemoveAt(edge.Count - 1);

            // Inwards is left of a counter-clockwise outline (a negative offset), right of a clockwise one.
            double signed = 0;
            for (int i = 0, j = n - 1; i < n; j = i++)
                signed += corners[j].Easting * corners[i].Northing - corners[i].Easting * corners[j].Northing;
            double inward = (signed > 0 ? -1 : 1) * Math.Max(0.1, passWidth) / 2;
            List<GeoPoint> moved = AbLine.OffsetPolyline(edge, inward, false, 0);

            var pts = moved.Select(p =>
            {
                plane.ToWgs84(p, out double lat, out double lon);
                return new TrackPoint(lat, lon);
            }).ToList();
            bool straight = pts.Count == 2;
            return new AbLine
            {
                Name = name,
                Kind = straight ? LineKind.Straight : LineKind.Curve,
                FieldId = field.Id,
                Points = straight ? new List<TrackPoint>() : pts,
                LatitudeA = pts[0].Latitude, LongitudeA = pts[0].Longitude,
                LatitudeB = pts[pts.Count - 1].Latitude, LongitudeB = pts[pts.Count - 1].Longitude,
            };
        }

        /// <summary>
        /// A loop just inside the boundary: the boundary's corners moved half a pass width inwards,
        /// so the first round is the pass along the edge. Null without a boundary.
        /// </summary>
        public static AbLine AlongBoundary(Field field, double passWidth, string name)
        {
            if (field == null || !field.HasBoundary) return null;
            LocalPlane plane = field.CreatePlane();
            List<GeoPoint> corners = HeadlandBuilder.Simplify(field.BoundaryLocal(plane), 0.3);
            List<GeoPoint> loop = FieldShape.Grow(corners, -Math.Max(0.1, passWidth) / 2);
            if (loop.Count < 3) return null;
            var pts = loop.Select(p =>
            {
                plane.ToWgs84(p, out double lat, out double lon);
                return new TrackPoint(lat, lon);
            }).ToList();
            return new AbLine
            {
                Name = name,
                Kind = LineKind.Boundary,
                FieldId = field.Id,
                Points = pts,
                LatitudeA = pts[0].Latitude, LongitudeA = pts[0].Longitude,
                LatitudeB = pts[1].Latitude, LongitudeB = pts[1].Longitude,
            };
        }
    }
}
