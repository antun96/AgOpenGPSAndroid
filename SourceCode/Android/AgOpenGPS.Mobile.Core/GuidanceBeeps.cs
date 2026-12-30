using System;

namespace AgOpenGPS.Mobile.Core
{
    /// <summary>
    /// Steering by ear: beeps that come faster the further the tractor is off the line. A high tone
    /// means steer right, a low tone steer left. Silent close to the line, and far off it (changing
    /// passes, turning).
    /// </summary>
    public static class GuidanceBeeps
    {
        /// <summary>Slowest beat, just outside the quiet band, and fastest, half a metre beyond it.</summary>
        public const int SlowMs = 1000, FastMs = 150;
        /// <summary>Further off than this is not drifting but changing passes: no beeps.</summary>
        public const double SilentBeyondMeters = 1.5;

        /// <summary>
        /// Time between beeps (0 = quiet) and which way to steer, for a cross-track error
        /// (positive = the tractor is right of the line, so steer left).
        /// </summary>
        public static (int IntervalMs, bool SteerRight) Plan(double crossTrackMeters, double quietMeters)
        {
            if (double.IsNaN(crossTrackMeters)) return (0, false);
            double off = Math.Abs(crossTrackMeters);
            quietMeters = Math.Max(0.01, quietMeters);
            if (off <= quietMeters || off > SilentBeyondMeters) return (0, false);
            double k = Math.Min(1, (off - quietMeters) / 0.5);
            int interval = (int)Math.Round(SlowMs + (FastMs - SlowMs) * k);
            return (interval, crossTrackMeters < 0);
        }
    }
}
