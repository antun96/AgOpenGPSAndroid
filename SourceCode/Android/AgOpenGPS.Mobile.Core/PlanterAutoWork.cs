namespace AgOpenGPS.Mobile.Core
{
    /// <summary>
    /// "Work follows the planter": Work on while the planter reports working (lowered and moving),
    /// off when it does not. Switching Work by hand pauses this until the planter has been raised
    /// and lowered again, so the driver is never fought. Without a recent planter message nothing
    /// changes (a lost link never switches Work on or off).
    /// </summary>
    public sealed class PlanterAutoWork
    {
        private bool _overridden, _sawRaised;
        private bool? _lastPlanter;

        /// <summary>The driver switched Work by hand.</summary>
        public void ManualSwitch()
        {
            _overridden = true;
            _sawRaised = false;
        }

        /// <summary>True while a switch by hand pauses the automatic switching.</summary>
        public bool Paused => _overridden;

        /// <summary>
        /// A planter message. Returns the Work state to set, or null to leave it as it is.
        /// </summary>
        /// <param name="enabled">The setting is on.</param>
        /// <param name="fresh">A recent message from the planter.</param>
        /// <param name="planterWorking">The planter's working bit.</param>
        /// <param name="work">Work as it is now.</param>
        public bool? Update(bool enabled, bool fresh, bool planterWorking, bool work)
        {
            if (!enabled || !fresh)
            {
                _lastPlanter = null;
                return null;
            }
            if (_overridden)
            {
                if (!planterWorking) _sawRaised = true;
                else if (_sawRaised) _overridden = false; // raised and lowered again: automatic again
                if (_overridden)
                {
                    _lastPlanter = planterWorking;
                    return null;
                }
            }
            _lastPlanter = planterWorking;
            return planterWorking != work ? planterWorking : (bool?)null;
        }
    }
}
