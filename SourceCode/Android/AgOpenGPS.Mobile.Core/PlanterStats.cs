using System;
using System.Collections.Generic;
using System.Linq;

namespace AgOpenGPS.Mobile.Core
{
    /// <summary>Planting figures for one row (or seed drill section), over the last stretch driven.</summary>
    public sealed class RowStats
    {
        /// <summary>Seeds per hectare; NaN when not known yet.</summary>
        public double SeedsPerHa = double.NaN;
        /// <summary>Average distance between seeds, cm; NaN when not known yet.</summary>
        public double SpacingCm = double.NaN;
        public double MissesPercent = double.NaN;
        public double DoublesPercent = double.NaN;
        /// <summary>100 % minus misses and doubles; NaN when not known yet.</summary>
        public double SingulationPercent => double.IsNaN(MissesPercent) ? double.NaN : Math.Max(0, 100 - MissesPercent - DoublesPercent);
        /// <summary>Seeds per hectare more than <see cref="PlanterStats.PopulationTolerance"/> off the target (or the rows' average).</summary>
        public bool PopulationOff;
        /// <summary>Misses above <see cref="PlanterStats.MissesLimitPercent"/>.</summary>
        public bool MissesHigh;
        /// <summary>Doubles above <see cref="PlanterStats.DoublesLimitPercent"/>.</summary>
        public bool DoublesHigh;
        public bool AnyOff => PopulationOff || MissesHigh || DoublesHigh;
    }

    /// <summary>The planter's figures: per row and for the whole planter.</summary>
    public sealed class PlanterSummary
    {
        public List<RowStats> Rows = new List<RowStats>();
        /// <summary>Average of the rows' seeds per hectare; NaN when not known yet.</summary>
        public double SeedsPerHa = double.NaN;
        public double SingulationPercent = double.NaN;
        public double SpeedKmh = double.NaN;
        /// <summary>Hectares per hour at the current speed while working; 0 when not working.</summary>
        public double WorkRateHaPerHour;
        /// <summary>Area sown since the trip was reset in the app, hectares.</summary>
        public double TripHectares;
        /// <summary>The planter's own total counter, hectares; NaN without a message.</summary>
        public double PlanterTotalHectares = double.NaN;
        public double TargetSeedsPerHa;
        public double WorkingWidthMeters;
    }

    /// <summary>
    /// Planting statistics from the planter's status messages: seeds per hectare, spacing, misses and
    /// doubles per row, as averages over the last <see cref="WindowMeters"/> driven while sowing, so the
    /// figures are steady but follow changes within a few seconds. Seeds per hectare comes from the
    /// seeds counted over the distance (the planter's own distance) and the row spacing; before
    /// enough distance is driven, from the planter's average spacing. Also the area sown (trip) and
    /// the work rate. Thread safe.
    /// </summary>
    public sealed class PlanterStats
    {
        public const double WindowMeters = 100;
        /// <summary>Below this much distance in the window the planter's spacing is used instead of the count.</summary>
        public const double MinCountMeters = 10;
        /// <summary>A row is off when its seeds per hectare differ from the target by more than this share.</summary>
        public const double PopulationTolerance = 0.10;
        public const double MissesLimitPercent = 5;
        public const double DoublesLimitPercent = 5;
        /// <summary>A jump in the planter's distance larger than this is a reset or a lost stretch, not driving.</summary>
        private const double MaxStepMeters = 30;

        private sealed class Sample
        {
            public double Meters;
            public int[] Seeds;
            public double[] Misses, Doubles;
        }

        private readonly object _lock = new object();
        private readonly LinkedList<Sample> _window = new LinkedList<Sample>();
        private double _windowMeters;
        private double _lastDistance = double.NaN;
        private int _lastSequence = -1;
        private PlanterStatus _last;
        private double _tripHectares;

        /// <summary>Distance between rows (seed drill: section width), metres.</summary>
        public double RowSpacingMeters { get; set; } = 0.70;
        /// <summary>Wanted seeds per hectare; 0 = none (rows are then compared with their average).</summary>
        public double TargetSeedsPerHa { get; set; }

        /// <summary>Area sown since the last reset, hectares (kept across reconnects).</summary>
        public double TripHectares
        {
            get { lock (_lock) return _tripHectares; }
            set { lock (_lock) _tripHectares = Math.Max(0, value); }
        }

        public void ResetTrip() { lock (_lock) _tripHectares = 0; }

        /// <summary>The link dropped: forget the window (the trip stays).</summary>
        public void Clear()
        {
            lock (_lock)
            {
                _window.Clear();
                _windowMeters = 0;
                _lastDistance = double.NaN;
                _lastSequence = -1;
                _last = null;
            }
        }

        public void Add(PlanterStatus s)
        {
            if (s == null) return;
            lock (_lock)
            {
                // A different number of rows: a different planter or a new set-up, start again.
                if (_last != null && _last.Rows.Count != s.Rows.Count)
                {
                    _window.Clear();
                    _windowMeters = 0;
                }
                _last = s;
                double step = double.IsNaN(_lastDistance) ? double.NaN : s.DistanceMeters - _lastDistance;
                _lastDistance = s.DistanceMeters;
                // A lost message (Bluetooth LE notifications are not repeated) took its seeds with it:
                // the sequence number jumps. Count that stretch for the area, not for the seeds.
                bool gap = _lastSequence >= 0 && s.Sequence != ((_lastSequence + 1) & 0xFFFF);
                _lastSequence = s.Sequence;
                if (!s.Working || double.IsNaN(step) || step <= 0 || step > MaxStepMeters) return;
                if (gap)
                {
                    _tripHectares += step * WorkingWidth(s.Rows.Count) / 10000.0;
                    return;
                }

                int n = s.Rows.Count;
                var sample = new Sample { Meters = step, Seeds = new int[n], Misses = new double[n], Doubles = new double[n] };
                for (int i = 0; i < n; i++)
                {
                    sample.Seeds[i] = s.Rows[i].Seeds;
                    sample.Misses[i] = s.Rows[i].MissesPercent;
                    sample.Doubles[i] = s.Rows[i].DoublesPercent;
                }
                _window.AddLast(sample);
                _windowMeters += step;
                while (_window.Count > 1 && _windowMeters - _window.First.Value.Meters >= WindowMeters)
                {
                    _windowMeters -= _window.First.Value.Meters;
                    _window.RemoveFirst();
                }
                _tripHectares += step * WorkingWidth(n) / 10000.0;
            }
        }

        private double WorkingWidth(int rows) => rows * RowSpacingMeters;

        public PlanterSummary Summary()
        {
            lock (_lock)
            {
                var sum = new PlanterSummary { TripHectares = _tripHectares, TargetSeedsPerHa = TargetSeedsPerHa };
                if (_last == null) return sum;
                int n = _last.Rows.Count;
                sum.WorkingWidthMeters = WorkingWidth(n);
                sum.SpeedKmh = _last.SpeedKmh;
                sum.PlanterTotalHectares = _last.TotalHectares;
                sum.WorkRateHaPerHour = _last.Working ? _last.SpeedKmh * sum.WorkingWidthMeters / 10.0 : 0;

                for (int i = 0; i < n; i++)
                {
                    var r = new RowStats();
                    double meters = 0, seeds = 0, misses = 0, doubles = 0;
                    foreach (Sample smp in _window)
                    {
                        if (i >= smp.Seeds.Length) continue;
                        meters += smp.Meters;
                        seeds += smp.Seeds[i];
                        misses += smp.Misses[i] * smp.Meters;
                        doubles += smp.Doubles[i] * smp.Meters;
                    }
                    double reported = _last.Rows[i].SpacingCm;
                    if (meters >= MinCountMeters && RowSpacingMeters > 0)
                    {
                        r.SeedsPerHa = seeds / (meters * RowSpacingMeters) * 10000.0;
                        r.SpacingCm = seeds > 0 ? meters * 100.0 / seeds : double.NaN;
                    }
                    else if (!double.IsNaN(reported) && reported > 0 && RowSpacingMeters > 0)
                    {
                        r.SpacingCm = reported;
                        r.SeedsPerHa = 10000.0 / (reported / 100.0 * RowSpacingMeters);
                    }
                    if (meters > 0)
                    {
                        r.MissesPercent = misses / meters;
                        r.DoublesPercent = doubles / meters;
                    }
                    else if (_last.Working)
                    {
                        r.MissesPercent = _last.Rows[i].MissesPercent;
                        r.DoublesPercent = _last.Rows[i].DoublesPercent;
                    }
                    sum.Rows.Add(r);
                }

                var pops = sum.Rows.Where(r => !double.IsNaN(r.SeedsPerHa)).Select(r => r.SeedsPerHa).ToList();
                if (pops.Count > 0) sum.SeedsPerHa = pops.Average();
                var sing = sum.Rows.Where(r => !double.IsNaN(r.SingulationPercent)).Select(r => r.SingulationPercent).ToList();
                if (sing.Count > 0) sum.SingulationPercent = sing.Average();

                double reference = TargetSeedsPerHa > 0 ? TargetSeedsPerHa : sum.SeedsPerHa;
                foreach (RowStats r in sum.Rows)
                {
                    r.PopulationOff = !double.IsNaN(r.SeedsPerHa) && !double.IsNaN(reference) && reference > 0
                        && Math.Abs(r.SeedsPerHa - reference) > PopulationTolerance * reference;
                    r.MissesHigh = !double.IsNaN(r.MissesPercent) && r.MissesPercent > MissesLimitPercent;
                    r.DoublesHigh = !double.IsNaN(r.DoublesPercent) && r.DoublesPercent > DoublesLimitPercent;
                }
                return sum;
            }
        }
    }
}
