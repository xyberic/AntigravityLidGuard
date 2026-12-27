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
        private readonly PowerEventWindow _eventWindow;
        private readonly System.Windows.Forms.Timer _pollTimer;
        private readonly System.Windows.Forms.Timer _unplugTickTimer;
        private readonly NotifyIcon _trayIcon;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _autostartItem;
        private readonly ToolStripMenuItem _unplugHibernateItem;
        private readonly ToolStripMenuItem _unplugSleepItem;
        private readonly ToolStripMenuItem _unplugOffItem;

        private bool? _appliedKeepAwake;
        private Guid? _appliedSchemeGuid;
        private bool _lastAc;
        private bool _lastAgy;
        private Icon _activeIcon;
        private Icon _idleIcon;

        public GuardTrayContext(GuardConfig config)
        {
            _config = config;
            _powerController = new PowerProfileController();
            _stateMachine = new GuardStateMachine(TimeSpan.FromSeconds(10));
            _lastAc = PowerProfileController.IsOnAcPower();
            _unplugPolicy = new UnplugWhileClosedPolicy(_lastAc, TimeSpan.FromSeconds(_config.UnplugDelaySeconds));

            _activeIcon = CreateCircleIcon(Color.FromArgb(34, 197, 94));
            _idleIcon = CreateCircleIcon(Color.FromArgb(148, 163, 184));

            _statusItem = new ToolStripMenuItem("初始化中...") { Enabled = false };
            _autostartItem = new ToolStripMenuItem("开机自动启动")
            {
                Checked = AutostartManager.IsEnabled(),
                CheckOnClick = false
            };
            _autostartItem.Click += OnToggleAutostart;

            ToolStripMenuItem unplugMenu = new ToolStripMenuItem("合盖拔电保护 (" + _config.UnplugDelaySeconds + "秒)");
            _unplugHibernateItem = new ToolStripMenuItem("深度休眠 (推荐，装包0发烫)");
            _unplugSleepItem = new ToolStripMenuItem("睡眠 (秒醒)");
            _unplugOffItem = new ToolStripMenuItem("关闭");
            _unplugHibernateItem.Click += (s, e) => SetUnplugAction(UnplugLidAction.Hibernate);
            _unplugSleepItem.Click += (s, e) => SetUnplugAction(UnplugLidAction.Sleep);
            _unplugOffItem.Click += (s, e) => SetUnplugAction(UnplugLidAction.Off);
            unplugMenu.DropDownItems.Add(_unplugHibernateItem);
            unplugMenu.DropDownItems.Add(_unplugSleepItem);
            unplugMenu.DropDownItems.Add(_unplugOffItem);
            SyncUnplugMenuChecks();

            ToolStripMenuItem openLogItem = new ToolStripMenuItem("查看运行日志");
            openLogItem.Click += OnOpenLog;

            ToolStripMenuItem exitItem = new ToolStripMenuItem("恢复默认电源并退出");
            exitItem.Click += OnExitClick;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(_statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(unplugMenu);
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

            _eventWindow = new PowerEventWindow();
            _eventWindow.LidClosedTransition += OnLidClosed;
            _eventWindow.LidOpenedTransition += OnLidOpened;
            _eventWindow.PowerSourceChanged += ReconcileState;
            _eventWindow.CloseRequested += OnExternalCloseRequested;

            SystemEvents.SessionEnding += OnSessionEnding;

            _pollTimer = new System.Windows.Forms.Timer { Interval = 3000 };
            _pollTimer.Tick += (s, e) => ReconcileState();
            _pollTimer.Start();

            // 1-second timer runs only while unplug-while-lid-closed countdown is armed.
            _unplugTickTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _unplugTickTimer.Tick += (s, e) => EvaluateUnplugProtection();

            Logger.Info(string.Format("AntigravityLidGuard started. Baseline AC: {0} | UnplugLidAction={1} ({2}s)",
                _config.BaselineAc, _config.UnplugAction, _config.UnplugDelaySeconds));
            ReconcileState();
        }

        private void OnLidClosed()
        {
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
            EvaluateUnplugProtection();
            UpdateTrayStatusOnly();
        }

        private void ReconcileState()
        {
            bool isAc = PowerProfileController.IsOnAcPower();
            bool isAgy = PowerProfileController.IsAntigravityRunning();
            bool shouldKeepAwake = _stateMachine.Evaluate(isAc, isAgy, DateTime.UtcNow);

            _lastAc = isAc;
            _lastAgy = isAgy;

            Guid activeScheme;
            string schemeErr;
            bool hasScheme = _powerController.TryGetActiveSchemeGuid(out activeScheme, out schemeErr);
            bool schemeChanged = hasScheme && _appliedSchemeGuid.HasValue && _appliedSchemeGuid.Value != activeScheme;

            if (!_appliedKeepAwake.HasValue || _appliedKeepAwake.Value != shouldKeepAwake || (shouldKeepAwake && schemeChanged))
            {
                AcPowerSettings target = shouldKeepAwake ? AcPowerSettings.KeepAwake : _config.BaselineAc;
                string error;
                if (_powerController.TryApplyAcSettings(target, out error))
                {
                    PowerProfileController.SetSystemKeepAwake(shouldKeepAwake);
                    _appliedKeepAwake = shouldKeepAwake;
                    if (hasScheme) _appliedSchemeGuid = activeScheme;
                    Logger.Info(string.Format("Mode switched -> {0} (AC={1}, Antigravity={2}) | Applied AC: {3}",
                        shouldKeepAwake ? "KEEP_AWAKE" : "NORMAL", isAc, isAgy, target));
                }
                else
                {
                    Logger.Error("Failed applying AC settings (" + target + "): " + error);
                }
            }

            EvaluateUnplugProtection();
            UpdateTrayStatusOnly();
        }

        private void EvaluateUnplugProtection()
        {
            bool isAc = PowerProfileController.IsOnAcPower();
            UnplugTriggerResult res = _unplugPolicy.Evaluate(isAc, _eventWindow.LastLidState, _config.UnplugAction, DateTime.UtcNow);

            if (res == UnplugTriggerResult.Armed)
            {
                Logger.Info(string.Format(
                    "Unplugged while lid is closed -> armed {0} in {1}s (replug AC or open lid to cancel).",
                    _config.UnplugAction, _config.UnplugDelaySeconds));
                _unplugTickTimer.Start();
            }
            else if (res == UnplugTriggerResult.Cancelled)
            {
                _unplugTickTimer.Stop();
                Logger.Info("Unplug-while-closed countdown cancelled (AC restored, lid opened, or disabled).");
            }
            else if (res == UnplugTriggerResult.FireSuspend)
            {
                _unplugTickTimer.Stop();
                Logger.Info("Unplug-while-closed grace period elapsed -> triggering " + _config.UnplugAction);
                string detail;
                bool ok = PowerProfileController.TrySuspendSystem(_config.UnplugAction, out detail);
                Logger.Info("Suspend invocation finished: ok=" + ok + ", detail=" + detail);
            }
        }

        private void SetUnplugAction(UnplugLidAction action)
        {
            _config.UnplugAction = action;
            try
            {
                _config.Save();
            }
            catch (Exception ex)
            {
                Logger.Error("Failed saving config: " + ex.Message);
            }
            SyncUnplugMenuChecks();
            if (action == UnplugLidAction.Off)
            {
                _unplugPolicy.Cancel();
                _unplugTickTimer.Stop();
            }
            Logger.Info("UnplugLidAction changed to: " + action);
        }

        private void SyncUnplugMenuChecks()
        {
            _unplugHibernateItem.Checked = (_config.UnplugAction == UnplugLidAction.Hibernate);
            _unplugSleepItem.Checked = (_config.UnplugAction == UnplugLidAction.Sleep);
            _unplugOffItem.Checked = (_config.UnplugAction == UnplugLidAction.Off);
        }

        private void UpdateTrayStatusOnly()
        {
            bool active = _appliedKeepAwake.HasValue && _appliedKeepAwake.Value;
            string powerText = _lastAc ? "插电(AC)" : "电池(DC)";
            string agyText = _lastAgy ? "运行中" : "未运行";
            string lidText = _eventWindow.LastLidState.HasValue
                ? (_eventWindow.LastLidState.Value == 1 ? "开盖" : "合盖")
                : "未知";

            _statusItem.Text = string.Format("状态: {0} | {1} | AGY:{2} | {3}",
                active ? "保活+合盖锁屏" : "正常模式", powerText, agyText, lidText);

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
                MessageBox.Show("设置开机自启失败: " + ex.Message, "AntigravityLidGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                string error;
                if (_powerController.TryApplyAcSettings(_config.BaselineAc, out error))
                {
                    Logger.Info("Restored normal AC settings on " + reason + ": " + _config.BaselineAc);
                }
                else
                {
                    Logger.Error("Restore normal AC settings failed on " + reason + ": " + error);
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
