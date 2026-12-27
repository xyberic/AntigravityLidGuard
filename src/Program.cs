using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AntigravityLidGuard
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string configPath = Path.Combine(baseDir, "baseline.json");
            GuardConfig config = GuardConfig.Load(configPath);

            if (args.Length > 0)
            {
                string cmd = args[0].Trim().ToLowerInvariant();
                if (cmd == "--test")
                {
                    return RunSelfTests(config);
                }
                if (cmd == "--install-autostart")
                {
                    AutostartManager.SetEnabled(true, Application.ExecutablePath);
                    return 0;
                }
                if (cmd == "--uninstall-autostart")
                {
                    AutostartManager.SetEnabled(false, Application.ExecutablePath);
                    return 0;
                }
                if (cmd == "--stop")
                {
                    IntPtr hwnd = NativeMethods.FindWindow(null, "AntigravityLidGuardEventWindow");
                    if (hwnd != IntPtr.Zero)
                    {
                        NativeMethods.PostMessage(hwnd, (uint)NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    }
                    return 0;
                }
                if (cmd == "--restore")
                {
                    PowerProfileController ctrl = new PowerProfileController();
                    PowerProfileController.SetSystemKeepAwake(false);
                    string err;
                    bool ok = ctrl.TryApplyAcSettings(config.BaselineAc, out err);
                    Logger.Info("CLI --restore result=" + ok + (ok ? "" : " err=" + err));
                    return ok ? 0 : 1;
                }
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, @"Local\AntigravityLidGuard_v1", out createdNew))
            {
                if (!createdNew)
                {
                    Logger.Info("Another instance is already running; exiting duplicate launch.");
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new GuardTrayContext(config));
            }
            return 0;
        }

        private static int RunSelfTests(GuardConfig config)
        {
            StringBuilder report = new StringBuilder();
            bool allPass = true;
            DateTime t0 = new DateTime(2026, 12, 27, 0, 0, 0, DateTimeKind.Utc);

            // 1. KeepAwake state machine tests
            GuardStateMachine sm = new GuardStateMachine(TimeSpan.FromSeconds(10));
            if (!sm.Evaluate(true, true, t0)) { allPass = false; report.AppendLine("FAIL: AC+AGY should activate"); }
            if (!sm.Evaluate(true, false, t0.AddSeconds(5))) { allPass = false; report.AppendLine("FAIL: Debounce start at +5s should hold"); }
            if (!sm.Evaluate(true, false, t0.AddSeconds(14))) { allPass = false; report.AppendLine("FAIL: Debounce at 9s elapsed should hold"); }
            if (sm.Evaluate(true, false, t0.AddSeconds(15))) { allPass = false; report.AppendLine("FAIL: After 10s debounce should deactivate"); }
            if (!sm.Evaluate(true, true, t0.AddSeconds(16))) { allPass = false; report.AppendLine("FAIL: Re-activate on AC+AGY"); }
            if (sm.Evaluate(false, true, t0.AddSeconds(17))) { allPass = false; report.AppendLine("FAIL: Battery must deactivate immediately"); }

            // 2. Unplug-while-lid-closed policy tests
            UnplugWhileClosedPolicy up = new UnplugWhileClosedPolicy(true, TimeSpan.FromSeconds(10));
            if (up.Evaluate(false, 1, UnplugLidAction.Hibernate, t0) != UnplugTriggerResult.None)
            { allPass = false; report.AppendLine("FAIL: Open lid unplug must not arm"); }
            up.Evaluate(true, 0, UnplugLidAction.Hibernate, t0.AddSeconds(1));
            if (up.Evaluate(false, 0, UnplugLidAction.Hibernate, t0.AddSeconds(2)) != UnplugTriggerResult.Armed)
            { allPass = false; report.AppendLine("FAIL: Closed lid unplug must arm"); }
            if (up.Evaluate(false, 0, UnplugLidAction.Hibernate, t0.AddSeconds(11)) != UnplugTriggerResult.None)
            { allPass = false; report.AppendLine("FAIL: Must not fire before 10s"); }
            if (up.Evaluate(false, 0, UnplugLidAction.Hibernate, t0.AddSeconds(12)) != UnplugTriggerResult.FireSuspend)
            { allPass = false; report.AppendLine("FAIL: Must fire at 10s"); }
            if (up.Evaluate(false, 0, UnplugLidAction.Hibernate, t0.AddSeconds(20)) != UnplugTriggerResult.None)
            { allPass = false; report.AppendLine("FAIL: Resume on DC must not re-arm"); }
            up.Evaluate(true, 0, UnplugLidAction.Hibernate, t0.AddSeconds(21));
            if (up.Evaluate(false, 0, UnplugLidAction.Hibernate, t0.AddSeconds(22)) != UnplugTriggerResult.Armed)
            { allPass = false; report.AppendLine("FAIL: Second unplug must arm"); }
            if (up.Evaluate(false, 1, UnplugLidAction.Hibernate, t0.AddSeconds(25)) != UnplugTriggerResult.Cancelled)
            { allPass = false; report.AppendLine("FAIL: Opening lid must cancel"); }
            up.Evaluate(true, 0, UnplugLidAction.Hibernate, t0.AddSeconds(26));
            up.Evaluate(false, 0, UnplugLidAction.Hibernate, t0.AddSeconds(27));
            if (up.Evaluate(true, 0, UnplugLidAction.Hibernate, t0.AddSeconds(30)) != UnplugTriggerResult.Cancelled)
            { allPass = false; report.AppendLine("FAIL: Replugging AC must cancel"); }

            // 3. Shutdown privilege & Hibernate capability checks
            string privErr;
            bool privOk = PowerProfileController.EnableShutdownPrivilege(out privErr);
            bool hiberAllowed = NativeMethods.IsPwrHibernateAllowed();
            bool suspendAllowed = NativeMethods.IsPwrSuspendAllowed();
            if (!privOk) { allPass = false; report.AppendLine("FAIL: EnableShutdownPrivilege: " + privErr); }
            if (!hiberAllowed && !suspendAllowed) { allPass = false; report.AppendLine("FAIL: Neither Hibernate nor Suspend allowed"); }

            // 4. Native power read/write roundtrip
            PowerProfileController ctrl = new PowerProfileController();
            AcPowerSettings before;
            string err;
            if (!ctrl.TryReadActiveAcSettings(out before, out err))
            {
                allPass = false;
                report.AppendLine("FAIL: TryReadActiveAcSettings: " + err);
            }
            else
            {
                report.AppendLine("Current AC: " + before);
                if (!ctrl.TryApplyAcSettings(before, out err))
                {
                    allPass = false;
                    report.AppendLine("FAIL: TryApplyAcSettings roundtrip: " + err);
                }
            }

            report.AppendLine("Baseline AC: " + config.BaselineAc);
            report.AppendLine("UnplugLidAction: " + config.UnplugAction + " (" + config.UnplugDelaySeconds + "s)");
            report.AppendLine("SeShutdownPrivilege: " + privOk);
            report.AppendLine("IsPwrHibernateAllowed: " + hiberAllowed + ", IsPwrSuspendAllowed: " + suspendAllowed);
            report.AppendLine("AC Online: " + PowerProfileController.IsOnAcPower());
            report.AppendLine("Antigravity Running: " + PowerProfileController.IsAntigravityRunning());
            report.AppendLine("RESULT: " + (allPass ? "PASS" : "FAIL"));

            string outFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selftest.txt");
            File.WriteAllText(outFile, report.ToString(), Encoding.UTF8);
            return allPass ? 0 : 1;
        }
    }
}
