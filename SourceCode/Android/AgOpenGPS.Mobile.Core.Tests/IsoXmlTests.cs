using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AgOpenGPS.Mobile.Core.Guidance;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class IsoXmlTests
    {
        private static readonly LocalPlane Plane = new LocalPlane(45.5, 16.5);

        private static List<TrackPoint> Square(double from, double to)
        {
            var list = new List<TrackPoint>();
            foreach (GeoPoint g in new[] { new GeoPoint(from, from), new GeoPoint(from, to), new GeoPoint(to, to), new GeoPoint(to, from) })
            {
                Plane.ToWgs84(g, out double lat, out double lon);
                list.Add(new TrackPoint(lat, lon));
            }
            return list;
        }

        private static Field Sample()
        {
            return new Field
            {
                Id = "f1",
                Name = "Kod šume",
                Boundary = Square(0, 100),
                Holes = new List<List<TrackPoint>> { Square(40, 60) },
                Headland = Square(12, 88),
            };
        }

        private static List<AbLine> Lines()
        {
            List<TrackPoint> sq = Square(0, 100);
            return new List<AbLine>
            {
                new AbLine { Name = "AB 1", Kind = LineKind.Straight, LatitudeA = sq[0].Latitude, LongitudeA = sq[0].Longitude, LatitudeB = sq[1].Latitude, LongitudeB = sq[1].Longitude },
                new AbLine { Name = "Curve", Kind = LineKind.Curve, Points = sq.Take(3).ToList(), LatitudeA = sq[0].Latitude, LongitudeA = sq[0].Longitude, LatitudeB = sq[2].Latitude, LongitudeB = sq[2].Longitude },
                new AbLine { Name = "Pivot", Kind = LineKind.Pivot, LatitudeA = sq[0].Latitude, LongitudeA = sq[0].Longitude, LatitudeB = sq[1].Latitude, LongitudeB = sq[1].Longitude },
            };
        }

        [Test]
        public void ExportThenImportKeepsBoundaryObstaclesHeadlandAndLines()
        {
            string xml = IsoXml.ToTaskData(new[] { Sample() }, id => Lines());
            Assert.That(xml, Does.Contain("<ISO11783_TaskData"));
            Assert.That(xml, Does.Contain("encoding=\"UTF-8\"").IgnoreCase);

            ImportedField f = IsoXml.Parse(xml).Single();
            Assert.That(f.Name, Is.EqualTo("Kod šume"));
            Assert.That(f.Boundary, Has.Count.EqualTo(4));
            Assert.That(f.Holes, Has.Count.EqualTo(1));
            Assert.That(f.Headland, Has.Count.EqualTo(4));
            Assert.That(f.Lines.Select(l => l.Kind), Is.EqualTo(new[] { LineKind.Straight, LineKind.Curve, LineKind.Pivot }));
            Assert.That(f.Lines[2].PivotRadius, Is.EqualTo(100).Within(0.01));
            Assert.That(new Field { Boundary = f.Boundary, Holes = f.Holes }.AreaHectares, Is.EqualTo(0.96).Within(0.001));
        }

        [Test]
        public void ZipRoundTripAndDetection()
        {
            byte[] zip = IsoXml.ToZip(new[] { Sample() }, id => Lines());
            Assert.That(IsoXml.IsZip(zip), Is.True);
            List<ImportedField> fields = FieldImport.Parse(zip, "x");
            Assert.That(fields.Single().Lines, Has.Count.EqualTo(3));
        }

        [Test]
        public void Version3FileWithGuidanceLineString()
        {
            string xml = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<ISO11783_TaskData VersionMajor=""3"" VersionMinor=""3"" DataTransferOrigin=""1"">
  <PFD A=""PFD-1"" C=""North"" D=""10000"">
    <PLN A=""1"">
      <LSG A=""1"">
        <PNT A=""2"" C=""45.00"" D=""16.00""/><PNT A=""2"" C=""45.00"" D=""16.01""/>
        <PNT A=""2"" C=""45.01"" D=""16.01""/><PNT A=""2"" C=""45.01"" D=""16.00""/><PNT A=""2"" C=""45.00"" D=""16.00""/>
      </LSG>
    </PLN>
    <PLN A=""6""><LSG A=""1""><PNT A=""2"" C=""45.004"" D=""16.004""/><PNT A=""2"" C=""45.004"" D=""16.005""/><PNT A=""2"" C=""45.005"" D=""16.005""/></LSG></PLN>
    <LSG A=""5"" B=""Edge""><PNT A=""6"" C=""45.00"" D=""16.00""/><PNT A=""7"" C=""45.01"" D=""16.00""/></LSG>
  </PFD>
</ISO11783_TaskData>";
            ImportedField f = FieldImport.Parse(xml, "x").Single();
            Assert.That(f.Name, Is.EqualTo("North"));
            Assert.That(f.Boundary, Has.Count.EqualTo(4));
            Assert.That(f.Holes, Has.Count.EqualTo(1));
            Assert.That(f.Lines.Single().Name, Is.EqualTo("Edge"));
            Assert.That(f.Lines.Single().Kind, Is.EqualTo(LineKind.Straight));
        }

        [Test]
        public void FieldsInSeparateFilesAskForTheZip()
        {
            string xml = @"<ISO11783_TaskData VersionMajor=""4"" VersionMinor=""2""><XFR A=""PFD00001"" B=""1""/></ISO11783_TaskData>";
            var ex = Assert.Throws<FormatException>(() => IsoXml.Parse(xml));
            Assert.That(ex.Message, Does.Contain("zip"));
        }
    }
}
