using System;
using Android.Media;
using AgOpenGPS.Mobile.Core;

namespace AgOpenGPS.Droid
{
    /// <summary>
    /// Steering by ear (see <see cref="GuidanceBeeps"/>): short beeps, faster the further off the
    /// line; a high tone to steer right, a low tone to steer left. Played as navigation guidance,
    /// so the tablet's media volume sets how loud.
    /// </summary>
    public sealed class GuidanceBeeper : IDisposable
    {
        private const int Rate = 22050, BeepMs = 70;
        private AudioTrack _high, _low;
        private DateTime _lastBeep = DateTime.MinValue;

        private static AudioTrack Tone(double hz)
        {
            int n = Rate * BeepMs / 1000;
            var pcm = new short[n];
            for (int i = 0; i < n; i++)
            {
                // A short fade in and out, so the beep does not click.
                double env = Math.Min(1, Math.Min(i, n - i) / (Rate * 0.008));
                pcm[i] = (short)(Math.Sin(2 * Math.PI * hz * i / Rate) * 0.6 * short.MaxValue * env);
            }
            var track = new AudioTrack.Builder()
                .SetAudioAttributes(new AudioAttributes.Builder()
                    .SetUsage(AudioUsageKind.AssistanceNavigationGuidance)
                    .SetContentType(AudioContentType.Sonification).Build())
                .SetAudioFormat(new AudioFormat.Builder().SetEncoding(Encoding.Pcm16bit).SetSampleRate(Rate).SetChannelMask(ChannelOut.Mono).Build())
                .SetBufferSizeInBytes(n * 2)
                .SetTransferMode(AudioTrackMode.Static)
                .Build();
            track.Write(pcm, 0, n);
            return track;
        }

        /// <summary>
        /// Called about ten times a second with the cross-track error (NaN = no guidance now: quiet).
        /// Beeps when the time for the next one has come.
        /// </summary>
        public void Update(double crossTrackMeters, double quietMeters)
        {
            var (interval, steerRight) = GuidanceBeeps.Plan(crossTrackMeters, quietMeters);
            if (interval <= 0) return;
            DateTime now = DateTime.UtcNow;
            if ((now - _lastBeep).TotalMilliseconds < interval) return;
            _lastBeep = now;
            try
            {
                AudioTrack t = steerRight ? (_high ??= Tone(1400)) : (_low ??= Tone(600));
                t.Stop();
                t.ReloadStaticData();
                t.Play();
            }
            catch (Exception) { /* no audio now: guidance goes on without sound */ }
        }

        public void Dispose()
        {
            try { _high?.Release(); _low?.Release(); } catch (Exception) { }
            _high = _low = null;
        }
    }
}
