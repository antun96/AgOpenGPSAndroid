using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS.Mobile.Core.Guidance
{
    /// <summary>
    /// A field's workable ground on a local plane: the outer boundary minus the obstacles (inner
    /// boundaries). Guidance, the headland, the worked area and the area use it, so they agree.
    /// </summary>
    public sealed class FieldShape
    {
        public FieldShape(List<GeoPoint> outer, List<List<GeoPoint>> holes = null)
        {
            Outer = outer ?? throw new ArgumentNullException(nameof(outer));
            Holes = (holes ?? new List<List<GeoPoint>>()).Where(h => h != null && h.Count >= 3).ToList();
        }

        public List<GeoPoint> Outer { get; }
        public List<List<GeoPoint>> Holes { get; }

        /// <summary>
        /// The field's own headland line (width per side or edited by hand), or null for the same
        /// width all round. Obstacles keep a ring of the set width.
        /// </summary>
        public List<GeoPoint> CustomHeadland { get; set; }

        /// <summary>There is a headland at all: a width, or a line set by hand.</summary>
        public bool HasHeadland(double width) => width > 0 || (CustomHeadland != null && CustomHeadland.Count >= 3);

        /// <summary>Square metres of workable ground: the outer area minus the obstacles inside it.</summary>
        public double Area
        {
            get
            {
                double a = Geometry.Area(Outer);
                foreach (List<GeoPoint> h in Holes) a -= Geometry.Area(h);
                return Math.Max(0, a);
            }
        }

        /// <summary>Inside the outer boundary and not inside an obstacle.</summary>
        public bool Contains(GeoPoint p)
        {
            if (!Geometry.Contains(Outer, p)) return false;
            foreach (List<GeoPoint> h in Holes) if (Geometry.Contains(h, p)) return false;
            return true;
        }

        /// <summary>True when the point is inside one of the obstacles.</summary>
        public bool InHole(GeoPoint p) => Holes.Any(h => Geometry.Contains(h, p));

        /// <summary>Metres to the nearest edge: the field edge or an obstacle's edge.</summary>
        public double DistanceToEdge(GeoPoint p)
        {
            double best = Geometry.DistanceToEdge(Outer, p);
            foreach (List<GeoPoint> h in Holes) best = Math.Min(best, Geometry.DistanceToEdge(h, p));
            return best;
        }

        /// <summary>
        /// Signed metres to the headland line: positive in the main part, negative in the headland
        /// strip (along the field edge and around each obstacle) or outside the workable ground.
        /// </summary>
        public double ToHeadland(GeoPoint p, double headlandWidth)
        {
            if (CustomHeadland == null || CustomHeadland.Count < 3)
            {
                double toEdge = DistanceToEdge(p);
                return Contains(p) ? toEdge - headlandWidth : -(toEdge + headlandWidth);
            }
            // The line set by hand for the field edge...
            double d = Geometry.DistanceToEdge(CustomHeadland, p);
            double result = Geometry.Contains(CustomHeadland, p) ? d : -d;
            // ...and a ring of the set width round each obstacle.
            foreach (List<GeoPoint> h in Holes)
            {
                double toHole = Geometry.DistanceToEdge(h, p);
                result = Math.Min(result, Geometry.Contains(h, p) ? -(toHole + headlandWidth) : toHole - headlandWidth);
            }
            return result;
        }

        /// <summary>
        /// The headland lines: the field edge moved inwards, and each obstacle's edge moved outwards,
        /// by <paramref name="width"/>. The first is the outer one.
        /// </summary>
        public List<List<GeoPoint>> HeadlandLines(double width)
        {
            var lines = new List<List<GeoPoint>>();
            if (!HasHeadland(width)) return lines;
            lines.Add(CustomHeadland != null && CustomHeadland.Count >= 3 ? CustomHeadland : Grow(Outer, -width));
            if (width > 0) foreach (List<GeoPoint> h in Holes) lines.Add(Grow(h, width));
            return lines;
        }

        /// <summary>The outline moved outwards (positive) or inwards (negative), whichever way it runs.</summary>
        public static List<GeoPoint> Grow(List<GeoPoint> poly, double outward)
        {
            // Right of a clockwise outline is inwards; right of a counter-clockwise one is outwards.
            double signed = 0;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                signed += poly[j].Easting * poly[i].Northing - poly[i].Easting * poly[j].Northing;
            bool counterClockwise = signed > 0;
            return Geometry.OffsetClosed(poly, counterClockwise ? outward : -outward);
        }

        /// <summary>
        /// Checks an obstacle before it is saved: fewer than 3 points, or not inside the field
        /// boundary, gives the reason; null when it is fine.
        /// </summary>
        public static string CheckHole(List<GeoPoint> outer, List<GeoPoint> hole)
        {
            if (hole == null || hole.Count < 3) return "Mark at least 3 corners";
            if (outer == null || outer.Count < 3) return "Record the field boundary first";
            if (hole.Any(p => !Geometry.Contains(outer, p))) return "The obstacle must be inside the field boundary";
            return null;
        }
    }
}
