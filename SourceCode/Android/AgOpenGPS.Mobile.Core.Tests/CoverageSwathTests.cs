using System;
using System.Collections.Generic;
using System.IO;
using AgOpenGPS.Mobile.Core.Guidance;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class CoverageSwathTests
    {
        /// <summary>Drives north from (n0, e) to (n1, e) with a 3 m implement in 0.17 m steps (6 km/h at 10 Hz).</summary>
        private static void Drive(CoverageMap map, double e, double n0, double n1, Func<double, byte[]> rows = null)
        {
            double dir = Math.Sign(n1 - n0);
            GeoPoint? pl = null, pr = null;
            for (double n = n0; dir > 0 ? n <= n1 : n >= n1; n += 0.17 * dir)
            {
                var l = new GeoPoint(n, e - 1.5 * dir);
                var r = new GeoPoint(n, e + 1.5 * dir);
                if (pl.HasValue) map.AddSwath(pl.Value, pr.Value, l, r, rows?.Invoke(n));
                pl = l;
                pr = r;
            }
        }

        [Test]
        public void AStraightPass_NeedsFewPoints()
        {
            var map = new CoverageMap(45.8, 16.0);
            Drive(map, 0, 0, 100);
            Assert.That(map.HasSwaths, Is.True);
            Assert.That(map.SwathPointCount, Is.LessThan(60), "about one point per 2 m, not one per 0.17 m step");
            var worked = new List<GeoPoint[]>();
            map.SwathsInView(-10, 110, -10, 10, worked, new List<(GeoPoint[], byte)>());
            Assert.That(worked.Count, Is.GreaterThan(0));
        }

        [Test]
        public void ARowChangingColour_StartsExactlyThere()
        {
            var map = new CoverageMap(45.8, 16.0);
            byte ok = CoverageMap.QualityOk, red = CoverageMap.QualityAlarm;
            Drive(map, 0, 0, 60, n => n >= 20 && n < 30 ? new[] { ok, red } : new[] { ok, ok });
            var rows = new List<(GeoPoint[] Quad, byte Quality)>();
            map.SwathsInView(-10, 70, -10, 10, new List<GeoPoint[]>(), rows);
            Assert.That(rows.Count, Is.GreaterThan(0));
            double minN = double.MaxValue, maxN = double.MinValue;
            foreach (var (q, quality) in rows)
            {
                Assert.That(quality, Is.EqualTo(red));
                foreach (GeoPoint p in q) { minN = Math.Min(minN, p.Northing); maxN = Math.Max(maxN, p.Northing); Assert.That(p.Easting, Is.GreaterThanOrEqualTo(-0.01), "right row only"); }
            }
            Assert.That(minN, Is.EqualTo(20).Within(0.4));
            Assert.That(maxN, Is.EqualTo(30).Within(0.4));
        }

        [Test]
        public void ShapesAreSaved_AndOldFilesFallBackToTheGrid()
        {
            var map = new CoverageMap(45.8, 16.0);
            Drive(map, 0, 0, 50);
            Drive(map, 3, 50, 0);
            string path = Path.Combine(Path.GetTempPath(), "sw-" + Guid.NewGuid() + ".bin");
            try
            {
                map.Save(path);
                CoverageMap back = CoverageMap.Load(path);
                Assert.That(back.HasSwaths, Is.True);
                Assert.That(back.SwathPointCount, Is.EqualTo(map.SwathPointCount + 0).Within(2));
            }
            finally { File.Delete(path); }

            // A worked area from an older file has no shapes: drawn from the grid as before.
            string old = Path.Combine(Path.GetTempPath(), "sw2-" + Guid.NewGuid() + ".bin");
            try
            {
                using (var w = new BinaryWriter(File.Create(old), System.Text.Encoding.ASCII))
                {
                    w.Write("AOGCOV2"); w.Write(45.8); w.Write(16.0); w.Write(CoverageMap.CellSize);
                    w.Write(1); w.Write(0); w.Write(0);
                    var counts = new byte[CoverageMap.TileCells * CoverageMap.TileCells];
                    counts[5] = 1;
                    w.Write(counts); w.Write(false);
                }
                CoverageMap m = CoverageMap.Load(old);
                Drive(m, 0, 0, 20); // worked on with this version
                Assert.That(m.HasSwaths, Is.False);
            }
            finally { File.Delete(old); }
        }

        [Test]
        public void ATenHectareField_StaysSmall()
        {
            // 3 m planter, 333 m passes, 100 passes = 10 ha, slight GNSS wobble.
            var map = new CoverageMap(45.8, 16.0);
            var rnd = new Random(1);
            for (int p = 0; p < 100; p++)
            {
                double e = p * 3;
                bool up = p % 2 == 0;
                GeoPoint? pl = null, pr = null;
                for (double t = 0; t <= 333; t += 0.17)
                {
                    double n = up ? t : 333 - t, d = up ? 1 : -1, wob = (rnd.NextDouble() - 0.5) * 0.04;
                    var l = new GeoPoint(n, e + wob - 1.5 * d);
                    var r = new GeoPoint(n, e + wob + 1.5 * d);
                    if (pl.HasValue) map.AddSwath(pl.Value, pr.Value, l, r, null);
                    pl = l; pr = r;
                }
            }
            Assert.That(map.SwathPointCount, Is.LessThan(25000));
            // Zoomed in: a 60 x 60 m view holds only a few hundred quads.
            var worked = new List<GeoPoint[]>();
            map.SwathsInView(100, 160, 100, 160, worked, new List<(GeoPoint[], byte)>());
            Assert.That(worked.Count, Is.LessThan(1000));
            TestContext.WriteLine($"points {map.SwathPointCount}, quads in a 60 m view {worked.Count}");
        }
    }
}
