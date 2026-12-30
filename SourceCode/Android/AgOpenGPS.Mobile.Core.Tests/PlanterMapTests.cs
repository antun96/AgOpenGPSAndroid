using System;
using System.IO;
using AgOpenGPS.Mobile.Core;
using AgOpenGPS.Mobile.Core.Guidance;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class PlanterMapTests
    {
        [Test]
        public void AutoWork_FollowsThePlanter_AndPausesAfterASwitchByHand()
        {
            var a = new PlanterAutoWork();
            bool work = false;
            void Msg(bool planter, bool fresh = true) { bool? w = a.Update(true, fresh, planter, work); if (w.HasValue) work = w.Value; }

            Msg(true); Assert.That(work, Is.True, "lowered and moving: on");
            Msg(false); Assert.That(work, Is.False, "raised or standing: off");
            Msg(true); Assert.That(work, Is.True);
            Msg(false, fresh: false); Assert.That(work, Is.True, "no message: unchanged");

            work = false; a.ManualSwitch();          // the driver switches off by hand while sowing
            Msg(true); Assert.That(work, Is.False, "paused");
            Msg(false); Msg(true);                   // raised and lowered again
            Assert.That(work, Is.True, "automatic again");
            Assert.That(a.Update(false, true, false, work), Is.Null, "setting off: nothing changes");
        }

        [Test]
        public void Quality_IsCounted_LatestWins_AndSaved()
        {
            var map = new CoverageMap(45.8, 16.0);
            // A 10 x 1 m strip red, then its first half repainted green.
            map.PaintQuality(new GeoPoint(0, 0), new GeoPoint(0, 1), new GeoPoint(10, 1), new GeoPoint(10, 0), CoverageMap.QualityAlarm);
            Assert.That(map.AlarmSquareMeters, Is.EqualTo(10).Within(0.3));
            map.PaintQuality(new GeoPoint(0, 0), new GeoPoint(0, 1), new GeoPoint(5, 1), new GeoPoint(5, 0), CoverageMap.QualityOk);
            Assert.That(map.AlarmSquareMeters, Is.EqualTo(5).Within(0.3));

            string path = Path.Combine(Path.GetTempPath(), "cov-" + Guid.NewGuid() + ".bin");
            try
            {
                map.Save(path);
                CoverageMap back = CoverageMap.Load(path);
                Assert.That(back.AlarmSquareMeters, Is.EqualTo(map.AlarmSquareMeters));
                Assert.That(back.CopyQuality(0, 0), Is.Not.Null);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void OldFiles_WithoutQuality_StillLoad()
        {
            string path = Path.Combine(Path.GetTempPath(), "cov1-" + Guid.NewGuid() + ".bin");
            try
            {
                using (var w = new BinaryWriter(File.Create(path), System.Text.Encoding.ASCII))
                {
                    w.Write("AOGCOV1"); w.Write(45.8); w.Write(16.0); w.Write(CoverageMap.CellSize);
                    w.Write(1); w.Write(0); w.Write(0);
                    var counts = new byte[CoverageMap.TileCells * CoverageMap.TileCells];
                    counts[0] = 1; counts[1] = 2;
                    w.Write(counts);
                }
                CoverageMap m = CoverageMap.Load(path);
                Assert.That(m, Is.Not.Null);
                Assert.That(m.CoveredSquareMeters, Is.EqualTo(2 * CoverageMap.CellSize * CoverageMap.CellSize));
                Assert.That(m.CopyQuality(0, 0), Is.Null);
            }
            finally { File.Delete(path); }
        }

        private static readonly LocalPlane Plane = new LocalPlane(45.8150, 15.9819);

        private static GnssFix At(double n, double e, double heading)
        {
            Plane.ToWgs84(new GeoPoint(n, e), out double lat, out double lon);
            return new GnssFix { Latitude = lat, Longitude = lon, FixQuality = 4, SpeedKmh = 6, HeadingTrue = heading, ReceivedUtc = DateTime.UtcNow };
        }

        [Test]
        public void TheWorkedStrip_IsPaintedRowByRow()
        {
            // 4 rows on a 3 m implement driving north: row 3 (third from the left) in alarm.
            var g = new GuidanceEngine { ToolWidth = 3.0 };
            g.Working = true;
            g.SetRowQuality(new[] { CoverageMap.QualityOk, CoverageMap.QualityOk, CoverageMap.QualityAlarm, CoverageMap.QualityOk }, DateTime.UtcNow);
            for (int k = 0; k <= 40; k++) g.OnFix(At(k * 0.5, 0, 0));
            GuidanceSnapshot s = g.GetSnapshot();
            // 20 m driven; one row is 0.75 m wide: about 15 m² red.
            Assert.That(s.RowAlarmSquareMeters, Is.EqualTo(15).Within(2.5));
            Assert.That(s.RowWarnSquareMeters, Is.EqualTo(0));

            // Which side: the red strip is right of the centre (row 3 of 4, counted from the left).
            CoverageMap map = g.Coverage;
            GeoPoint centre = map.Plane.ToLocal(At(10, 0, 0).Latitude, At(10, 0, 0).Longitude);
            GeoPoint red = new GeoPoint(centre.Northing, centre.Easting + 0.375);
            int x = (int)Math.Floor(red.Easting / CoverageMap.CellSize), y = (int)Math.Floor(red.Northing / CoverageMap.CellSize);
            int tx = (int)Math.Floor((double)x / CoverageMap.TileCells), ty = (int)Math.Floor((double)y / CoverageMap.TileCells);
            byte[] q = map.CopyQuality(tx, ty);
            Assert.That(q[(y - ty * CoverageMap.TileCells) * CoverageMap.TileCells + (x - tx * CoverageMap.TileCells)], Is.EqualTo(CoverageMap.QualityAlarm));
        }

        [Test]
        public void OldRowColours_AreNotPainted()
        {
            var g = new GuidanceEngine { ToolWidth = 3.0 };
            g.Working = true;
            g.SetRowQuality(new[] { CoverageMap.QualityAlarm }, DateTime.UtcNow.AddSeconds(-10));
            for (int k = 0; k <= 20; k++) g.OnFix(At(k * 0.5, 0, 0));
            Assert.That(g.GetSnapshot().RowAlarmSquareMeters, Is.EqualTo(0));
        }
    }
}
