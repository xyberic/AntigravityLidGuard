using System;
using System.Drawing;
using System.Windows.Forms;

namespace AntigravityLidGuard
{
    internal sealed class SettingsForm : Form
    {
        private readonly RadioButton _rdoBatteryOff;
        private readonly RadioButton _rdoBatteryOnce;
        private readonly RadioButton _rdoBatteryAlways;

        private readonly CheckBox _chkAgyExitDelay;
        private readonly CheckBox _chkUnplugDelay;

        private readonly RadioButton _rdoUnplugHibernate;
        private readonly RadioButton _rdoUnplugSleep;
        private readonly RadioButton _rdoUnplugOff;

        public BatteryKeepAwakeMode SelectedBatteryMode
        {
            get
            {
                if (_rdoBatteryOnce.Checked) return BatteryKeepAwakeMode.OnceUntilScreenOn;
                if (_rdoBatteryAlways.Checked) return BatteryKeepAwakeMode.Always;
                return BatteryKeepAwakeMode.Off;
            }
        }

        public bool AgyExitDelayEnabled { get { return _chkAgyExitDelay.Checked; } }
        public bool UnplugDelayEnabled { get { return _chkUnplugDelay.Checked; } }

        public UnplugLidAction SelectedUnplugAction
        {
            get
            {
                if (_rdoUnplugSleep.Checked) return UnplugLidAction.Sleep;
                if (_rdoUnplugOff.Checked) return UnplugLidAction.Off;
                return UnplugLidAction.Hibernate;
            }
        }

        public SettingsForm(GuardConfig config, Icon windowIcon)
        {
            Text = "agy守护 - 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
            ClientSize = new Size(376, 354);
            if (windowIcon != null) Icon = windowIcon;

            // 1. Battery mode group
            GroupBox grpBattery = new GroupBox
            {
                Text = "仅电池时启用守护",
                Location = new Point(14, 12),
                Size = new Size(348, 106)
            };

            _rdoBatteryOff = new RadioButton
            {
                Text = "关闭",
                AutoSize = true,
                Location = new Point(16, 24),
                Checked = (config.BatteryMode == BatteryKeepAwakeMode.Off)
            };
            _rdoBatteryOnce = new RadioButton
            {
                Text = "仅本次有效",
                AutoSize = true,
                Location = new Point(16, 50),
                Checked = (config.BatteryMode == BatteryKeepAwakeMode.OnceUntilScreenOn)
            };
            _rdoBatteryAlways = new RadioButton
            {
                Text = "始终启用",
                AutoSize = true,
                Location = new Point(16, 76),
                Checked = (config.BatteryMode == BatteryKeepAwakeMode.Always)
            };

            grpBattery.Controls.Add(_rdoBatteryOff);
            grpBattery.Controls.Add(_rdoBatteryOnce);
            grpBattery.Controls.Add(_rdoBatteryAlways);

            // 2. Delay settings group (separate toggles for AGY exit & unplug)
            GroupBox grpDelay = new GroupBox
            {
                Text = "延迟设置",
                Location = new Point(14, 128),
                Size = new Size(348, 86)
            };

            _chkAgyExitDelay = new CheckBox
            {
                Text = string.Format("关闭 Antigravity 后延迟 {0} 秒", config.AgyExitDelaySeconds),
                AutoSize = true,
                Location = new Point(16, 26),
                Checked = config.AgyExitDelayEnabled
            };
            _chkUnplugDelay = new CheckBox
            {
                Text = string.Format("合盖断电后延迟 {0} 秒", config.UnplugDelaySeconds),
                AutoSize = true,
                Location = new Point(16, 54),
                Checked = config.UnplugDelayEnabled
            };

            grpDelay.Controls.Add(_chkAgyExitDelay);
            grpDelay.Controls.Add(_chkUnplugDelay);

            // 3. Unplug-while-closed action group
            GroupBox grpUnplug = new GroupBox
            {
                Text = "合盖断电保护",
                Location = new Point(14, 224),
                Size = new Size(348, 72)
            };

            _rdoUnplugHibernate = new RadioButton
            {
                Text = "休眠",
                AutoSize = true,
                Location = new Point(16, 32),
                Checked = (config.UnplugAction == UnplugLidAction.Hibernate)
            };
            _rdoUnplugSleep = new RadioButton
            {
                Text = "睡眠",
                AutoSize = true,
                Location = new Point(116, 32),
                Checked = (config.UnplugAction == UnplugLidAction.Sleep)
            };
            _rdoUnplugOff = new RadioButton
            {
                Text = "关闭",
                AutoSize = true,
                Location = new Point(216, 32),
                Checked = (config.UnplugAction == UnplugLidAction.Off)
            };

            _rdoUnplugHibernate.CheckedChanged += (s, e) => SyncUnplugDelayEnabled();
            _rdoUnplugSleep.CheckedChanged += (s, e) => SyncUnplugDelayEnabled();
            _rdoUnplugOff.CheckedChanged += (s, e) => SyncUnplugDelayEnabled();

            grpUnplug.Controls.Add(_rdoUnplugHibernate);
            grpUnplug.Controls.Add(_rdoUnplugSleep);
            grpUnplug.Controls.Add(_rdoUnplugOff);

            // Buttons
            Button btnOk = new Button
            {
                Text = "确定",
                DialogResult = DialogResult.OK,
                Location = new Point(196, 312),
                Size = new Size(78, 28)
            };
            Button btnCancel = new Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                Location = new Point(284, 312),
                Size = new Size(78, 28)
            };

            AcceptButton = btnOk;
            CancelButton = btnCancel;

            Controls.Add(grpBattery);
            Controls.Add(grpDelay);
            Controls.Add(grpUnplug);
            Controls.Add(btnOk);
            Controls.Add(btnCancel);

            SyncUnplugDelayEnabled();
        }

        private void SyncUnplugDelayEnabled()
        {
            _chkUnplugDelay.Enabled = !_rdoUnplugOff.Checked;
        }
    }
}
