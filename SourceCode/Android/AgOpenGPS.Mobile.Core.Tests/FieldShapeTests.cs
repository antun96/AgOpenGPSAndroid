using System.Collections.Generic;
using AgOpenGPS.Mobile.Core.Guidance;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class FieldShapeTests
    {
        // A 100 m square field with a 20 m square pond in the middle (40..60).
        private static List<GeoPoint> Square(double from, double to, bool clockwise = false)
        {
            var p = new List<GeoPoint> { new GeoPoint(from, from), new GeoPoint(from, to), new GeoPoint(to, to), new GeoPoint(to, from) };
            if (clockwise) p.Reverse();
            return p;
        }

        private static FieldShape Field(bool holeClockwise = false) =>
            new FieldShape(Square(0, 100), new List<List<GeoPoint>> { Square(40, 60, holeClockwise) });

        [Test]
        public void AreaLeavesOutTheObstacle()
        {
            Assert.That(Field().Area, Is.EqualTo(10000 - 400).Within(1e-6));
        }

        [Test]
        public void InsideTheObstacleIsNotInTheField()
        {
            FieldShape f = Field();
            Assert.That(f.Contains(new GeoPoint(50, 50)), Is.False);
            Assert.That(f.InHole(new GeoPoint(50, 50)), Is.True);
            Assert.That(f.Contains(new GeoPoint(20, 20)), Is.True);
            Assert.That(f.Contains(new GeoPoint(120, 20)), Is.False);
        }

        [Test]
        public void TheObstacleEdgeCountsAsAnEdge()
        {
            FieldShape f = Field();
            // 5 m from the pond, 35 m from the field edge.
            Assert.That(f.DistanceToEdge(new GeoPoint(35, 50)), Is.EqualTo(5).Within(1e-9));
            Assert.That(f.ToHeadland(new GeoPoint(35, 50), 12), Is.EqualTo(-7).Within(1e-9)); // in the headland round the pond
            Assert.That(f.ToHeadland(new GeoPoint(20, 20), 12), Is.EqualTo(8).Within(1e-9));
            Assert.That(f.ToHeadland(new GeoPoint(50, 50), 12), Is.LessThan(0));             // in the pond
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HeadlandGoesInsideTheFieldAndAroundTheObstacle(bool clockwise)
        {
            List<List<GeoPoint>> lines = Field(clockwise).HeadlandLines(10);
            Assert.That(lines, Has.Count.EqualTo(2));
            Assert.That(Geometry.Area(lines[0]), Is.EqualTo(80 * 80).Within(1));  // field edge moved in
            Assert.That(Geometry.Area(lines[1]), Is.EqualTo(40 * 40).Within(1));  // pond edge moved out
        }

        [Test]
        public void ObstacleMustBeInsideTheField()
        {
            Assert.That(FieldShape.CheckHole(Square(0, 100), Square(40, 60)), Is.Null);
            Assert.That(FieldShape.CheckHole(Square(0, 100), Square(90, 110)), Does.Contain("inside"));
            Assert.That(FieldShape.CheckHole(Square(0, 100), new List<GeoPoint> { new GeoPoint(1, 1), new GeoPoint(2, 2) }), Does.Contain("3 corners"));
        }

        [Test]
        public void FieldAreaInHectaresLeavesOutObstacles()
        {
            var plane = new LocalPlane(45.5, 16.5);
            List<TrackPoint> Wgs(List<GeoPoint> pts)
            {
                var list = new List<TrackPoint>();
                foreach (GeoPoint g in pts) { plane.ToWgs84(g, out double lat, out double lon); list.Add(new TrackPoint(lat, lon)); }
                return list;
            }
            var field = new Field { Boundary = Wgs(Square(0, 100)), Holes = new List<List<TrackPoint>> { Wgs(Square(40, 60)) } };
            Assert.That(field.AreaHectares, Is.EqualTo(0.96).Within(0.001));
        }
    
        [Test]
        public void WorkedGroundInsideAnObstacleDoesNotCount()
        {
            var map = new CoverageMap(45.5, 16.5);
            List<TrackPoint> Wgs(List<GeoPoint> pts)
            {
                var list = new List<TrackPoint>();
                foreach (GeoPoint g in pts) { map.Plane.ToWgs84(g, out double lat, out double lon); list.Add(new TrackPoint(lat, lon)); }
                return list;
            }
            // A 10 m strip right across the field, through the pond.
            map.PaintQuad(new GeoPoint(45, 0), new GeoPoint(45, 100), new GeoPoint(55, 100), new GeoPoint(55, 0));
            map.SetBoundary(Wgs(Square(0, 100)));
            double all = map.CoveredInsideSquareMeters;
            map.SetBoundary(Wgs(Square(0, 100)), new List<List<TrackPoint>> { Wgs(Square(40, 60)) });
            Assert.That(all, Is.EqualTo(1000).Within(20));
            Assert.That(map.CoveredInsideSquareMeters, Is.EqualTo(800).Within(20)); // 20 m of the strip is in the pond
        }
    }
}
