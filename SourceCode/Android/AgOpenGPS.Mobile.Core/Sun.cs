using System;

namespace AgOpenGPS.Mobile.Core
{
    /// <summary>The sun's height above the horizon, for switching day and night colours by themselves.</summary>
    public static class Sun
    {
        /// <summary>
        /// Day colours while the sun is higher than this (degrees). A little below the horizon, so
        /// the screen stays light in the short dusk after sunset and turns light at dawn.
        /// </summary>
        public const double DayAboveDegrees = -3;

        /// <summary>Sun elevation in degrees at a place and moment (NOAA approximation, good to a fraction of a degree).</summary>
        public static double Elevation(double latitude, double longitude, DateTime utc)
        {
            utc = utc.Kind == DateTimeKind.Local ? utc.ToUniversalTime() : utc;
            double jd = utc.ToOADate() + 2415018.5;           // Julian day
            double t = (jd - 2451545.0) / 36525.0;            // Julian centuries since J2000

            double l0 = Mod360(280.46646 + t * (36000.76983 + t * 0.0003032));
            double m = 357.52911 + t * (35999.05029 - 0.0001537 * t);
            double e = 0.016708634 - t * (0.000042037 + 0.0000001267 * t);
            double mr = Rad(m);
            double c = Math.Sin(mr) * (1.914602 - t * (0.004817 + 0.000014 * t))
                     + Math.Sin(2 * mr) * (0.019993 - 0.000101 * t) + Math.Sin(3 * mr) * 0.000289;
            double trueLong = l0 + c;
            double omega = 125.04 - 1934.136 * t;
            double lambda = trueLong - 0.00569 - 0.00478 * Math.Sin(Rad(omega));
            double eps0 = 23 + (26 + (21.448 - t * (46.815 + t * (0.00059 - t * 0.001813))) / 60) / 60;
            double eps = eps0 + 0.00256 * Math.Cos(Rad(omega));
            double decl = Deg(Math.Asin(Math.Sin(Rad(eps)) * Math.Sin(Rad(lambda))));

            double y = Math.Tan(Rad(eps / 2)); y *= y;
            double eqTime = 4 * Deg(y * Math.Sin(2 * Rad(l0)) - 2 * e * Math.Sin(mr) + 4 * e * y * Math.Sin(mr) * Math.Cos(2 * Rad(l0))
                - 0.5 * y * y * Math.Sin(4 * Rad(l0)) - 1.25 * e * e * Math.Sin(2 * mr)); // minutes

            double minutes = utc.TimeOfDay.TotalMinutes;
            double trueSolarTime = Mod(minutes + eqTime + 4 * longitude, 1440);
            double hourAngle = trueSolarTime / 4 - 180;
            double zenith = Deg(Math.Acos(Math.Max(-1, Math.Min(1,
                Math.Sin(Rad(latitude)) * Math.Sin(Rad(decl)) + Math.Cos(Rad(latitude)) * Math.Cos(Rad(decl)) * Math.Cos(Rad(hourAngle))))));
            return 90 - zenith;
        }

        /// <summary>True when day colours suit: the sun above <see cref="DayAboveDegrees"/>.</summary>
        public static bool IsDay(double latitude, double longitude, DateTime utc) => Elevation(latitude, longitude, utc) > DayAboveDegrees;

        private static double Rad(double d) => d * Math.PI / 180;
        private static double Deg(double r) => r * 180 / Math.PI;
        private static double Mod360(double d) => Mod(d, 360);
        private static double Mod(double a, double n) => ((a % n) + n) % n;
    }
}
