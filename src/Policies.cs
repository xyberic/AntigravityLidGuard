using System;

namespace AntigravityLidGuard
{
    /// <summary>
    /// Decides whether keep-awake mode should be active based on power source, battery mode,
    /// Antigravity running status, and configurable exit debounce.
    /// </summary>
    internal sealed class GuardStateMachine
    {
        private DateTime? _antigravityMissingSinceUtc;

        public bool IsKeepAwakeActive { get; private set; }

        public bool Evaluate(
            bool isAcPower,
            bool isAntigravityRunning,
            BatteryKeepAwakeMode batteryMode,
            bool exitDelayEnabled,
            TimeSpan exitDelay,
            DateTime utcNow)
        {
            bool powerEligible = isAcPower || (batteryMode != BatteryKeepAwakeMode.Off);
            if (!powerEligible)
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

            if (!exitDelayEnabled || exitDelay <= TimeSpan.Zero)
            {
                _antigravityMissingSinceUtc = null;
                IsKeepAwakeActive = false;
                return false;
            }

            if (!_antigravityMissingSinceUtc.HasValue)
            {
                _antigravityMissingSinceUtc = utcNow;
                return true;
            }

            if ((utcNow - _antigravityMissingSinceUtc.Value) >= exitDelay)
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
    /// Tracks AC -> DC unplug transitions while the laptop lid is closed.
    /// Supports both delayed grace mode and immediate (0s) mode, and yields cleanly when
    /// battery keep-awake mode is enabled.
    /// </summary>
    internal sealed class UnplugWhileClosedPolicy
    {
        private bool _wasOnAc;
        private DateTime? _armedSinceUtc;

        public bool IsArmed { get { return _armedSinceUtc.HasValue; } }

        public UnplugWhileClosedPolicy(bool initialAcPower)
        {
            _wasOnAc = initialAcPower;
        }

        public UnplugTriggerResult Evaluate(
            bool isAcPower,
            int? lidState,
            UnplugLidAction action,
            BatteryKeepAwakeMode batteryMode,
            bool delayEnabled,
            TimeSpan graceDelay,
            DateTime utcNow)
        {
            bool previousAc = _wasOnAc;
            _wasOnAc = isAcPower;

            bool lidClosed = lidState.HasValue && lidState.Value == 0;
            bool batteryAllowed = (batteryMode != BatteryKeepAwakeMode.Off);

            if (action == UnplugLidAction.Off || batteryAllowed || isAcPower || !lidClosed)
            {
                if (_armedSinceUtc.HasValue)
                {
                    _armedSinceUtc = null;
                    return UnplugTriggerResult.Cancelled;
                }
                return UnplugTriggerResult.None;
            }

            // Action enabled, battery keep-awake disabled, currently on battery, and lid is closed.
            if (!_armedSinceUtc.HasValue)
            {
                if (previousAc)
                {
                    if (!delayEnabled || graceDelay <= TimeSpan.Zero)
                    {
                        return UnplugTriggerResult.FireSuspend;
                    }
                    _armedSinceUtc = utcNow;
                    return UnplugTriggerResult.Armed;
                }
                return UnplugTriggerResult.None;
            }

            if (!delayEnabled || graceDelay <= TimeSpan.Zero || (utcNow - _armedSinceUtc.Value) >= graceDelay)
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

    /// <summary>
    /// Tracks the "once until next screen-on" battery keep-awake lifecycle.
    /// Waits for a screen-off or lid-close event first (unless already dark/closed when armed),
    /// then consumes and requests auto-disable on the next screen-on or lid-open event.
    /// </summary>
    internal sealed class OnceBatteryTracker
    {
        private bool _armed;
        private bool _sawDarkOrClosed;

        public bool IsArmed { get { return _armed; } }
        public bool HasSeenDarkOrClosed { get { return _sawDarkOrClosed; } }

        public void SyncMode(BatteryKeepAwakeMode mode, int? currentLidState, int? currentDisplayState)
        {
            if (mode != BatteryKeepAwakeMode.OnceUntilScreenOn)
            {
                _armed = false;
                _sawDarkOrClosed = false;
                return;
            }

            if (!_armed)
            {
                _armed = true;
                bool alreadyClosed = currentLidState.HasValue && currentLidState.Value == 0;
                bool alreadyOff = currentDisplayState.HasValue && currentDisplayState.Value == 0;
                _sawDarkOrClosed = alreadyClosed || alreadyOff;
            }
        }

        public bool OnLidTransition(int newLidState)
        {
            if (!_armed) return false;

            if (newLidState == 0)
            {
                _sawDarkOrClosed = true;
                return false;
            }

            if (newLidState == 1 && _sawDarkOrClosed)
            {
                _armed = false;
                _sawDarkOrClosed = false;
                return true;
            }

            return false;
        }

        public bool OnDisplayTransition(int newDisplayState, int? currentLidState)
        {
            if (!_armed) return false;

            if (newDisplayState == 0)
            {
                _sawDarkOrClosed = true;
                return false;
            }

            // Ignore transient display-on notifications while the physical lid is still closed.
            bool lidPhysicallyClosed = currentLidState.HasValue && currentLidState.Value == 0;
            if (newDisplayState == 1 && _sawDarkOrClosed && !lidPhysicallyClosed)
            {
                _armed = false;
                _sawDarkOrClosed = false;
                return true;
            }

            return false;
        }
    }
}
