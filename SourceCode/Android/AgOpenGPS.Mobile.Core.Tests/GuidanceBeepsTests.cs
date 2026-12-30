using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class GuidanceBeepsTests
    {
        [Test]
        public void QuietOnTheLineAndFarOff()
        {
            Assert.That(GuidanceBeeps.Plan(0.05, 0.10).IntervalMs, Is.EqualTo(0));
            Assert.That(GuidanceBeeps.Plan(2.0, 0.10).IntervalMs, Is.EqualTo(0));
            Assert.That(GuidanceBeeps.Plan(double.NaN, 0.10).IntervalMs, Is.EqualTo(0));
        }

        [Test]
        public void FasterTheFurtherOff()
        {
            int near = GuidanceBeeps.Plan(0.12, 0.10).IntervalMs, mid = GuidanceBeeps.Plan(0.35, 0.10).IntervalMs, far = GuidanceBeeps.Plan(0.8, 0.10).IntervalMs;
            Assert.That(near, Is.GreaterThan(mid));
            Assert.That(mid, Is.GreaterThan(far));
            Assert.That(far, Is.EqualTo(GuidanceBeeps.FastMs));
        }

        [Test]
        public void RightOfTheLineMeansSteerLeft()
        {
            Assert.That(GuidanceBeeps.Plan(0.3, 0.1).SteerRight, Is.False);
            Assert.That(GuidanceBeeps.Plan(-0.3, 0.1).SteerRight, Is.True);
        }
    }
}
