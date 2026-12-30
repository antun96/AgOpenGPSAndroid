using System.Collections.Generic;
using AgOpenGPS.Mobile.Core.Guidance;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class TramlineTests
    {
        [Test]
        public void EveryNthPassFromTheFirst_OnBothSidesOfTheLine()
        {
            // 24 m sprayer after a 3 m drill: every 8th pass, the first at pass 3.
            Assert.That(Tramlines.EveryFor(24, 3), Is.EqualTo(8));
            Assert.That(Tramlines.FirstFromEdge(8), Is.EqualTo(3));
            var hits = new List<int>();
            for (int p = -16; p <= 20; p++) if (Tramlines.IsTramline(p, 8, 3)) hits.Add(p);
            Assert.That(hits, Is.EqualTo(new[] { -13, -5, 3, 11, 19 }));
        }

        [Test]
        public void OddCountPutsTheTramlineInTheMiddleOfAPass()
        {
            // 18 m sprayer, 6 m drill: every 3rd pass, the first is pass 1 (9 m from the edge).
            Assert.That(Tramlines.EveryFor(18, 6), Is.EqualTo(3));
            Assert.That(Tramlines.FirstFromEdge(3), Is.EqualTo(1));
        }

        [Test]
        public void WidthsThatDoNotMatchGiveZero()
        {
            Assert.That(Tramlines.EveryFor(24, 3.5), Is.EqualTo(0));
            Assert.That(Tramlines.IsTramline(5, 0, 0), Is.False);
        }

        [Test]
        public void WheelTracksAreHalfTheTrackWidthEachSide()
        {
            var pass = new List<GeoPoint> { new GeoPoint(0, 0), new GeoPoint(100, 0) }; // driving north
            var (left, right) = Tramlines.WheelTracks(pass, 2.0);
            Assert.That(left[0].Easting, Is.EqualTo(-1).Within(1e-9));
            Assert.That(right[0].Easting, Is.EqualTo(1).Within(1e-9));
        }
    }
}
