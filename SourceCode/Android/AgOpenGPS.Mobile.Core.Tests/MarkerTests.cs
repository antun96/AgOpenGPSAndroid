using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AgOpenGPS.Mobile.Core;
using AgOpenGPS.Mobile.Core.Guidance;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class MarkerTests
    {
        private static readonly LocalPlane Plane = new LocalPlane(45.8150, 15.9819);

        private static FieldMarker At(double n, double e, MarkerKind kind = MarkerKind.Stone)
        {
            Plane.ToWgs84(new GeoPoint(n, e), out double lat, out double lon);
            return new FieldMarker { FieldId = "f", Latitude = lat, Longitude = lon, Kind = kind };
        }

        private static List<(FieldMarker Marker, double Meters)> Drive(MarkerWatch w, IEnumerable<FieldMarker> markers, double n, double e, double heading, double speed = 8)
        {
            Plane.ToWgs84(new GeoPoint(n, e), out double lat, out double lon);
            return w.Update(markers, lat, lon, heading, speed);
        }

        [Test]
        public void Store_AddUpdateDelete_KeptAfterRestart()
        {
            string dir = Path.Combine(Path.GetTempPath(), "aog-mk-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "markers.json");
            try
            {
                var store = new MarkerStore(path);
                FieldMarker a = store.Add(At(10, 0));
                store.Add(At(20, 0, MarkerKind.WetSpot).Also(m => m.FieldId = "other"));
                store.Update(a.Id, MarkerKind.Pole, "  power pole  ");
                var again = new MarkerStore(path);
                Assert.That(again.For("f").Single().Kind, Is.EqualTo(MarkerKind.Pole));
                Assert.That(again.For("f").Single().Note, Is.EqualTo("power pole"));
                Assert.That(File.ReadAllText(path), Does.Contain("\"Pole\""), "kinds are stored by name");
                again.DeleteForField("other");
                again.Delete(a.Id);
                Assert.That(new MarkerStore(path).All, Is.Empty);
            }
            finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        }

        [Test]
        public void Warns_OnceWhenAhead_AndAgainOnlyAfterLeaving()
        {
            var w = new MarkerWatch();
            var markers = new[] { At(50, 0) };
            Assert.That(Drive(w, markers, 0, 0, 0), Is.Empty, "50 m away");
            var hit = Drive(w, markers, 36, 0, 0);
            Assert.That(hit.Count, Is.EqualTo(1));
            Assert.That(hit[0].Meters, Is.EqualTo(14).Within(0.1));
            Assert.That(Drive(w, markers, 40, 0, 0), Is.Empty, "once");
            Assert.That(Drive(w, markers, 90, 0, 0), Is.Empty, "far past: armed again");
            Assert.That(Drive(w, markers, 62, 0, 180).Count, Is.EqualTo(1), "coming back the other way");
        }

        [Test]
        public void NoWarning_ForMarkersBehindOrBeside_OrWhenStanding()
        {
            var w = new MarkerWatch();
            Assert.That(Drive(w, new[] { At(-10, 0) }, 0, 0, 0), Is.Empty, "behind");
            Assert.That(Drive(w, new[] { At(0, 12) }, 0, 0, 0), Is.Empty, "beside, 90 degrees");
            Assert.That(Drive(w, new[] { At(10, 0) }, 0, 0, 0, speed: 0), Is.Empty, "standing still");
            Assert.That(Drive(w, new[] { At(-3, 0) }, 0, 0, 0).Count, Is.EqualTo(1), "very close counts whatever the heading");
        }

        [Test]
        public void HoursLeft_UsesTheJobsOwnPace_OnceItRanLongEnough()
        {
            var job = new Job { WorkingSeconds = 1800, WorkedSquareMeters = 15000 }; // 1.5 ha in 30 min = 3 ha/h
            Assert.That(WorkEstimate.HoursLeft(6, job, 10, 6), Is.EqualTo(2).Within(1e-9));
            var young = new Job { WorkingSeconds = 120, WorkedSquareMeters = 1000 };
            // 10 km/h x 6 m = 6 ha/h, 80 % = 4.8 ha/h
            Assert.That(WorkEstimate.HoursLeft(4.8, young, 10, 6), Is.EqualTo(1).Within(1e-9));
            Assert.That(double.IsNaN(WorkEstimate.HoursLeft(5, null, 0, 6)), Is.True, "standing, no pace");
            Assert.That(double.IsNaN(WorkEstimate.HoursLeft(0, job, 10, 6)), Is.True, "nothing left");
        }

        [TestCase(0.4, "24 min")]
        [TestCase(1.1667, "1 h 10 min")]
        [TestCase(0.001, "1 min")]
        [TestCase(30, "> 24 h")]
        public void Format(double hours, string text) => Assert.That(WorkEstimate.Format(hours), Is.EqualTo(text));

        [Test]
        public void Backup_CarriesTheMarkers() => Assert.That(Backup.IsDataFile("markers.json"), Is.True);
    }
}
