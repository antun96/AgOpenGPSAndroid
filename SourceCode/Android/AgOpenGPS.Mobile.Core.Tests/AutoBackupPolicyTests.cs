using System;
using System.Linq;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class AutoBackupPolicyTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 30, 18, 0, 0, DateTimeKind.Utc);

        [Test]
        public void DailyAndAfterAJob()
        {
            Assert.That(AutoBackupPolicy.Due(DateTime.MinValue, Now, DateTime.MinValue), Is.True);
            Assert.That(AutoBackupPolicy.Due(Now.AddHours(-25), Now, DateTime.MinValue), Is.True);
            Assert.That(AutoBackupPolicy.Due(Now.AddHours(-3), Now, DateTime.MinValue), Is.False);
            Assert.That(AutoBackupPolicy.Due(Now.AddHours(-3), Now, Now.AddHours(-1)), Is.True);   // a job ended since
            Assert.That(AutoBackupPolicy.Due(Now.AddMinutes(-5), Now, Now.AddMinutes(-1)), Is.False); // not every few minutes
        }

        [Test]
        public void KeepsTheNewestTenAutomaticOnes()
        {
            var names = Enumerable.Range(1, 14).Select(i => AutoBackupPolicy.FileName(new DateTime(2026, 12, i, 18, 0, 0))).ToList();
            names.Add("My own backup.json");
            var delete = AutoBackupPolicy.ToDelete(names);
            Assert.That(delete, Has.Count.EqualTo(4));
            Assert.That(delete, Does.Contain(AutoBackupPolicy.FileName(new DateTime(2026, 12, 1, 18, 0, 0))));
            Assert.That(delete, Does.Not.Contain("My own backup.json"));
        }
    }
}
