using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LidGuard
{
    internal sealed class SettingsForm : Form
    {
        private readonly CheckedListBox _chkTargets;
        private readonly TextBox _txtCustomProcess;
        private readonly Button _btnAddCustom;
        private readonly Button _btnPickProcess;
        private readonly Button _btnRemoveCustom;

        private readonly RadioButton _rdoBatteryOff;
        private readonly RadioButton _rdoBatteryOnce;
        private readonly RadioButton _rdoBatteryAlways;

        private readonly CheckBox _chkAgyExitDelay;
        private readonly CheckBox _chkUnplugDelay;

        private readonly RadioButton _rdoUnplugHibernate;
        private readonly RadioButton _rdoUnplugSleep;
        private readonly RadioButton _rdoUnplugOff;

        private readonly List<WatchTarget> _workingTargets;

        public List<WatchTarget> SelectedTargets
        {
            get
            {
                List<WatchTarget> list = new List<WatchTarget>();
                for (int i = 0; i < _workingTargets.Count; i++)
                {
                    WatchTarget clone = _workingTargets[i].Clone();
                    clone.Enabled = _chkTargets.GetItemChecked(i);
                    list.Add(clone);
                }
                return list;
            }
        }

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
            _workingTargets = new List<WatchTarget>();
            foreach (WatchTarget t in config.Targets)
            {
                _workingTargets.Add(t.Clone());
            }

            SuspendLayout();

            Text = "LidGuard - 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
            ClientSize = new Size(432, 502);
            if (windowIcon != null) Icon = windowIcon;

            // 1. Monitored processes group
            GroupBox grpTargets = new GroupBox
            {
                Text = "守护进程",
                Location = new Point(14, 12),
                Size = new Size(404, 198)
            };

            _chkTargets = new CheckedListBox
            {
                Location = new Point(14, 24),
                Size = new Size(376, 124),
                CheckOnClick = true,
                IntegralHeight = false
            };
            _chkTargets.SelectedIndexChanged += (s, e) => SyncRemoveButtonState();

            _txtCustomProcess = new TextBox
            {
                Location = new Point(14, 158),
                Size = new Size(182, 24)
            };
            _txtCustomProcess.KeyDown += OnCustomTextKeyDown;

            _btnAddCustom = new Button
            {
                Text = "添加",
                Location = new Point(202, 157),
                Size = new Size(56, 26)
            };
            _btnAddCustom.Click += (s, e) => AddCustomProcess(_txtCustomProcess.Text);

            _btnPickProcess = new Button
            {
                Text = "选择...",
                Location = new Point(264, 157),
                Size = new Size(64, 26)
            };
            _btnPickProcess.Click += OnPickRunningProcess;

            _btnRemoveCustom = new Button
            {
                Text = "移除",
                Location = new Point(334, 157),
                Size = new Size(56, 26),
                Enabled = false
            };
            _btnRemoveCustom.Click += OnRemoveSelectedCustom;

            grpTargets.Controls.Add(_chkTargets);
            grpTargets.Controls.Add(_txtCustomProcess);
            grpTargets.Controls.Add(_btnAddCustom);
            grpTargets.Controls.Add(_btnPickProcess);
            grpTargets.Controls.Add(_btnRemoveCustom);

            // 2. Battery mode group
            GroupBox grpBattery = new GroupBox
            {
                Text = "仅电池时启用守护",
                Location = new Point(14, 220),
                Size = new Size(404, 62)
            };

            _rdoBatteryOff = new RadioButton
            {
                Text = "关闭",
                AutoSize = true,
                Location = new Point(16, 28),
                Checked = (config.BatteryMode == BatteryKeepAwakeMode.Off)
            };
            _rdoBatteryOnce = new RadioButton
            {
                Text = "仅本次有效",
                AutoSize = true,
                Location = new Point(118, 28),
                Checked = (config.BatteryMode == BatteryKeepAwakeMode.OnceUntilScreenOn)
            };
            _rdoBatteryAlways = new RadioButton
            {
                Text = "始终启用",
                AutoSize = true,
                Location = new Point(256, 28),
                Checked = (config.BatteryMode == BatteryKeepAwakeMode.Always)
            };

            grpBattery.Controls.Add(_rdoBatteryOff);
            grpBattery.Controls.Add(_rdoBatteryOnce);
            grpBattery.Controls.Add(_rdoBatteryAlways);

            // 3. Delay settings group
            GroupBox grpDelay = new GroupBox
            {
                Text = "延迟设置",
                Location = new Point(14, 292),
                Size = new Size(404, 84)
            };

            _chkAgyExitDelay = new CheckBox
            {
                Text = string.Format("守护进程退出后延迟 {0} 秒", config.AgyExitDelaySeconds),
                AutoSize = true,
                Location = new Point(16, 25),
                Checked = config.AgyExitDelayEnabled
            };
            _chkUnplugDelay = new CheckBox
            {
                Text = string.Format("合盖断电后延迟 {0} 秒", config.UnplugDelaySeconds),
                AutoSize = true,
                Location = new Point(16, 53),
                Checked = config.UnplugDelayEnabled
            };

            grpDelay.Controls.Add(_chkAgyExitDelay);
            grpDelay.Controls.Add(_chkUnplugDelay);

            // 4. Unplug-while-closed action group
            GroupBox grpUnplug = new GroupBox
            {
                Text = "合盖断电保护",
                Location = new Point(14, 386),
                Size = new Size(404, 62)
            };

            _rdoUnplugHibernate = new RadioButton
            {
                Text = "休眠",
                AutoSize = true,
                Location = new Point(16, 28),
                Checked = (config.UnplugAction == UnplugLidAction.Hibernate)
            };
            _rdoUnplugSleep = new RadioButton
            {
                Text = "睡眠",
                AutoSize = true,
                Location = new Point(118, 28),
                Checked = (config.UnplugAction == UnplugLidAction.Sleep)
            };
            _rdoUnplugOff = new RadioButton
            {
                Text = "关闭",
                AutoSize = true,
                Location = new Point(256, 28),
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
                Location = new Point(252, 460),
                Size = new Size(78, 28)
            };
            Button btnCancel = new Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                Location = new Point(340, 460),
                Size = new Size(78, 28)
            };

            AcceptButton = btnOk;
            CancelButton = btnCancel;

            Controls.Add(grpTargets);
            Controls.Add(grpBattery);
            Controls.Add(grpDelay);
            Controls.Add(grpUnplug);
            Controls.Add(btnOk);
            Controls.Add(btnCancel);

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();

            PopulateTargetList();
            SyncUnplugDelayEnabled();
        }

        private void PopulateTargetList()
        {
            _chkTargets.Items.Clear();
            for (int i = 0; i < _workingTargets.Count; i++)
            {
                _chkTargets.Items.Add(_workingTargets[i].ToString(), _workingTargets[i].Enabled);
            }
            SyncRemoveButtonState();
        }

        private void OnCustomTextKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                AddCustomProcess(_txtCustomProcess.Text);
            }
        }

        private void AddCustomProcess(string rawInput)
        {
            string normalized = WatchTarget.NormalizeProcessName(rawInput);
            if (string.IsNullOrEmpty(normalized)) return;

            string newId = "custom:" + normalized.ToLowerInvariant();
            for (int i = 0; i < _workingTargets.Count; i++)
            {
                WatchTarget existing = _workingTargets[i];
                if (string.Equals(existing.Id, newId, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(existing.DisplayName, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    _chkTargets.SetItemChecked(i, true);
                    _chkTargets.SelectedIndex = i;
                    _txtCustomProcess.Clear();
                    return;
                }
            }

            WatchTarget added = WatchTarget.CreateCustom(normalized, true);
            _workingTargets.Add(added);
            int idx = _chkTargets.Items.Add(added.ToString(), true);
            _chkTargets.SelectedIndex = idx;
            _txtCustomProcess.Clear();
            SyncRemoveButtonState();
        }

        private void OnPickRunningProcess(object sender, EventArgs e)
        {
            using (ProcessPickerForm picker = new ProcessPickerForm(Icon))
            {
                if (picker.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(picker.SelectedProcessName))
                {
                    AddCustomProcess(picker.SelectedProcessName);
                }
            }
        }

        private void OnRemoveSelectedCustom(object sender, EventArgs e)
        {
            int idx = _chkTargets.SelectedIndex;
            if (idx < 0 || idx >= _workingTargets.Count) return;
            if (_workingTargets[idx].IsBuiltin) return;

            _workingTargets.RemoveAt(idx);
            _chkTargets.Items.RemoveAt(idx);
            SyncRemoveButtonState();
        }

        private void SyncRemoveButtonState()
        {
            int idx = _chkTargets.SelectedIndex;
            _btnRemoveCustom.Enabled = (idx >= 0 && idx < _workingTargets.Count && !_workingTargets[idx].IsBuiltin);
        }

        private void SyncUnplugDelayEnabled()
        {
            _chkUnplugDelay.Enabled = !_rdoUnplugOff.Checked;
        }
    }

    internal sealed class ProcessPickerForm : Form
    {
        private readonly TextBox _txtFilter;
        private readonly ListBox _lstProcesses;
        private readonly List<string> _allProcesses;

        public string SelectedProcessName { get; private set; }

        public ProcessPickerForm(Icon windowIcon)
        {
            _allProcesses = ProcessMonitor.ListSelectableRunningProcesses();

            SuspendLayout();

            Text = "选择运行中的进程";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
            ClientSize = new Size(310, 340);
            if (windowIcon != null) Icon = windowIcon;

            _txtFilter = new TextBox
            {
                Location = new Point(12, 12),
                Size = new Size(286, 24)
            };
            _txtFilter.TextChanged += (s, e) => RefreshList();

            _lstProcesses = new ListBox
            {
                Location = new Point(12, 44),
                Size = new Size(286, 246),
                IntegralHeight = false
            };
            _lstProcesses.DoubleClick += (s, e) => ConfirmSelection();

            Button btnOk = new Button
            {
                Text = "添加",
                Location = new Point(142, 300),
                Size = new Size(74, 28)
            };
            btnOk.Click += (s, e) => ConfirmSelection();

            Button btnCancel = new Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                Location = new Point(224, 300),
                Size = new Size(74, 28)
            };

            AcceptButton = btnOk;
            CancelButton = btnCancel;

            Controls.Add(_txtFilter);
            Controls.Add(_lstProcesses);
            Controls.Add(btnOk);
            Controls.Add(btnCancel);

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();

            RefreshList();
        }

        private void RefreshList()
        {
            string filter = (_txtFilter.Text ?? string.Empty).Trim();
            _lstProcesses.BeginUpdate();
            _lstProcesses.Items.Clear();
            for (int i = 0; i < _allProcesses.Count; i++)
            {
                string p = _allProcesses[i];
                if (filter.Length == 0 || p.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _lstProcesses.Items.Add(p);
                }
            }
            _lstProcesses.EndUpdate();
        }

        private void ConfirmSelection()
        {
            if (_lstProcesses.SelectedItem == null) return;
            SelectedProcessName = _lstProcesses.SelectedItem.ToString();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
