using System;
using System.Collections.Generic;

namespace AgOpenGPS.Mobile.Core.Guidance
{
    /// <summary>
    /// Tramlines: every Nth pass of the seed drill leaves wheel tracks for the sprayer. Pass numbers
    /// are those of the guidance (0 = the recorded line, negative on its left).
    /// </summary>
    public static class Tramlines
    {
        /// <summary>True when <paramref name="pass"/> is a tramline pass of the line.</summary>
        public static bool IsTramline(AbLine line, int pass) => line != null && IsTramline(pass, line.TramEvery, line.TramFirst);

        public static bool IsTramline(int pass, int every, int first)
        {
            if (every <= 0) return false;
            int k = (pass - first) % every;
            return k == 0;
        }

        /// <summary>
        /// How many passes apart the tramlines are for a sprayer of <paramref name="sprayerWidth"/>
        /// after a drill making passes <paramref name="passWidth"/> apart; 0 when it does not come out
        /// close to a whole number (then the sprayer width and drill width do not match).
        /// </summary>
        public static int EveryFor(double sprayerWidth, double passWidth)
        {
            if (sprayerWidth <= 0 || passWidth <= 0) return 0;
            double n = sprayerWidth / passWidth;
            int r = (int)Math.Round(n);
            return r >= 2 && Math.Abs(n - r) < 0.05 ? r : 0;
        }

        /// <summary>
        /// The pass of the first tramline when the recorded line (pass 0) runs along the field edge:
        /// the sprayer's middle half its width in from the edge. For an even count the tramline falls
        /// between two passes; the pass just inside is given (the drill then makes the tramline with
        /// its half-width shut-off).
        /// </summary>
        public static int FirstFromEdge(int every) => every <= 0 ? 0 : (every - 1) / 2;

        /// <summary>
        /// The two wheel tracks of a tramline pass: the pass line moved half the track width to each
        /// side. Points are on the line's plane, like <see cref="AbLine.PassPolyline"/>.
        /// </summary>
        public static (List<GeoPoint> Left, List<GeoPoint> Right) WheelTracks(List<GeoPoint> pass, double trackWidth)
        {
            var left = new List<GeoPoint>(pass.Count);
            var right = new List<GeoPoint>(pass.Count);
            double half = Math.Max(0, trackWidth) / 2;
            for (int i = 0; i < pass.Count; i++)
            {
                GeoPoint? prev = i > 0 ? pass[i - 1] : (GeoPoint?)null;
                GeoPoint? next = i < pass.Count - 1 ? pass[i + 1] : (GeoPoint?)null;
                left.Add(Geometry.OffsetPoint(pass[i], prev, next, -half));
                right.Add(Geometry.OffsetPoint(pass[i], prev, next, half));
            }
            return (left, right);
        }
    }
}
