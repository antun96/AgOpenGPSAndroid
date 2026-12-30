using System;
using System.Collections.Generic;
using AgOpenGPS.Mobile.Core;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class PlanterStatsTests
    {
        private static int _seq;

        private static PlanterStatus Status(double distance, bool working, params (int seeds, int misses, int doubles, double spacing)[] rows)
        {
            var s = new PlanterStatus { Sequence = (_seq++) & 0xFFFF, Protocol = 1, ImplementType = 1, Working = working, DistanceMeters = distance, SpeedKmh = 8, TotalHectares = 120, ReceivedUtc = DateTime.UtcNow };
            foreach (var r in rows)
                s.Rows.Add(new PlanterRow { State = RowState.Ok, Seeds = r.seeds, MissesPercent = r.misses, DoublesPercent = r.doubles, SpacingCm = r.spacing });
            return s;
        }

        [Test]
        public void SeedsPerHectare_FromSeedsOverDistance()
        {
            // 70 cm rows, a seed every 20 cm: 10000 / (0.2 * 0.7) = 71 429 seeds/ha.
            var st = new PlanterStats { RowSpacingMeters = 0.70 };
            st.Add(Status(0, true, (0, 0, 0, double.NaN), (0, 0, 0, double.NaN)));
            for (int k = 1; k <= 60; k++) // 2 m per message: 10 seeds; the 2nd row only 9 (a miss)
                st.Add(Status(2 * k, true, (10, 1, 1, 20), (9, 10, 0, 22)));
            PlanterSummary s = st.Summary();
            Assert.That(s.Rows[0].SeedsPerHa, Is.EqualTo(71429).Within(10));
            Assert.That(s.Rows[0].SpacingCm, Is.EqualTo(20).Within(0.01));
            Assert.That(s.Rows[1].SeedsPerHa, Is.EqualTo(64286).Within(10));
            Assert.That(s.Rows[0].SingulationPercent, Is.EqualTo(98).Within(0.01));
            Assert.That(s.Rows[1].MissesHigh, Is.True);
            Assert.That(s.Rows[0].MissesHigh, Is.False);
            Assert.That(s.SeedsPerHa, Is.EqualTo((71429 + 64286) / 2.0).Within(10));
            // Trip: 120 m with 1.4 m working width = 168 m² = 0.0168 ha.
            Assert.That(s.TripHectares, Is.EqualTo(0.0168).Within(1e-6));
            Assert.That(s.WorkRateHaPerHour, Is.EqualTo(8 * 1.4 / 10).Within(1e-9));
        }

        [Test]
        public void OnlyTheLast100Metres_Count()
        {
            var st = new PlanterStats { RowSpacingMeters = 0.75 };
            st.Add(Status(0, true, (0, 0, 0, double.NaN)));
            double d = 0;
            for (int k = 0; k < 100; k++) st.Add(Status(d += 2, true, (5, 0, 0, 40)));  // 200 m sparse
            for (int k = 0; k < 50; k++) st.Add(Status(d += 2, true, (10, 0, 0, 20))); // then 100 m right
            Assert.That(st.Summary().Rows[0].SpacingCm, Is.EqualTo(20).Within(0.5));
        }

        [Test]
        public void TargetMarksRowsOff_AndStandingStillDoesNotCount()
        {
            var st = new PlanterStats { RowSpacingMeters = 0.70, TargetSeedsPerHa = 80000 };
            st.Add(Status(0, true, (0, 0, 0, double.NaN)));
            for (int k = 1; k <= 30; k++) st.Add(Status(2 * k, true, (10, 0, 0, 20)));
            st.Add(Status(60, false, (0, 0, 0, 20)));  // raised: nothing changes
            st.Add(Status(200, true, (0, 0, 0, 20)));  // a jump in distance: no stretch counted
            PlanterSummary s = st.Summary();
            Assert.That(s.Rows[0].SeedsPerHa, Is.EqualTo(71429).Within(10));
            Assert.That(s.Rows[0].PopulationOff, Is.True, "71 400 is more than 10 % under 80 000");
            Assert.That(s.TripHectares, Is.EqualTo(60 * 0.7 / 10000).Within(1e-9));
        }

        [Test]
        public void ALostMessage_DoesNotLowerTheSeedsPerHectare()
        {
            var st = new PlanterStats { RowSpacingMeters = 0.70 };
            st.Add(Status(0, true, (0, 0, 0, 20)));
            for (int k = 1; k <= 60; k++)
            {
                PlanterStatus m = Status(2 * k, true, (10, 0, 0, 20));
                if (k % 7 == 0) continue; // this one never arrived: its 10 seeds are lost
                st.Add(m);
            }
            PlanterSummary s = st.Summary();
            Assert.That(s.Rows[0].SeedsPerHa, Is.EqualTo(71429).Within(10));
            Assert.That(s.TripHectares, Is.EqualTo(120 * 0.7 / 10000).Within(1e-9), "the area still counts");
        }

        [Test]
        public void TheSequenceNumberMayWrapAround()
        {
            var st = new PlanterStats { RowSpacingMeters = 0.70 };
            int seq = 65530;
            for (int k = 0; k <= 30; k++)
            {
                PlanterStatus m = Status(2 * k, true, (10, 0, 0, 20));
                m.Sequence = (seq++) & 0xFFFF;
                st.Add(m);
            }
            Assert.That(st.Summary().Rows[0].SeedsPerHa, Is.EqualTo(71429).Within(10));
        }

        [Test]
        public void BeforeEnoughDistance_UsesThePlantersSpacing()
        {
            var st = new PlanterStats { RowSpacingMeters = 0.50 };
            st.Add(Status(0, true, (0, 0, 0, 25)));
            PlanterSummary s = st.Summary();
            Assert.That(s.Rows[0].SeedsPerHa, Is.EqualTo(10000 / (0.25 * 0.5)).Within(1));
        }

        [Test]
        public void MonitorFeedsTheStats_AndADisconnectKeepsTheTrip()
        {
            var m = new PlanterMonitor();
            m.Stats.Add(Status(0, true, (0, 0, 0, 20)));
            m.Stats.Add(Status(10, true, (50, 0, 0, 20)));
            double trip = m.Stats.TripHectares;
            Assert.That(trip, Is.GreaterThan(0));
            m.SetConnected(false);
            Assert.That(m.Stats.TripHectares, Is.EqualTo(trip));
            Assert.That(double.IsNaN(m.Stats.Summary().SpeedKmh), Is.True);
            m.Stats.ResetTrip();
            Assert.That(m.Stats.TripHectares, Is.EqualTo(0));
        }
    }
}
