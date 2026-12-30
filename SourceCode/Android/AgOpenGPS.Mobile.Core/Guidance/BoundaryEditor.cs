using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS.Mobile.Core.Guidance
{
    /// <summary>
    /// A boundary drawn or edited by hand on the map: corners on a local plane, with undo.
    /// Drawing adds corners one by one at the end; editing moves, inserts and deletes them.
    /// The outline is closed (the last corner joins the first).
    /// </summary>
    public sealed class BoundaryEditor
    {
        /// <summary>Corners closer than this to the previous one are not added (a double tap).</summary>
        public const double MinCornerSpacingMeters = 0.5;

        private List<GeoPoint> _corners = new List<GeoPoint>();
        private readonly Stack<List<GeoPoint>> _undo = new Stack<List<GeoPoint>>();
        private readonly object _lock = new object();

        /// <param name="plane">Plane the corners are kept on (metres east and north).</param>
        /// <param name="drawing">True: a new boundary, drawn corner by corner. False: editing an existing one.</param>
        public BoundaryEditor(LocalPlane plane, bool drawing)
        {
            Plane = plane ?? throw new ArgumentNullException(nameof(plane));
            Drawing = drawing;
        }

        /// <summary>Starts editing an existing boundary (WGS84 points).</summary>
        public static BoundaryEditor ForBoundary(IReadOnlyList<TrackPoint> boundary)
        {
            if (boundary == null || boundary.Count < 3) throw new ArgumentException("A boundary needs at least 3 points", nameof(boundary));
            var e = new BoundaryEditor(new LocalPlane(boundary[0].Latitude, boundary[0].Longitude), drawing: false);
            foreach (TrackPoint p in boundary) e._corners.Add(e.Plane.ToLocal(p.Latitude, p.Longitude));
            // A driven boundary may end where it started: drop the repeated last point.
            if (e._corners.Count > 3 && e._corners[0].DistanceTo(e._corners[e._corners.Count - 1]) < 0.05) e._corners.RemoveAt(e._corners.Count - 1);
            return e;
        }

        public LocalPlane Plane { get; }

        /// <summary>
        /// An outline the corners must stay inside (the field boundary, on <see cref="Plane"/>), or
        /// null. A corner dragged outside it, or within <see cref="SnapMeters"/> of its edge, sticks
        /// to the edge, just inside.
        /// </summary>
        public List<GeoPoint> Limit { get; set; }

        /// <summary>How close to the limit's edge a corner snaps onto it, metres (set from the map zoom).</summary>
        public double SnapMeters { get; set; } = 1.0;

        /// <summary>How far inside the limit a snapped corner is put, so it still counts as inside.</summary>
        public const double InsideMargin = 0.05;

        /// <summary>True while a new boundary is drawn (taps add corners at the end).</summary>
        public bool Drawing { get; }

        /// <summary>Something was changed since the start (there is something to save).</summary>
        public bool Changed { get; private set; }

        public int Count { get { lock (_lock) return _corners.Count; } }

        public bool CanUndo { get { lock (_lock) return _undo.Count > 0; } }

        /// <summary>A copy of the corners, in order.</summary>
        public List<GeoPoint> Corners { get { lock (_lock) return new List<GeoPoint>(_corners); } }

        /// <summary>Enclosed area in square metres (0 with fewer than 3 corners).</summary>
        public double AreaSquareMeters { get { lock (_lock) return _corners.Count < 3 ? 0 : Geometry.Area(_corners); } }

        /// <summary>Adds a corner after the last one. False if it is on top of the last corner.</summary>
        public bool Add(GeoPoint p)
        {
            lock (_lock)
            {
                p = Constrain(p);
                if (_corners.Count > 0 && _corners[_corners.Count - 1].DistanceTo(p) < MinCornerSpacingMeters) return false;
                Remember();
                _corners.Add(p);
                return true;
            }
        }

        /// <summary>
        /// Starts moving a corner: remembers the outline once for undo, so a whole drag is one step.
        /// Then call <see cref="MoveTo"/> as the finger moves.
        /// </summary>
        public void BeginMove(int index)
        {
            lock (_lock)
            {
                if (index < 0 || index >= _corners.Count) return;
                Remember();
            }
        }

        public void MoveTo(int index, GeoPoint p)
        {
            lock (_lock)
            {
                if (index < 0 || index >= _corners.Count) return;
                _corners[index] = Constrain(p);
                Changed = true;
            }
        }

        /// <summary>Inserts a corner between corner <paramref name="edge"/> and the next one. Returns its index, or -1.</summary>
        public int InsertOnEdge(int edge, GeoPoint p)
        {
            lock (_lock)
            {
                if (edge < 0 || edge >= _corners.Count || _corners.Count < 2) return -1;
                Remember();
                _corners.Insert(edge + 1, Constrain(p));
                return edge + 1;
            }
        }

        /// <summary>
        /// Deletes a corner. While editing at least 3 stay (it must remain a field);
        /// while drawing any corner can go. False if not deleted.
        /// </summary>
        public bool Delete(int index)
        {
            lock (_lock)
            {
                if (index < 0 || index >= _corners.Count) return false;
                if (!Drawing && _corners.Count <= 3) return false;
                Remember();
                _corners.RemoveAt(index);
                return true;
            }
        }

        /// <summary>Takes back the last change. False if there is nothing to undo.</summary>
        public bool Undo()
        {
            lock (_lock)
            {
                if (_undo.Count == 0) return false;
                _corners = _undo.Pop();
                Changed = true;
                return true;
            }
        }

        /// <summary>The corner nearest to <paramref name="p"/> within <paramref name="maxMeters"/>, else -1.</summary>
        public int NearestCorner(GeoPoint p, double maxMeters)
        {
            lock (_lock)
            {
                int best = -1;
                double bestD = maxMeters;
                for (int i = 0; i < _corners.Count; i++)
                {
                    double d = _corners[i].DistanceTo(p);
                    if (d <= bestD) { bestD = d; best = i; }
                }
                return best;
            }
        }

        /// <summary>Middle points of the edges, where a corner can be inserted (edge i runs from corner i to i+1).</summary>
        public List<GeoPoint> EdgeMiddles()
        {
            lock (_lock)
            {
                var list = new List<GeoPoint>();
                int n = _corners.Count;
                if (n < 2) return list;
                int edges = Drawing ? n - 1 : n; // a boundary being drawn is not closed yet
                for (int i = 0; i < edges; i++)
                {
                    GeoPoint a = _corners[i], b = _corners[(i + 1) % n];
                    list.Add(new GeoPoint((a.Northing + b.Northing) / 2, (a.Easting + b.Easting) / 2));
                }
                return list;
            }
        }

        /// <summary>True if two edges of the closed outline cross (a figure eight): the area is then wrong.</summary>
        public bool CrossesItself()
        {
            lock (_lock) return CrossesItself(_corners);
        }

        public static bool CrossesItself(IReadOnlyList<GeoPoint> poly)
        {
            int n = poly.Count;
            if (n < 4) return false;
            for (int i = 0; i < n; i++)
            {
                GeoPoint a = poly[i], b = poly[(i + 1) % n];
                for (int j = i + 1; j < n; j++)
                {
                    // Neighbouring edges share a corner: not a crossing.
                    if (j == i + 1 || (i == 0 && j == n - 1)) continue;
                    if (SegmentsCross(a, b, poly[j], poly[(j + 1) % n])) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The finished boundary in WGS84, or null with the reason: fewer than 3 corners,
        /// crossing edges, or an area under 100 m².
        /// </summary>
        public List<TrackPoint> Finish(out string error) => Finish(out error, 100);

        /// <summary>As <see cref="Finish(out string)"/>, with the smallest area allowed (an obstacle can be small).</summary>
        public List<TrackPoint> Finish(out string error, double minSquareMeters)
        {
            lock (_lock)
            {
                error = null;
                if (_corners.Count < 3) { error = "Mark at least 3 corners"; return null; }
                if (CrossesItself(_corners)) { error = "The boundary crosses itself: move a corner so the edges do not cross"; return null; }
                if (Geometry.Area(_corners) < minSquareMeters)
                {
                    error = minSquareMeters >= 100 ? "The boundary is too small (under 100 m²)" : "The obstacle is too small";
                    return null;
                }
                return _corners.Select(c =>
                {
                    Plane.ToWgs84(c, out double lat, out double lon);
                    return new TrackPoint(lat, lon);
                }).ToList();
            }
        }

        /// <summary>
        /// The point kept inside <see cref="Limit"/>: outside it, or close to its edge, it moves onto
        /// the nearest point of the edge, <see cref="InsideMargin"/> inside.
        /// </summary>
        public GeoPoint Constrain(GeoPoint p)
        {
            List<GeoPoint> limit = Limit;
            if (limit == null || limit.Count < 3) return p;
            bool inside = Geometry.Contains(limit, p);
            GeoPoint q = NearestOnEdge(limit, p, out double dist);
            if (inside && dist > SnapMeters) return p;
            // Onto the edge, then a few centimetres inwards (towards p when inside, away from it when outside).
            double de = p.Easting - q.Easting, dn = p.Northing - q.Northing, len = Math.Sqrt(de * de + dn * dn);
            if (len < 1e-9)
            {
                // Exactly on the edge: step towards the middle of the outline.
                double ce = limit.Average(x => x.Easting), cn = limit.Average(x => x.Northing);
                de = ce - q.Easting; dn = cn - q.Northing; len = Math.Sqrt(de * de + dn * dn);
                if (len < 1e-9) return q;
            }
            else if (!inside) { de = -de; dn = -dn; }
            var snapped = new GeoPoint(q.Northing + dn / len * InsideMargin, q.Easting + de / len * InsideMargin);
            return Geometry.Contains(limit, snapped) ? snapped : q;
        }

        private static GeoPoint NearestOnEdge(List<GeoPoint> poly, GeoPoint p, out double dist)
        {
            GeoPoint best = poly[0];
            dist = double.MaxValue;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                GeoPoint a = poly[j], b = poly[i];
                double de = b.Easting - a.Easting, dn = b.Northing - a.Northing, l2 = de * de + dn * dn;
                double t = l2 < 1e-12 ? 0 : Math.Max(0, Math.Min(1, ((p.Easting - a.Easting) * de + (p.Northing - a.Northing) * dn) / l2));
                var q = new GeoPoint(a.Northing + dn * t, a.Easting + de * t);
                double d = q.DistanceTo(p);
                if (d < dist) { dist = d; best = q; }
            }
            return best;
        }

        private void Remember()
        {
            _undo.Push(new List<GeoPoint>(_corners));
            Changed = true;
        }

        private static bool SegmentsCross(GeoPoint p1, GeoPoint p2, GeoPoint p3, GeoPoint p4)
        {
            double d1 = Cross(p3, p4, p1), d2 = Cross(p3, p4, p2), d3 = Cross(p1, p2, p3), d4 = Cross(p1, p2, p4);
            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
        }

        private static double Cross(GeoPoint a, GeoPoint b, GeoPoint c)
            => (b.Easting - a.Easting) * (c.Northing - a.Northing) - (b.Northing - a.Northing) * (c.Easting - a.Easting);
    }
}
