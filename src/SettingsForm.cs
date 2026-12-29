using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LidGuard
{
    internal sealed class SettingsForm : Form
    {
        private readonly GroupBox _grpTargets;
        private readonly CheckedListBox _chkTargets;
        private readonly TextBox _txtCustomProcess;
        private readonly Button _btnAddCustom;
        private readonly Button _btnPickProcess;
        private readonly Button _btnRemoveCustom;

        private readonly GroupBox _grpBattery;
        private readonly RadioButton _rdoBatteryOff;
        private readonly RadioButton _rdoBatteryOnce;
        private readonly RadioButton _rdoBatteryAlways;

        private readonly GroupBox _grpDelay;
        private readonly CheckBox _chkAgyExitDelay;
        private readonly CheckBox _chkUnplugDelay;

        private readonly GroupBox _grpUnplug;
        private readonly RadioButton _rdoUnplugHibernate;
        private readonly RadioButton _rdoUnplugSleep;
        private readonly RadioButton _rdoUnplugOff;

        private readonly Button _btnOk;
        private readonly Button _btnCancel;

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
            AutoScaleMode = AutoScaleMode.None;
            BackColor = SystemColors.Control;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
            if (windowIcon != null) Icon = windowIcon;

            // 1. Monitored processes group
            _grpTargets = new GroupBox
            {
                Text = "守护进程",
                BackColor = SystemColors.Control
            };

            _chkTargets = new CheckedListBox
            {
                CheckOnClick = true,
                IntegralHeight = false
            };
            _chkTargets.SelectedIndexChanged += (s, e) => SyncRemoveButtonState();

            _txtCustomProcess = new TextBox();
            _txtCustomProcess.KeyDown += OnCustomTextKeyDown;

            _btnAddCustom = new Button
            {
                Text = "添加",
                UseVisualStyleBackColor = true
            };
            _btnAddCustom.Click += (s, e) => AddCustomProcess(_txtCustomProcess.Text);

            _btnPickProcess = new Button
            {
                Text = "选择...",
                UseVisualStyleBackColor = true
            };
            _btnPickProcess.Click += OnPickRunningProcess;

            _btnRemoveCustom = new Button
            {
                Text = "移除",
                UseVisualStyleBackColor = true,
                Enabled = false
            };
            _btnRemoveCustom.Click += OnRemoveSelectedCustom;

            _grpTargets.Controls.Add(_chkTargets);
            _grpTargets.Controls.Add(_txtCustomProcess);
            _grpTargets.Controls.Add(_btnAddCustom);
            _grpTargets.Controls.Add(_btnPickProcess);
            _grpTargets.Controls.Add(_btnRemoveCustom);

            // 2. Battery mode group
            _grpBattery = new GroupBox
            {
                Text = "未插电（使用电池）时",
                BackColor = SystemColors.Control
            };

            _rdoBatteryOff = new RadioButton
            {
                Text = "不守护",
                AutoSize = true,
                BackColor = SystemColors.Control,
                Checked = (config.BatteryMode == BatteryKeepAwakeMode.Off)
            };
            _rdoBatteryOnce = new RadioButton
            {
                Text = "仅本次有效",
                AutoSize = true,
                BackColor = SystemColors.Control,
                Checked = (config.BatteryMode == BatteryKeepAwakeMode.OnceUntilScreenOn)
            };
            _rdoBatteryAlways = new RadioButton
            {
                Text = "允许守护",
                AutoSize = true,
                BackColor = SystemColors.Control,
                Checked = (config.BatteryMode == BatteryKeepAwakeMode.Always)
            };

            _grpBattery.Controls.Add(_rdoBatteryOff);
            _grpBattery.Controls.Add(_rdoBatteryOnce);
            _grpBattery.Controls.Add(_rdoBatteryAlways);

            // 3. Delay settings group
            _grpDelay = new GroupBox
            {
                Text = "延迟设置",
                BackColor = SystemColors.Control
            };

            _chkAgyExitDelay = new CheckBox
            {
                Text = string.Format("守护进程退出后延迟 {0} 秒", config.AgyExitDelaySeconds),
                AutoSize = true,
                BackColor = SystemColors.Control,
                Checked = config.AgyExitDelayEnabled
            };
            _chkUnplugDelay = new CheckBox
            {
                Text = string.Format("合盖断电后延迟 {0} 秒", config.UnplugDelaySeconds),
                AutoSize = true,
                BackColor = SystemColors.Control,
                Checked = config.UnplugDelayEnabled
            };

            _grpDelay.Controls.Add(_chkAgyExitDelay);
            _grpDelay.Controls.Add(_chkUnplugDelay);

            // 4. Unplug-while-closed action group
            _grpUnplug = new GroupBox
            {
                Text = "合盖断电保护",
                BackColor = SystemColors.Control
            };

            _rdoUnplugHibernate = new RadioButton
            {
                Text = "休眠",
                AutoSize = true,
                BackColor = SystemColors.Control,
                Checked = (config.UnplugAction == UnplugLidAction.Hibernate)
            };
            _rdoUnplugSleep = new RadioButton
            {
                Text = "睡眠",
                AutoSize = true,
                BackColor = SystemColors.Control,
                Checked = (config.UnplugAction == UnplugLidAction.Sleep)
            };
            _rdoUnplugOff = new RadioButton
            {
                Text = "关闭",
                AutoSize = true,
                BackColor = SystemColors.Control,
                Checked = (config.UnplugAction == UnplugLidAction.Off)
            };

            _rdoUnplugHibernate.CheckedChanged += (s, e) => SyncUnplugDelayEnabled();
            _rdoUnplugSleep.CheckedChanged += (s, e) => SyncUnplugDelayEnabled();
            _rdoUnplugOff.CheckedChanged += (s, e) => SyncUnplugDelayEnabled();

            _grpUnplug.Controls.Add(_rdoUnplugHibernate);
            _grpUnplug.Controls.Add(_rdoUnplugSleep);
            _grpUnplug.Controls.Add(_rdoUnplugOff);

            // 5. Dialog buttons
            _btnOk = new Button
            {
                Text = "确定",
                DialogResult = DialogResult.OK,
                UseVisualStyleBackColor = true
            };
            _btnCancel = new Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                UseVisualStyleBackColor = true
            };

            AcceptButton = _btnOk;
            CancelButton = _btnCancel;

            Controls.Add(_grpTargets);
            Controls.Add(_grpBattery);
            Controls.Add(_grpDelay);
            Controls.Add(_grpUnplug);
            Controls.Add(_btnOk);
            Controls.Add(_btnCancel);

            PopulateTargetList();
            SyncUnplugDelayEnabled();
            ApplyDpiLayout();

            ResumeLayout(false);
            PerformLayout();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyDpiLayout();
        }

        /// <summary>
        /// Computes exact flat coordinates using current DPI and measured PreferredSize so
        /// controls never overlap, clip, or suffer nested-panel DWM transparency glitches.
        /// </summary>
        public void ApplyDpiLayout()
        {
            float scale = GetDpiScale();
            int pad = ScalePx(14, scale);
            int grpPadX = ScalePx(14, scale);
            int grpTop = ScalePx(24, scale);
            int grpBottom = ScalePx(14, scale);
            int gapY = ScalePx(10, scale);
            int gapX = ScalePx(8, scale);
            int radioGapX = ScalePx(24, scale);

            // Measure horizontal radio groups so groupWidth always fits all options comfortably.
            Size rBatOff = _rdoBatteryOff.GetPreferredSize(Size.Empty);
            Size rBatOnce = _rdoBatteryOnce.GetPreferredSize(Size.Empty);
            Size rBatAlways = _rdoBatteryAlways.GetPreferredSize(Size.Empty);
            int batteryRowW = rBatOff.Width + radioGapX + rBatOnce.Width + radioGapX + rBatAlways.Width;

            Size rUnplugH = _rdoUnplugHibernate.GetPreferredSize(Size.Empty);
            Size rUnplugS = _rdoUnplugSleep.GetPreferredSize(Size.Empty);
            Size rUnplugO = _rdoUnplugOff.GetPreferredSize(Size.Empty);
            int unplugRowW = rUnplugH.Width + radioGapX + rUnplugS.Width + radioGapX + rUnplugO.Width;

            Size chk1 = _chkAgyExitDelay.GetPreferredSize(Size.Empty);
            Size chk2 = _chkUnplugDelay.GetPreferredSize(Size.Empty);
            int delayRowW = Math.Max(chk1.Width, chk2.Width);

            int minInnerW = ScalePx(384, scale);
            int innerW = Math.Max(minInnerW, Math.Max(Math.Max(batteryRowW, unplugRowW), delayRowW));
            int groupW = innerW + grpPadX * 2;
            int y = pad;

            // Group 1: Monitored processes
            int btnH = Math.Max(ScalePx(28, scale), _btnAddCustom.GetPreferredSize(Size.Empty).Height + ScalePx(4, scale));
            int btnAddW = Math.Max(ScalePx(58, scale), _btnAddCustom.GetPreferredSize(Size.Empty).Width + ScalePx(14, scale));
            int btnPickW = Math.Max(ScalePx(68, scale), _btnPickProcess.GetPreferredSize(Size.Empty).Width + ScalePx(14, scale));
            int btnRemW = Math.Max(ScalePx(58, scale), _btnRemoveCustom.GetPreferredSize(Size.Empty).Width + ScalePx(14, scale));

            int listH = ScalePx(136, scale);
            _chkTargets.Bounds = new Rectangle(grpPadX, grpTop, innerW, listH);

            int barY = _chkTargets.Bottom + ScalePx(10, scale);
            int txtW = innerW - btnAddW - btnPickW - btnRemW - gapX * 3;
            int txtH = _txtCustomProcess.PreferredHeight;
            int txtY = barY + Math.Max(0, (btnH - txtH) / 2);

            _txtCustomProcess.Bounds = new Rectangle(grpPadX, txtY, txtW, txtH);
            _btnAddCustom.Bounds = new Rectangle(_txtCustomProcess.Right + gapX, barY, btnAddW, btnH);
            _btnPickProcess.Bounds = new Rectangle(_btnAddCustom.Right + gapX, barY, btnPickW, btnH);
            _btnRemoveCustom.Bounds = new Rectangle(_btnPickProcess.Right + gapX, barY, btnRemW, btnH);

            _grpTargets.Bounds = new Rectangle(pad, y, groupW, _btnAddCustom.Bottom + grpBottom);
            y = _grpTargets.Bottom + gapY;

            // Group 2: Battery mode
            int rx = grpPadX;
            _rdoBatteryOff.Bounds = new Rectangle(rx, grpTop, rBatOff.Width, rBatOff.Height);
            rx = _rdoBatteryOff.Right + radioGapX;
            _rdoBatteryOnce.Bounds = new Rectangle(rx, grpTop, rBatOnce.Width, rBatOnce.Height);
            rx = _rdoBatteryOnce.Right + radioGapX;
            _rdoBatteryAlways.Bounds = new Rectangle(rx, grpTop, rBatAlways.Width, rBatAlways.Height);

            int batRowH = Math.Max(rBatOff.Height, Math.Max(rBatOnce.Height, rBatAlways.Height));
            _grpBattery.Bounds = new Rectangle(pad, y, groupW, grpTop + batRowH + grpBottom);
            y = _grpBattery.Bottom + gapY;

            // Group 3: Delay toggles
            _chkAgyExitDelay.Bounds = new Rectangle(grpPadX, grpTop, chk1.Width, chk1.Height);
            _chkUnplugDelay.Bounds = new Rectangle(grpPadX, _chkAgyExitDelay.Bottom + ScalePx(8, scale), chk2.Width, chk2.Height);
            _grpDelay.Bounds = new Rectangle(pad, y, groupW, _chkUnplugDelay.Bottom + grpBottom);
            y = _grpDelay.Bottom + gapY;

            // Group 4: Unplug protection
            int ux = grpPadX;
            _rdoUnplugHibernate.Bounds = new Rectangle(ux, grpTop, rUnplugH.Width, rUnplugH.Height);
            ux = _rdoUnplugHibernate.Right + radioGapX;
            _rdoUnplugSleep.Bounds = new Rectangle(ux, grpTop, rUnplugS.Width, rUnplugS.Height);
            ux = _rdoUnplugSleep.Right + radioGapX;
            _rdoUnplugOff.Bounds = new Rectangle(ux, grpTop, rUnplugO.Width, rUnplugO.Height);

            int unplugRowH = Math.Max(rUnplugH.Height, Math.Max(rUnplugS.Height, rUnplugO.Height));
            _grpUnplug.Bounds = new Rectangle(pad, y, groupW, grpTop + unplugRowH + grpBottom);
            y = _grpUnplug.Bottom + ScalePx(14, scale);

            // Bottom buttons
            int dlgBtnW = ScalePx(82, scale);
            int dlgBtnH = Math.Max(ScalePx(30, scale), btnH);
            _btnCancel.Bounds = new Rectangle(pad + groupW - dlgBtnW, y, dlgBtnW, dlgBtnH);
            _btnOk.Bounds = new Rectangle(_btnCancel.Left - gapX - dlgBtnW, y, dlgBtnW, dlgBtnH);

            ClientSize = new Size(pad * 2 + groupW, _btnOk.Bottom + pad);
        }

        private float GetDpiScale()
        {
            try
            {
                uint dpi = NativeMethods.GetDpiForSystem();
                if (dpi >= 96) return dpi / 96.0f;
            }
            catch
            {
                // Fallback below
            }
            using (Graphics g = CreateGraphics())
            {
                return g.DpiX / 96.0f;
            }
        }

        private static int ScalePx(int dp, float scale)
        {
            return (int)Math.Round(dp * scale);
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
        private readonly Button _btnOk;
        private readonly Button _btnCancel;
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
            AutoScaleMode = AutoScaleMode.None;
            BackColor = SystemColors.Control;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
            if (windowIcon != null) Icon = windowIcon;

            _txtFilter = new TextBox();
            _txtFilter.TextChanged += (s, e) => RefreshList();

            _lstProcesses = new ListBox
            {
                IntegralHeight = false
            };
            _lstProcesses.DoubleClick += (s, e) => ConfirmSelection();

            _btnOk = new Button
            {
                Text = "添加",
                UseVisualStyleBackColor = true
            };
            _btnOk.Click += (s, e) => ConfirmSelection();

            _btnCancel = new Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                UseVisualStyleBackColor = true
            };

            AcceptButton = _btnOk;
            CancelButton = _btnCancel;

            Controls.Add(_txtFilter);
            Controls.Add(_lstProcesses);
            Controls.Add(_btnOk);
            Controls.Add(_btnCancel);

            ApplyDpiLayout();
            ResumeLayout(false);
            PerformLayout();

            RefreshList();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyDpiLayout();
        }

        private void ApplyDpiLayout()
        {
            float scale = 1.0f;
            try
            {
                uint dpi = NativeMethods.GetDpiForSystem();
                if (dpi >= 96) scale = dpi / 96.0f;
            }
            catch { }

            int pad = (int)Math.Round(12 * scale);
            int gap = (int)Math.Round(8 * scale);
            int innerW = (int)Math.Round(300 * scale);
            int listH = (int)Math.Round(240 * scale);
            int btnW = (int)Math.Round(76 * scale);
            int btnH = (int)Math.Round(28 * scale);

            _txtFilter.Bounds = new Rectangle(pad, pad, innerW, _txtFilter.PreferredHeight);
            _lstProcesses.Bounds = new Rectangle(pad, _txtFilter.Bottom + gap, innerW, listH);

            int btnY = _lstProcesses.Bottom + (int)Math.Round(10 * scale);
            _btnCancel.Bounds = new Rectangle(pad + innerW - btnW, btnY, btnW, btnH);
            _btnOk.Bounds = new Rectangle(_btnCancel.Left - gap - btnW, btnY, btnW, btnH);

            ClientSize = new Size(pad * 2 + innerW, _btnOk.Bottom + pad);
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
