using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class FeatureLockTests
    {
        [Test]
        public void WrongCodesDoNotUnlock()
        {
            Assert.That(FeatureLock.UnlocksAutoSteer(""), Is.False);
            Assert.That(FeatureLock.UnlocksAutoSteer("000000"), Is.False);
            Assert.That(FeatureLock.UnlocksAutoSteer("123456"), Is.False);
            Assert.That(FeatureLock.Hash("x"), Has.Length.EqualTo(64));
        }

        [Test]
        public void TheRealCodeUnlocks()
        {
            // The code is not in the (public) repository: it is given in CENTRIRANJE_AUTOSTEER_CODE when checking.
            string code = System.Environment.GetEnvironmentVariable("CENTRIRANJE_AUTOSTEER_CODE");
            Assume.That(code, Is.Not.Null.And.Not.Empty, "set CENTRIRANJE_AUTOSTEER_CODE to check the real code");
            Assert.That(FeatureLock.UnlocksAutoSteer(code), Is.True);
            Assert.That(FeatureLock.UnlocksAutoSteer(" " + code + " "), Is.True);
        }
    }
}
