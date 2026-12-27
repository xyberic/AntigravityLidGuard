using System;

namespace AntigravityLidGuard
{
    /// <summary>
    /// Decides whether AC keep-awake settings should be active.
    /// Plugged-in + Antigravity running activates immediately; unplugging deactivates immediately;
    /// Antigravity exiting on AC waits through a debounce window to tolerate brief restarts/updates.
    /// </summary>
    internal sealed class GuardStateMachine
    {
        private readonly TimeSpan _exitDebounce;
        private DateTime? _antigravityMissingSinceUtc;

        public bool IsKeepAwakeActive { get; private set; }

        public GuardStateMachine(TimeSpan exitDebounce)
        {
            _exitDebounce = exitDebounce;
        }

        public bool Evaluate(bool isAcPower, bool isAntigravityRunning, DateTime utcNow)
        {
            if (!isAcPower)
            {
                _antigravityMissingSinceUtc = null;
                IsKeepAwakeActive = false;
                return false;
            }

            if (isAntigravityRunning)
            {
                _antigravityMissingSinceUtc = null;
                IsKeepAwakeActive = true;
                return true;
            }

            if (!IsKeepAwakeActive)
            {
                _antigravityMissingSinceUtc = null;
                return false;
            }

            if (!_antigravityMissingSinceUtc.HasValue)
            {
                _antigravityMissingSinceUtc = utcNow;
                return true;
            }

            if ((utcNow - _antigravityMissingSinceUtc.Value) >= _exitDebounce)
            {
                _antigravityMissingSinceUtc = null;
                IsKeepAwakeActive = false;
                return false;
            }

            return true;
        }
    }

    internal enum UnplugTriggerResult
    {
        None,
        Armed,
        Cancelled,
        FireSuspend
    }

    /// <summary>
    /// Tracks AC -> DC unplug transitions while the laptop lid is closed, with a grace delay
    /// so brief outlet swaps or opening the lid cancel cleanly without false suspends.
    /// </summary>
    internal sealed class UnplugWhileClosedPolicy
    {
        private readonly TimeSpan _graceDelay;
        private bool _wasOnAc;
        private DateTime? _armedSinceUtc;

        public bool IsArmed { get { return _armedSinceUtc.HasValue; } }

        public UnplugWhileClosedPolicy(bool initialAcPower, TimeSpan graceDelay)
        {
            _wasOnAc = initialAcPower;
            _graceDelay = graceDelay;
        }

        public UnplugTriggerResult Evaluate(bool isAcPower, int? lidState, UnplugLidAction action, DateTime utcNow)
        {
            bool previousAc = _wasOnAc;
            _wasOnAc = isAcPower;

            bool lidClosed = lidState.HasValue && lidState.Value == 0;

            if (action == UnplugLidAction.Off || isAcPower || !lidClosed)
            {
                if (_armedSinceUtc.HasValue)
                {
                    _armedSinceUtc = null;
                    return UnplugTriggerResult.Cancelled;
                }
                return UnplugTriggerResult.None;
            }

            // Action enabled, on battery (!isAcPower), and lid is closed.
            if (!_armedSinceUtc.HasValue)
            {
                // Arm strictly on an AC -> DC unplug transition (never on DC -> DC wake/resume).
                if (previousAc)
                {
                    _armedSinceUtc = utcNow;
                    return UnplugTriggerResult.Armed;
                }
                return UnplugTriggerResult.None;
            }

            if ((utcNow - _armedSinceUtc.Value) >= _graceDelay)
            {
                _armedSinceUtc = null;
                return UnplugTriggerResult.FireSuspend;
            }

            return UnplugTriggerResult.None;
        }

        public void Cancel()
        {
            _armedSinceUtc = null;
        }
    }
}
