using System.Collections.Generic;
using AgOpenGPS.Mobile.Core.Guidance;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class BoundaryEditorTests
    {
        private static readonly LocalPlane Plane = new LocalPlane(45.5, 16.5);

        private static BoundaryEditor Square(double side = 100)
        {
            var e = new BoundaryEditor(Plane, drawing: true);
            e.Add(new GeoPoint(0, 0));
            e.Add(new GeoPoint(side, 0));
            e.Add(new GeoPoint(side, side));
            e.Add(new GeoPoint(0, side));
            return e;
        }

        [Test]
        public void DrawnSquareHasItsAreaAndFinishesInWgs84()
        {
            BoundaryEditor e = Square();
            Assert.That(e.AreaSquareMeters, Is.EqualTo(10000).Within(0.01));
            List<TrackPoint> b = e.Finish(out string error);
            Assert.That(error, Is.Null);
            Assert.That(b, Has.Count.EqualTo(4));
            Assert.That(b[0].Latitude, Is.EqualTo(45.5).Within(1e-9));
            Assert.That(new Field { Boundary = b }.AreaHectares, Is.EqualTo(1.0).Within(0.001));
        }

        [Test]
        public void DoubleTapOnTheSameSpotAddsOneCorner()
        {
            var e = new BoundaryEditor(Plane, drawing: true);
            Assert.That(e.Add(new GeoPoint(0, 0)), Is.True);
            Assert.That(e.Add(new GeoPoint(0.1, 0.1)), Is.False);
            Assert.That(e.Count, Is.EqualTo(1));
        }

        [Test]
        public void TooFewCornersOrTooSmallIsRefused()
        {
            var e = new BoundaryEditor(Plane, drawing: true);
            e.Add(new GeoPoint(0, 0));
            e.Add(new GeoPoint(50, 0));
            Assert.That(e.Finish(out string error), Is.Null);
            Assert.That(error, Does.Contain("3 corners"));
            Assert.That(Square(5).Finish(out error), Is.Null);
            Assert.That(error, Does.Contain("too small"));
        }

        [Test]
        public void FigureEightIsRefused()
        {
            var e = new BoundaryEditor(Plane, drawing: true);
            e.Add(new GeoPoint(0, 0));
            e.Add(new GeoPoint(100, 100));
            e.Add(new GeoPoint(100, 0));
            e.Add(new GeoPoint(0, 100));
            Assert.That(e.CrossesItself(), Is.True);
            Assert.That(e.Finish(out string error), Is.Null);
            Assert.That(error, Does.Contain("crosses"));
            Assert.That(Square().CrossesItself(), Is.False);
        }

        [Test]
        public void MoveInsertDeleteAndUndo()
        {
            BoundaryEditor e = Square();
            e.BeginMove(2);
            e.MoveTo(2, new GeoPoint(150, 120));
            e.MoveTo(2, new GeoPoint(200, 200)); // a whole drag
            Assert.That(e.Corners[2].Northing, Is.EqualTo(200));

            int i = e.InsertOnEdge(0, new GeoPoint(50, -20));
            Assert.That(i, Is.EqualTo(1));
            Assert.That(e.Count, Is.EqualTo(5));

            Assert.That(e.Delete(1), Is.True);
            Assert.That(e.Count, Is.EqualTo(4));

            Assert.That(e.Undo(), Is.True);           // the delete
            Assert.That(e.Count, Is.EqualTo(5));
            Assert.That(e.Undo(), Is.True);           // the insert
            Assert.That(e.Count, Is.EqualTo(4));
            Assert.That(e.Undo(), Is.True);           // the whole drag in one step
            Assert.That(e.Corners[2].Northing, Is.EqualTo(100));
        }

        [Test]
        public void EditingKeepsAtLeastThreeCornersAndDropsTheRepeatedEnd()
        {
            var boundary = new List<TrackPoint>();
            foreach (var g in new[] { new GeoPoint(0, 0), new GeoPoint(100, 0), new GeoPoint(100, 100), new GeoPoint(0, 0) })
            {
                Plane.ToWgs84(g, out double lat, out double lon);
                boundary.Add(new TrackPoint(lat, lon));
            }
            BoundaryEditor e = BoundaryEditor.ForBoundary(boundary);
            Assert.That(e.Drawing, Is.False);
            Assert.That(e.Count, Is.EqualTo(3));
            Assert.That(e.Delete(0), Is.False);
            Assert.That(e.Changed, Is.False);
            Assert.That(e.EdgeMiddles(), Has.Count.EqualTo(3)); // closed: three edges
        }

        [Test]
        public void NearestCornerRespectsTheReach()
        {
            BoundaryEditor e = Square();
            Assert.That(e.NearestCorner(new GeoPoint(98, 103), 5), Is.EqualTo(2));
            Assert.That(e.NearestCorner(new GeoPoint(50, 50), 5), Is.EqualTo(-1));
            Assert.That(e.EdgeMiddles(), Has.Count.EqualTo(3)); // still drawing: open, three edges
        }

        [Test]
        public void CornersStickToTheLimitEdge()
        {
            var field = new List<GeoPoint> { new GeoPoint(0, 0), new GeoPoint(0, 100), new GeoPoint(100, 100), new GeoPoint(100, 0) };
            BoundaryEditor e = Square(80);
            e.Limit = field;
            e.SnapMeters = 2;
            e.BeginMove(0);
            e.MoveTo(0, new GeoPoint(-15, 30));            // dragged outside the field
            GeoPoint c = e.Corners[0];
            Assert.That(c.Northing, Is.EqualTo(BoundaryEditor.InsideMargin).Within(1e-9));
            Assert.That(c.Easting, Is.EqualTo(30).Within(1e-9));
            Assert.That(Geometry.Contains(field, c), Is.True);

            e.MoveTo(0, new GeoPoint(1.5, 40));            // close to the edge: snaps onto it
            Assert.That(e.Corners[0].Northing, Is.EqualTo(BoundaryEditor.InsideMargin).Within(1e-9));

            e.MoveTo(0, new GeoPoint(10, 40));             // well inside: stays where it is
            Assert.That(e.Corners[0].Northing, Is.EqualTo(10).Within(1e-9));
        }
    }
}
