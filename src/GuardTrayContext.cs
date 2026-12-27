using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AntigravityLidGuard
{
    internal sealed class GuardTrayContext : ApplicationContext
    {
        private readonly PowerProfileController _powerController;
        private readonly GuardConfig _config;
        private readonly GuardStateMachine _stateMachine;
        private readonly UnplugWhileClosedPolicy _unplugPolicy;
        private readonly OnceBatteryTracker _onceBatteryTracker;
        private readonly PowerEventWindow _eventWindow;
        private readonly System.Windows.Forms.Timer _pollTimer;
        private readonly System.Windows.Forms.Timer _unplugTickTimer;
        private readonly NotifyIcon _trayIcon;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _autostartItem;

        private SettingsForm _openSettingsForm;
        private bool? _acKeepAwakeApplied;
        private bool _dcKeepAwakeApplied;
        private Guid? _appliedSchemeGuid;
        private bool _lastAc;
        private bool _lastAgy;
        private Icon _activeIcon;
        private Icon _idleIcon;

        public GuardTrayContext(GuardConfig config)
        {
            _config = config;
            _powerController = new PowerProfileController();
            _stateMachine = new GuardStateMachine();
            _lastAc = PowerProfileController.IsOnAcPower();
            _unplugPolicy = new UnplugWhileClosedPolicy(_lastAc);
            _onceBatteryTracker = new OnceBatteryTracker();

            _activeIcon = CreateCircleIcon(Color.FromArgb(34, 197, 94));
            _idleIcon = CreateCircleIcon(Color.FromArgb(148, 163, 184));

            _statusItem = new ToolStripMenuItem("初始化中...") { Enabled = false };

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("设置...");
            settingsItem.Click += OnOpenSettings;

            _autostartItem = new ToolStripMenuItem("开机自动启动")
            {
                Checked = AutostartManager.IsEnabled(),
                CheckOnClick = false
            };
            _autostartItem.Click += OnToggleAutostart;

            ToolStripMenuItem openLogItem = new ToolStripMenuItem("查看运行日志");
            openLogItem.Click += OnOpenLog;

            ToolStripMenuItem exitItem = new ToolStripMenuItem("恢复默认电源并退出");
            exitItem.Click += OnExitClick;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(_statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(settingsItem);
            menu.Items.Add(_autostartItem);
            menu.Items.Add(openLogItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon
            {
                Icon = _idleIcon,
                Text = "agy守护",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += OnOpenSettings;

            _eventWindow = new PowerEventWindow();
            _eventWindow.LidClosedTransition += OnLidClosed;
            _eventWindow.LidOpenedTransition += OnLidOpened;
            _eventWindow.DisplayStateTransition += OnDisplayStateChanged;
            _eventWindow.PowerSourceChanged += ReconcileState;
            _eventWindow.CloseRequested += OnExternalCloseRequested;

            _onceBatteryTracker.SyncMode(_config.BatteryMode, _eventWindow.LastLidState, _eventWindow.LastDisplayState);

            SystemEvents.SessionEnding += OnSessionEnding;

            _pollTimer = new System.Windows.Forms.Timer { Interval = 3000 };
            _pollTimer.Tick += (s, e) => ReconcileState();
            _pollTimer.Start();

            _unplugTickTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _unplugTickTimer.Tick += (s, e) => EvaluateUnplugProtection();

            Logger.Info(string.Format(
                "AntigravityLidGuard started. BatteryMode={0}, AgyExitDelay={1}({2}s), Unplug={3}, UnplugDelay={4}({5}s)",
                _config.BatteryMode,
                _config.AgyExitDelayEnabled, _config.AgyExitDelaySeconds,
                _config.UnplugAction,
                _config.UnplugDelayEnabled, _config.UnplugDelaySeconds));

            ReconcileState();
        }

        private void OnOpenSettings(object sender, EventArgs e)
        {
            if (_openSettingsForm != null && !_openSettingsForm.IsDisposed)
            {
                _openSettingsForm.Activate();
                return;
            }

            using (SettingsForm dlg = new SettingsForm(_config, _activeIcon))
            {
                _openSettingsForm = dlg;
                DialogResult result = dlg.ShowDialog();
                _openSettingsForm = null;

                if (result != DialogResult.OK) return;

                _config.BatteryMode = dlg.SelectedBatteryMode;
                _config.AgyExitDelayEnabled = dlg.AgyExitDelayEnabled;
                _config.UnplugDelayEnabled = dlg.UnplugDelayEnabled;
                _config.UnplugAction = dlg.SelectedUnplugAction;

                try
                {
                    _config.Save();
                }
                catch (Exception ex)
                {
                    Logger.Error("Failed saving config: " + ex.Message);
                }

                _onceBatteryTracker.SyncMode(_config.BatteryMode, _eventWindow.LastLidState, _eventWindow.LastDisplayState);
                if (_config.UnplugAction == UnplugLidAction.Off || _config.BatteryMode != BatteryKeepAwakeMode.Off)
                {
                    _unplugPolicy.Cancel();
                    _unplugTickTimer.Stop();
                }

                Logger.Info(string.Format(
                    "Settings updated: BatteryMode={0}, AgyExitDelay={1}, Unplug={2}, UnplugDelay={3}",
                    _config.BatteryMode, _config.AgyExitDelayEnabled, _config.UnplugAction, _config.UnplugDelayEnabled));

                ReconcileState();
            }
        }

        private void OnLidClosed()
        {
            _onceBatteryTracker.OnLidTransition(0);
            ReconcileState();

            if (_stateMachine.IsKeepAwakeActive)
            {
                bool locked = NativeMethods.LockWorkStation();
                Logger.Info("Lid closed while KeepAwake active -> LockWorkStation() called (ok=" + locked + ")");
            }
            else
            {
                Logger.Info("Lid closed while Normal mode active -> letting Windows handle normal sleep.");
            }
            UpdateTrayStatusOnly();
        }

        private void OnLidOpened()
        {
            if (_onceBatteryTracker.OnLidTransition(1))
            {
                DisableOnceBatteryMode("lid-open");
            }
            EvaluateUnplugProtection();
            ReconcileState();
        }

        private void OnDisplayStateChanged(int displayState)
        {
            if (_onceBatteryTracker.OnDisplayTransition(displayState, _eventWindow.LastLidState))
            {
                DisableOnceBatteryMode("display-on");
                ReconcileState();
            }
        }

        private void DisableOnceBatteryMode(string trigger)
        {
            if (_config.BatteryMode != BatteryKeepAwakeMode.OnceUntilScreenOn) return;

            _config.BatteryMode = BatteryKeepAwakeMode.Off;
            try
            {
                _config.Save();
            }
            catch (Exception ex)
            {
                Logger.Error("Failed saving config after once-battery auto-disable: " + ex.Message);
            }
            Logger.Info("Once-until-screen-on battery mode auto-disabled on " + trigger + ".");
        }

        private void ReconcileState()
        {
            bool isAc = PowerProfileController.IsOnAcPower();
            bool isAgy = PowerProfileController.IsAntigravityRunning();
            bool shouldKeepAwake = _stateMachine.Evaluate(
                isAc,
                isAgy,
                _config.BatteryMode,
                _config.AgyExitDelayEnabled,
                TimeSpan.FromSeconds(_config.AgyExitDelaySeconds),
                DateTime.UtcNow);

            _lastAc = isAc;
            _lastAgy = isAgy;

            Guid activeScheme;
            string schemeErr;
            bool hasScheme = _powerController.TryGetActiveSchemeGuid(out activeScheme, out schemeErr);
            bool schemeChanged = hasScheme && _appliedSchemeGuid.HasValue && _appliedSchemeGuid.Value != activeScheme;

            // AC power settings: applied when keep-awake is active on AC, restored otherwise.
            bool needAcKeepAwake = shouldKeepAwake && isAc;
            if (!_acKeepAwakeApplied.HasValue || _acKeepAwakeApplied.Value != needAcKeepAwake || (needAcKeepAwake && schemeChanged))
            {
                AcPowerSettings targetAc = needAcKeepAwake ? AcPowerSettings.KeepAwake : _config.BaselineAc;
                string err;
                if (_powerController.TryApplyAcSettings(targetAc, out err))
                {
                    _acKeepAwakeApplied = needAcKeepAwake;
                    if (hasScheme) _appliedSchemeGuid = activeScheme;
                    Logger.Info(string.Format("AC mode -> {0} (AC={1}, Antigravity={2}) | {3}",
                        needAcKeepAwake ? "KEEP_AWAKE" : "NORMAL", isAc, isAgy, targetAc));
                }
                else
                {
                    Logger.Error("Failed applying AC settings (" + targetAc + "): " + err);
                }
            }

            // DC (battery) settings: modified ONLY when battery keep-awake mode is enabled, and restored immediately when disabled.
            bool needDcKeepAwake = shouldKeepAwake && (_config.BatteryMode != BatteryKeepAwakeMode.Off);
            if (_dcKeepAwakeApplied != needDcKeepAwake || (needDcKeepAwake && schemeChanged))
            {
                DcPowerSettings targetDc = needDcKeepAwake ? DcPowerSettings.KeepAwake : _config.BaselineDc;
                string err;
                if (_powerController.TryApplyDcSettings(targetDc, out err))
                {
                    _dcKeepAwakeApplied = needDcKeepAwake;
                    if (hasScheme) _appliedSchemeGuid = activeScheme;
                    Logger.Info(string.Format("DC mode -> {0} (BatteryMode={1}, Antigravity={2}) | {3}",
                        needDcKeepAwake ? "KEEP_AWAKE" : "NORMAL", _config.BatteryMode, isAgy, targetDc));
                }
                else
                {
                    Logger.Error("Failed applying DC settings (" + targetDc + "): " + err);
                }
            }

            EvaluateUnplugProtection();

            // Hold wake lock while KeepAwake is active OR while unplug-while-closed countdown is running
            // so Windows Modern Standby does not freeze the countdown timer before Hibernate fires.
            bool holdWakeLock = shouldKeepAwake || _unplugPolicy.IsArmed;
            PowerProfileController.SetSystemKeepAwake(holdWakeLock);

            UpdateTrayStatusOnly();
        }

        private void EvaluateUnplugProtection()
        {
            bool isAc = PowerProfileController.IsOnAcPower();
            UnplugTriggerResult res = _unplugPolicy.Evaluate(
                isAc,
                _eventWindow.LastLidState,
                _config.UnplugAction,
                _config.BatteryMode,
                _config.UnplugDelayEnabled,
                TimeSpan.FromSeconds(_config.UnplugDelaySeconds),
                DateTime.UtcNow);

            if (res == UnplugTriggerResult.Armed)
            {
                PowerProfileController.SetSystemKeepAwake(true);
                Logger.Info(string.Format(
                    "Unplugged while lid is closed -> armed {0} in {1}s (replug AC or open lid to cancel).",
                    _config.UnplugAction, _config.UnplugDelaySeconds));
                _unplugTickTimer.Start();
            }
            else if (res == UnplugTriggerResult.Cancelled)
            {
                _unplugTickTimer.Stop();
                if (!_stateMachine.IsKeepAwakeActive)
                {
                    PowerProfileController.SetSystemKeepAwake(false);
                }
                Logger.Info("Unplug-while-closed countdown cancelled.");
            }
            else if (res == UnplugTriggerResult.FireSuspend)
            {
                _unplugTickTimer.Stop();
                Logger.Info("Unplug-while-closed triggered -> invoking " + _config.UnplugAction);
                string detail;
                bool ok = PowerProfileController.TrySuspendSystem(_config.UnplugAction, out detail);
                Logger.Info("Suspend invocation finished: ok=" + ok + ", detail=" + detail);
            }
        }

        private void UpdateTrayStatusOnly()
        {
            bool active = _stateMachine.IsKeepAwakeActive;
            string powerText = _lastAc ? "插电" : "电池";
            string agyText = _lastAgy ? "运行中" : "未运行";
            string lidText = _eventWindow.LastLidState.HasValue
                ? (_eventWindow.LastLidState.Value == 1 ? "开盖" : "合盖")
                : "未知";

            string modeText = active ? "守护中" : "正常模式";
            if (_config.BatteryMode == BatteryKeepAwakeMode.OnceUntilScreenOn)
            {
                modeText = active ? "守护中(仅本次)" : "待命(仅本次)";
            }
            else if (_config.BatteryMode == BatteryKeepAwakeMode.Always && !_lastAc && active)
            {
                modeText = "电池守护中";
            }

            _statusItem.Text = string.Format("状态: {0} | {1} | AGY:{2} | {3}",
                modeText, powerText, agyText, lidText);

            _trayIcon.Icon = active ? _activeIcon : _idleIcon;
            _trayIcon.Text = "agy守护";
        }

        private void OnToggleAutostart(object sender, EventArgs e)
        {
            try
            {
                bool next = !_autostartItem.Checked;
                AutostartManager.SetEnabled(next, Application.ExecutablePath);
                _autostartItem.Checked = next;
                Logger.Info("Autostart set to: " + next);
            }
            catch (Exception ex)
            {
                Logger.Error("Toggle autostart failed: " + ex.Message);
                MessageBox.Show("设置开机自启失败: " + ex.Message, "agy守护", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnOpenLog(object sender, EventArgs e)
        {
            try
            {
                if (!File.Exists(Logger.LogPath)) File.WriteAllText(Logger.LogPath, "", Encoding.UTF8);
                Process.Start("notepad.exe", Logger.LogPath);
            }
            catch (Exception ex)
            {
                Logger.Error("Open log failed: " + ex.Message);
            }
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            RestoreNormalOnShutdown("SessionEnding");
        }

        private void OnExternalCloseRequested()
        {
            RestoreNormalOnShutdown("ExternalStop");
            ExitThread();
        }

        private void OnExitClick(object sender, EventArgs e)
        {
            RestoreNormalOnShutdown("UserExit");
            ExitThread();
        }

        private void RestoreNormalOnShutdown(string reason)
        {
            try
            {
                _unplugPolicy.Cancel();
                _unplugTickTimer.Stop();
                PowerProfileController.SetSystemKeepAwake(false);

                string errAc;
                if (_powerController.TryApplyAcSettings(_config.BaselineAc, out errAc))
                {
                    Logger.Info("Restored normal AC settings on " + reason + ": " + _config.BaselineAc);
                }
                else
                {
                    Logger.Error("Restore normal AC settings failed on " + reason + ": " + errAc);
                }

                if (_dcKeepAwakeApplied)
                {
                    string errDc;
                    if (_powerController.TryApplyDcSettings(_config.BaselineDc, out errDc))
                    {
                        _dcKeepAwakeApplied = false;
                        Logger.Info("Restored normal DC settings on " + reason + ": " + _config.BaselineDc);
                    }
                    else
                    {
                        Logger.Error("Restore normal DC settings failed on " + reason + ": " + errDc);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("RestoreNormalOnShutdown exception: " + ex.Message);
            }
        }

        private static Icon CreateCircleIcon(Color fill)
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush outer = new SolidBrush(Color.FromArgb(30, 41, 59)))
                using (SolidBrush inner = new SolidBrush(fill))
                {
                    g.FillEllipse(outer, 1, 1, 14, 14);
                    g.FillEllipse(inner, 3, 3, 10, 10);
                }
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    return (Icon)Icon.FromHandle(hIcon).Clone();
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.SessionEnding -= OnSessionEnding;
                if (_openSettingsForm != null && !_openSettingsForm.IsDisposed)
                {
                    _openSettingsForm.Close();
                    _openSettingsForm.Dispose();
                }
                _pollTimer.Stop();
                _pollTimer.Dispose();
                _unplugTickTimer.Stop();
                _unplugTickTimer.Dispose();
                _eventWindow.Dispose();
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                if (_activeIcon != null) _activeIcon.Dispose();
                if (_idleIcon != null) _idleIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
