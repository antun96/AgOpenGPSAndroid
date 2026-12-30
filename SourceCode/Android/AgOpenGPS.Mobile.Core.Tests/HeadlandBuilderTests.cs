using System.Collections.Generic;
using System.Linq;
using AgOpenGPS.Mobile.Core.Guidance;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class HeadlandBuilderTests
    {
        // 200 m (east-west) by 100 m (north-south), counter-clockwise from the south-west corner.
        private static List<GeoPoint> Rect(bool clockwise = false)
        {
            var p = new List<GeoPoint> { new GeoPoint(0, 0), new GeoPoint(0, 200), new GeoPoint(100, 200), new GeoPoint(100, 0) };
            if (clockwise) p.Reverse();
            return p;
        }

        /// <summary>The same rectangle driven with a point every metre.</summary>
        private static List<GeoPoint> Driven()
        {
            var pts = new List<GeoPoint>();
            for (int e = 0; e < 200; e++) pts.Add(new GeoPoint(0, e));
            for (int n = 0; n < 100; n++) pts.Add(new GeoPoint(n, 200));
            for (int e = 200; e > 0; e--) pts.Add(new GeoPoint(100, e));
            for (int n = 100; n > 0; n--) pts.Add(new GeoPoint(n, 0));
            return pts;
        }

        [Test]
        public void ADrivenBoundaryIsSimplifiedToItsCorners()
        {
            List<GeoPoint> c = HeadlandBuilder.Simplify(Driven());
            Assert.That(c, Has.Count.EqualTo(4));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FourSidesFacingTheFourDirections(bool clockwise)
        {
            List<FieldSide> sides = HeadlandBuilder.Sides(Rect(clockwise));
            Assert.That(sides, Has.Count.EqualTo(4));
            Assert.That(sides.Select(s => s.Compass), Is.EquivalentTo(new[] { "North", "East", "South", "West" }));
            Assert.That(sides.Single(s => s.Compass == "North").LengthMeters, Is.EqualTo(200).Within(1e-6));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EachSideGetsItsOwnWidth(bool clockwise)
        {
            List<GeoPoint> rect = Rect(clockwise);
            List<FieldSide> sides = HeadlandBuilder.Sides(rect);
            // 24 m at the north and south ends where you turn, 6 m along east and west.
            double[] widths = sides.Select(s => s.Compass == "North" || s.Compass == "South" ? 24.0 : 6.0).ToArray();
            List<GeoPoint> line = HeadlandBuilder.Build(rect, sides, widths);
            Assert.That(line.Min(p => p.Northing), Is.EqualTo(24).Within(1e-6));
            Assert.That(line.Max(p => p.Northing), Is.EqualTo(76).Within(1e-6));
            Assert.That(line.Min(p => p.Easting), Is.EqualTo(6).Within(1e-6));
            Assert.That(line.Max(p => p.Easting), Is.EqualTo(194).Within(1e-6));
        }

        [Test]
        public void ACustomHeadlandDecidesWhereTheHeadlandIs()
        {
            List<GeoPoint> rect = Rect();
            List<FieldSide> sides = HeadlandBuilder.Sides(rect);
            double[] widths = sides.Select(s => s.Compass == "West" ? 30.0 : 0.0).ToArray(); // only the west end
            var shape = new FieldShape(rect) { CustomHeadland = HeadlandBuilder.Build(rect, sides, widths) };
            Assert.That(shape.ToHeadland(new GeoPoint(50, 20), 10), Is.LessThan(0));    // 20 m from the west edge: headland
            Assert.That(shape.ToHeadland(new GeoPoint(5, 100), 10), Is.GreaterThan(0)); // near the south edge: no headland there
            Assert.That(shape.HasHeadland(0), Is.True);
            Assert.That(shape.HeadlandLines(0), Has.Count.EqualTo(1));
        }
    }
}
