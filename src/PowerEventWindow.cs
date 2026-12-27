using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AntigravityLidGuard
{
    internal sealed class PowerEventWindow : NativeWindow, IDisposable
    {
        private IntPtr _lidNotifyHandle = IntPtr.Zero;
        private IntPtr _powerNotifyHandle = IntPtr.Zero;
        private IntPtr _displayNotifyHandle = IntPtr.Zero;
        private int? _lastLidState;
        private int? _lastDisplayState;
        private bool _disposed;

        public event Action LidClosedTransition;
        public event Action LidOpenedTransition;
        public event Action<int> DisplayStateTransition;
        public event Action PowerSourceChanged;
        public event Action CloseRequested;

        public int? LastLidState { get { return _lastLidState; } }
        public int? LastDisplayState { get { return _lastDisplayState; } }

        public PowerEventWindow()
        {
            CreateParams cp = new CreateParams();
            cp.Caption = "AntigravityLidGuardEventWindow";
            CreateHandle(cp);

            Guid lidGuid = PowerGuids.LidSwitchStateChange;
            _lidNotifyHandle = NativeMethods.RegisterPowerSettingNotification(Handle, ref lidGuid, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);

            Guid acdcGuid = PowerGuids.AcDcPowerSource;
            _powerNotifyHandle = NativeMethods.RegisterPowerSettingNotification(Handle, ref acdcGuid, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);

            Guid displayGuid = PowerGuids.ConsoleDisplayState;
            _displayNotifyHandle = NativeMethods.RegisterPowerSettingNotification(Handle, ref displayGuid, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);

            Logger.Info(string.Format("Registered power notifications (lid={0}, acdc={1}, display={2})",
                _lidNotifyHandle != IntPtr.Zero, _powerNotifyHandle != IntPtr.Zero, _displayNotifyHandle != IntPtr.Zero));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_CLOSE)
            {
                Logger.Info("Received WM_CLOSE -> initiating graceful shutdown.");
                Action closeHandler = CloseRequested;
                if (closeHandler != null) closeHandler();
                return;
            }

            if (m.Msg == NativeMethods.WM_POWERBROADCAST
                && m.WParam.ToInt32() == NativeMethods.PBT_POWERSETTINGCHANGE
                && m.LParam != IntPtr.Zero)
            {
                HandlePowerSettingChange(m.LParam);
            }

            base.WndProc(ref m);
        }

        private void HandlePowerSettingChange(IntPtr lParam)
        {
            try
            {
                Guid settingGuid = (Guid)Marshal.PtrToStructure(lParam, typeof(Guid));
                int dataLen = Marshal.ReadInt32(lParam, 16);
                int dataValue = dataLen >= 4 ? Marshal.ReadInt32(lParam, 20) : Marshal.ReadByte(lParam, 20);

                if (settingGuid == PowerGuids.LidSwitchStateChange)
                {
                    int? previous = _lastLidState;
                    _lastLidState = dataValue;

                    if (previous.HasValue && previous.Value == 1 && dataValue == 0)
                    {
                        Logger.Info("Hardware lid transition detected: Open -> Closed");
                        Action handler = LidClosedTransition;
                        if (handler != null) handler();
                    }
                    else if (previous.HasValue && previous.Value == 0 && dataValue == 1)
                    {
                        Logger.Info("Hardware lid transition detected: Closed -> Open");
                        Action handler = LidOpenedTransition;
                        if (handler != null) handler();
                    }
                    else if (!previous.HasValue)
                    {
                        Logger.Info("Initial hardware lid state: " + (dataValue == 1 ? "Open" : "Closed"));
                    }
                }
                else if (settingGuid == PowerGuids.ConsoleDisplayState)
                {
                    int? previous = _lastDisplayState;
                    _lastDisplayState = dataValue;

                    if (previous.HasValue && previous.Value != dataValue)
                    {
                        Logger.Info(string.Format("Display state transition detected: {0} -> {1}", previous.Value, dataValue));
                        Action<int> handler = DisplayStateTransition;
                        if (handler != null) handler(dataValue);
                    }
                    else if (!previous.HasValue)
                    {
                        Logger.Info("Initial display state: " + dataValue);
                    }
                }
                else if (settingGuid == PowerGuids.AcDcPowerSource)
                {
                    Logger.Info("Power source change notification received (raw=" + dataValue + ")");
                    Action handler = PowerSourceChanged;
                    if (handler != null) handler();
                }
            }
            catch (Exception ex)
            {
                Logger.Error("HandlePowerSettingChange failed: " + ex.Message);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_lidNotifyHandle != IntPtr.Zero)
            {
                NativeMethods.UnregisterPowerSettingNotification(_lidNotifyHandle);
                _lidNotifyHandle = IntPtr.Zero;
            }
            if (_powerNotifyHandle != IntPtr.Zero)
            {
                NativeMethods.UnregisterPowerSettingNotification(_powerNotifyHandle);
                _powerNotifyHandle = IntPtr.Zero;
            }
            if (_displayNotifyHandle != IntPtr.Zero)
            {
                NativeMethods.UnregisterPowerSettingNotification(_displayNotifyHandle);
                _displayNotifyHandle = IntPtr.Zero;
            }
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }
}
