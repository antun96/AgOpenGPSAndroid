using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using AgOpenGPS.Mobile.Core.Guidance;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class JobExportTests
    {
        private static readonly LocalPlane Plane = new LocalPlane(45.5, 16.5);

        private static Field Field()
        {
            var b = new List<TrackPoint>();
            foreach (GeoPoint g in new[] { new GeoPoint(0, 0), new GeoPoint(0, 100), new GeoPoint(100, 100), new GeoPoint(100, 0) })
            {
                Plane.ToWgs84(g, out double lat, out double lon);
                b.Add(new TrackPoint(lat, lon));
            }
            return new Field { Id = "f1", Name = "North", Boundary = b };
        }

        private static Job SprayJob() => new Job
        {
            Id = "j1", FieldId = "f1", FieldName = "North", Crop = "Wheat",
            StartUtc = new DateTime(2026, 5, 10, 7, 0, 0, DateTimeKind.Utc), EndUtc = new DateTime(2026, 5, 10, 8, 30, 0, DateTimeKind.Utc),
            WorkingSeconds = 4500, WorkedSquareMeters = 9600, WorkingMeters = 3200, ImplementName = "Sprayer", ImplementWidth = 24,
            WorkType = "Spraying", Note = "Light wind from the north, sprayed before the rain",
            WaterLitersPerHa = 200,
            Inputs = new List<JobInput> { new JobInput { Product = "Herbicide X", Dose = 2.5, Unit = "l/ha", Target = "weeds" } },
        };

        private static List<TrackPiece> Track(string id) => new List<TrackPiece>
        {
            new TrackPiece { StartUtc = new DateTime(2026, 5, 10, 7, 5, 0, DateTimeKind.Utc), EndUtc = new DateTime(2026, 5, 10, 7, 40, 0, DateTimeKind.Utc),
                Points = new List<TrackPoint> { new TrackPoint(45.5, 16.5), new TrackPoint(45.5005, 16.5) } },
            new TrackPiece { StartUtc = new DateTime(2026, 5, 10, 7, 50, 0, DateTimeKind.Utc), EndUtc = new DateTime(2026, 5, 10, 8, 25, 0, DateTimeKind.Utc) },
        };

        [Test]
        public void JsonHasEverything()
        {
            string json = JobExport.ToJson(new[] { SprayJob() }, id => Field(), Track, DateTime.UtcNow);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement job = doc.RootElement.GetProperty("jobs")[0];
            Assert.That(doc.RootElement.GetProperty("type").GetString(), Is.EqualTo(JobExport.Type));
            Assert.That(job.GetProperty("worked_ha").GetDouble(), Is.EqualTo(0.96).Within(1e-9));
            Assert.That(job.GetProperty("field").GetProperty("name").GetString(), Is.EqualTo("North"));
            Assert.That(job.GetProperty("products")[0].GetProperty("total").GetDouble(), Is.EqualTo(2.4).Within(1e-9));
            Assert.That(job.GetProperty("products")[0].GetProperty("total_unit").GetString(), Is.EqualTo("l"));
            Assert.That(job.GetProperty("track").GetArrayLength(), Is.EqualTo(2));
            Assert.That(job.GetProperty("water_l_per_ha").GetDouble(), Is.EqualTo(200));
        }

        [Test]
        public void IsoXmlTaskOnItsFieldWithTimesProductsAndComments()
        {
            string xml = IsoXml.ToTaskData(new[] { Field() }, id => new AbLine[0], new[] { SprayJob() }, Track);
            XElement root = XDocument.Parse(xml).Root;
            XElement tsk = root.Element("TSK");
            Assert.That((string)tsk.Attribute("E"), Is.EqualTo((string)root.Element("PFD").Attribute("A")));
            Assert.That((string)tsk.Attribute("G"), Is.EqualTo("4"));
            Assert.That(tsk.Elements("TIM").Count(), Is.EqualTo(2));
            Assert.That((string)tsk.Element("TIM").Attribute("A"), Is.EqualTo("2026-05-10T07:05:00Z"));
            Assert.That((string)root.Element("PDT").Attribute("B"), Is.EqualTo("Herbicide X"));
            Assert.That((string)tsk.Element("PAN").Attribute("A"), Is.EqualTo((string)root.Element("PDT").Attribute("A")));
            var comments = tsk.Elements("CAN").Select(c => (string)c.Attribute("C")).ToList();
            Assert.That(comments.All(c => c.Length <= 32), Is.True);
            Assert.That(string.Join(" ", comments), Does.Contain("Herbicide X: 2.5 l/ha, total 2.4 l"));
            // The fields still import from the same file.
            Assert.That(IsoXml.Parse(xml).Single().Name, Is.EqualTo("North"));
        }
    }
}
