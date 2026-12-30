using System;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class SunTests
    {
        // Zagreb, 45.8 N 16.0 E (UTC+1 in winter, +2 in summer).
        private const double Lat = 45.815, Lon = 15.982;

        [Test]
        public void MiddayInSummerTheSunIsHigh()
        {
            // 21 June, about 11:00 UTC (solar noon): 90 - 45.8 + 23.4 = about 67.6 degrees.
            double el = Sun.Elevation(Lat, Lon, new DateTime(2026, 6, 21, 10, 56, 0, DateTimeKind.Utc));
            Assert.That(el, Is.EqualTo(67.6).Within(0.5));
        }

        [Test]
        public void MiddayInWinterTheSunIsLow()
        {
            double el = Sun.Elevation(Lat, Lon, new DateTime(2026, 12, 21, 10, 54, 0, DateTimeKind.Utc));
            Assert.That(el, Is.EqualTo(20.8).Within(0.5));
        }

        [Test]
        public void DayAndNightSwitchAroundSunriseAndSunset()
        {
            // Winter in Zagreb: sunrise about 07:30 local (06:30 UTC), sunset about 16:15 local (15:15 UTC).
            Assert.That(Sun.IsDay(Lat, Lon, new DateTime(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc)), Is.False);  // 4:00 local
            Assert.That(Sun.IsDay(Lat, Lon, new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc)), Is.True);   // 10:00 local
            Assert.That(Sun.IsDay(Lat, Lon, new DateTime(2026, 12, 21, 15, 20, 0, DateTimeKind.Utc)), Is.True); // just after sunset: dusk
            Assert.That(Sun.IsDay(Lat, Lon, new DateTime(2026, 12, 21, 17, 0, 0, DateTimeKind.Utc)), Is.False); // 18:00 local
        }
    }
}
