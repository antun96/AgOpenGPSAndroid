using System;
using System.Collections.Generic;
using System.Linq;
using AgOpenGPS.Mobile.Core;
using AgOpenGPS.Mobile.Core.Guidance;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class LineTypeTests
    {
        private static readonly LocalPlane Plane = new LocalPlane(45.8150, 15.9819);

        private static GnssFix Fix(double north, double east, double heading)
        {
            Plane.ToWgs84(new GeoPoint(north, east), out double lat, out double lon);
            return new GnssFix { Latitude = lat, Longitude = lon, FixQuality = 4, SpeedKmh = 8, HeadingTrue = heading };
        }

        private static TrackPoint Wgs(double north, double east)
        {
            Plane.ToWgs84(new GeoPoint(north, east), out double lat, out double lon);
            return new TrackPoint(lat, lon);
        }

        [Test]
        public void CircleFitFindsCentreAndRadius()
        {
            var arc = new List<GeoPoint>();
            for (int i = 0; i <= 40; i++)
            {
                double a = i * Math.PI / 180 * 1.5; // 60 degrees of a 200 m circle round (50, -30)
                arc.Add(new GeoPoint(50 + 200 * Math.Sin(a), -30 + 200 * Math.Cos(a)));
            }
            Assert.That(Geometry.FitCircle(arc, out GeoPoint c, out double r, out double rms), Is.True);
            Assert.That(r, Is.EqualTo(200).Within(0.01));
            Assert.That(c.Northing, Is.EqualTo(50).Within(0.01));
            Assert.That(c.Easting, Is.EqualTo(-30).Within(0.01));
            Assert.That(rms, Is.LessThan(0.01));
        }

        [Test]
        public void PivotLine_FromAnArcDriven_PassesAreRings()
        {
            var g = new GuidanceEngine { PassWidth = 10, ToolWidth = 10 };
            // Drive 90 degrees of a 150 m circle round the origin, counter-clockwise from the east.
            double h0 = 0;
            for (int i = 0; i <= 90; i++)
            {
                double a = i * Math.PI / 180;
                double heading = LocalPlane.Wrap360(-i); // tangent of a counter-clockwise circle, starting north
                g.OnFix(Fix(150 * Math.Sin(a), 150 * Math.Cos(a), heading));
                if (i == 0) Assert.That(g.SetA(LineKind.Pivot), Is.True);
                h0 = heading;
            }
            AbLine line = g.SetB("Pivot", out string error);
            Assert.That(error, Is.Null);
            Assert.That(line.Kind, Is.EqualTo(LineKind.Pivot));
            Assert.That(line.PivotRadius, Is.EqualTo(150).Within(0.5));

            g.SetActiveLine(line);
            // 31 m further out than the circle, on the other side: pass 3, 1 m off.
            g.OnFix(Fix(0, -181, 180));
            GuidanceSnapshot s = g.GetSnapshot();
            Assert.That(Math.Abs(s.Result.Pass), Is.EqualTo(3));
            Assert.That(Math.Abs(s.Result.CrossTrackMeters), Is.EqualTo(1).Within(0.3));
        }

        [Test]
        public void ClosedLineHasNoEndsAndWrapsRound()
        {
            // A 100 m square loop: a point beyond the "last" corner is measured to the closing edge.
            var loop = new List<GeoPoint> { new GeoPoint(0, 0), new GeoPoint(0, 100), new GeoPoint(100, 100), new GeoPoint(100, 0) };
            AbGuidanceResult r = AbGuidance.Compute(loop, new GeoPoint(50, -4), 0, 8, closed: true);
            Assert.That(Math.Abs(r.DistanceFromRefLine), Is.EqualTo(4).Within(1e-9));
            AbGuidanceResult open = AbGuidance.Compute(loop, new GeoPoint(-30, 150), 0, 8, closed: false);
            AbGuidanceResult shut = AbGuidance.Compute(loop, new GeoPoint(-30, 150), 0, 8, closed: true);
            Assert.That(Math.Abs(shut.DistanceFromRefLine), Is.GreaterThan(Math.Abs(open.DistanceFromRefLine) - 1e-9));
        }

        [Test]
        public void RecordedPathIsOnePass_AndFollowsTheLegGoingYourWay()
        {
            // Out north along e=0, back south along e=6 (a narrow U).
            var route = new List<GeoPoint> { new GeoPoint(0, 0), new GeoPoint(100, 0), new GeoPoint(100, 6), new GeoPoint(0, 6) };
            // Driving south at e=2: nearest leg is the northbound one, but the southbound one is followed.
            AbGuidanceResult r = AbGuidance.Compute(route, new GeoPoint(50, 2), 180, 10, singlePass: true);
            Assert.That(r.Pass, Is.EqualTo(0));
            Assert.That(Math.Abs(r.CrossTrackMeters), Is.EqualTo(4).Within(1e-9));
        }

        [Test]
        public void BoundaryLineRunsHalfAPassInside()
        {
            var field = new Field { Boundary = new List<TrackPoint> { Wgs(0, 0), Wgs(0, 100), Wgs(100, 100), Wgs(100, 0) } };
            AbLine line = FieldLines.AlongBoundary(field, 6, "Round");
            Assert.That(line.Kind, Is.EqualTo(LineKind.Boundary));
            Assert.That(line.IsClosed, Is.True);
            Assert.That(line.LengthMeters, Is.EqualTo(4 * 94).Within(0.5));
            // Pass 1 inwards (or -1, by direction) is a 6 m smaller loop.
            List<GeoPoint> next = line.PassPolyline(line.CreatePlane(), 1, 6, 0);
            List<GeoPoint> prev = line.PassPolyline(line.CreatePlane(), -1, 6, 0);
            double Span(List<GeoPoint> p) => p.Max(x => x.Easting) - p.Min(x => x.Easting);
            Assert.That(Math.Min(Span(next), Span(prev)), Is.EqualTo(82).Within(0.5));
        }

        [Test]
        public void ContourFollowsTheLastPass()
        {
            var g = new GuidanceEngine { PassWidth = 6, ToolWidth = 6 };
            g.Contour = true;
            g.OnFix(Fix(0, 0, 0));
            g.Working = true;
            for (double n = 0; n <= 100; n += 0.5) g.OnFix(Fix(n, 0, 0));
            g.Working = false; // headland: the pass is finished
            g.OnFix(Fix(101, 3, 90));
            Assert.That(g.ContourState.HasPass, Is.True);
            // Coming back 6.5 m beside it: pass 1 (or -1), half a metre off.
            g.OnFix(Fix(90, 6.5, 180));
            GuidanceSnapshot s = g.GetSnapshot();
            Assert.That(s.ContourGuidance, Is.True);
            Assert.That(Math.Abs(s.Result.Pass), Is.EqualTo(1));
            Assert.That(Math.Abs(s.Result.CrossTrackMeters), Is.EqualTo(0.5).Within(0.05));
        }

        [Test]
        public void LineAlongOneSideIsOpenWithParallelPasses()
        {
            // 200 m east-west, 100 m north-south.
            var field = new Field { Id = "f", Boundary = new List<TrackPoint> { Wgs(0, 0), Wgs(0, 200), Wgs(100, 200), Wgs(100, 0) } };
            List<FieldSide> sides = FieldLines.Sides(field);
            int south = sides.FindIndex(x => x.Compass == "South");
            AbLine line = FieldLines.AlongSide(field, south, 6, "South edge");
            Assert.That(line.IsClosed, Is.False);
            Assert.That(line.Kind, Is.EqualTo(LineKind.Straight)); // a straight side gives a straight line
            LocalPlane p = line.CreatePlane();
            GeoPoint a = p.ToLocal(line.LatitudeA, line.LongitudeA), b = p.ToLocal(line.LatitudeB, line.LongitudeB);
            var fp = field.CreatePlane();
            Assert.That(fp.ToLocal(line.LatitudeA, line.LongitudeA).Northing, Is.EqualTo(3).Within(0.05)); // half a pass inside
            Assert.That(a.DistanceTo(b), Is.EqualTo(200).Within(0.5));
        }

        [Test]
        public void LineAlongACurvedSideFollowsTheCurve()
        {
            // The south edge bows out in an arc; the other three sides are straight.
            var b = new List<TrackPoint>();
            for (int e = 0; e <= 200; e += 10) b.Add(Wgs(-15 * Math.Sin(Math.PI * e / 200.0), e));
            b.Add(Wgs(100, 200)); b.Add(Wgs(100, 0));
            var field = new Field { Id = "f", Boundary = b };
            List<FieldSide> sides = FieldLines.Sides(field);
            int longest = sides.IndexOf(sides.OrderByDescending(x => x.LengthMeters).First());
            AbLine line = FieldLines.AlongSide(field, longest, 6, "Curved edge");
            Assert.That(line.Kind, Is.EqualTo(LineKind.Curve));
            Assert.That(line.Points.Count, Is.GreaterThan(5));
            Assert.That(line.IsClosed, Is.False);
        }
    }
}
