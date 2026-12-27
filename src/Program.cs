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
                    string errAc, errDc;
                    bool okAc = ctrl.TryApplyAcSettings(config.BaselineAc, out errAc);
                    bool okDc = ctrl.TryApplyDcSettings(config.BaselineDc, out errDc);
                    Logger.Info(string.Format("CLI --restore ac={0}, dc={1}", okAc, okDc));
                    return (okAc && okDc) ? 0 : 1;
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
            TimeSpan tenSec = TimeSpan.FromSeconds(10);

            // 1. KeepAwake state machine tests (with & without AGY exit delay, and battery modes)
            GuardStateMachine sm = new GuardStateMachine();
            if (!sm.Evaluate(true, true, BatteryKeepAwakeMode.Off, true, tenSec, t0))
            { allPass = false; report.AppendLine("FAIL: AC+AGY should activate"); }
            if (!sm.Evaluate(true, false, BatteryKeepAwakeMode.Off, true, tenSec, t0.AddSeconds(5)))
            { allPass = false; report.AppendLine("FAIL: AGY exit delay should hold at +5s"); }
            if (!sm.Evaluate(true, false, BatteryKeepAwakeMode.Off, true, tenSec, t0.AddSeconds(14)))
            { allPass = false; report.AppendLine("FAIL: AGY exit delay should hold at 9s elapsed"); }
            if (sm.Evaluate(true, false, BatteryKeepAwakeMode.Off, true, tenSec, t0.AddSeconds(15)))
            { allPass = false; report.AppendLine("FAIL: AGY exit delay should deactivate at 10s"); }

            // Immediate deactivation when AGY exit delay is disabled
            sm.Evaluate(true, true, BatteryKeepAwakeMode.Off, false, tenSec, t0.AddSeconds(16));
            if (sm.Evaluate(true, false, BatteryKeepAwakeMode.Off, false, tenSec, t0.AddSeconds(17)))
            { allPass = false; report.AppendLine("FAIL: AGY exit with delay disabled must deactivate immediately"); }

            // Battery mode Off vs Once/Always
            sm.Evaluate(true, true, BatteryKeepAwakeMode.Off, true, tenSec, t0.AddSeconds(18));
            if (sm.Evaluate(false, true, BatteryKeepAwakeMode.Off, true, tenSec, t0.AddSeconds(19)))
            { allPass = false; report.AppendLine("FAIL: Battery with BatteryMode=Off must deactivate immediately"); }
            if (!sm.Evaluate(false, true, BatteryKeepAwakeMode.OnceUntilScreenOn, true, tenSec, t0.AddSeconds(20)))
            { allPass = false; report.AppendLine("FAIL: Battery with BatteryMode=Once should activate"); }
            if (!sm.Evaluate(false, true, BatteryKeepAwakeMode.Always, true, tenSec, t0.AddSeconds(21)))
            { allPass = false; report.AppendLine("FAIL: Battery with BatteryMode=Always should activate"); }

            // 2. Unplug-while-lid-closed policy tests (delayed, immediate, and battery-mode bypass)
            UnplugWhileClosedPolicy up = new UnplugWhileClosedPolicy(true);
            if (up.Evaluate(false, 1, UnplugLidAction.Hibernate, BatteryKeepAwakeMode.Off, true, tenSec, t0) != UnplugTriggerResult.None)
            { allPass = false; report.AppendLine("FAIL: Open lid unplug must not arm"); }
            up.Evaluate(true, 0, UnplugLidAction.Hibernate, BatteryKeepAwakeMode.Off, true, tenSec, t0.AddSeconds(1));
            if (up.Evaluate(false, 0, UnplugLidAction.Hibernate, BatteryKeepAwakeMode.Off, true, tenSec, t0.AddSeconds(2)) != UnplugTriggerResult.Armed)
            { allPass = false; report.AppendLine("FAIL: Closed lid unplug with delay must arm"); }
            if (up.Evaluate(false, 0, UnplugLidAction.Hibernate, BatteryKeepAwakeMode.Off, true, tenSec, t0.AddSeconds(11)) != UnplugTriggerResult.None)
            { allPass = false; report.AppendLine("FAIL: Must not fire before 10s"); }
            if (up.Evaluate(false, 0, UnplugLidAction.Hibernate, BatteryKeepAwakeMode.Off, true, tenSec, t0.AddSeconds(12)) != UnplugTriggerResult.FireSuspend)
            { allPass = false; report.AppendLine("FAIL: Must fire at 10s"); }
            if (up.Evaluate(false, 0, UnplugLidAction.Hibernate, BatteryKeepAwakeMode.Off, true, tenSec, t0.AddSeconds(20)) != UnplugTriggerResult.None)
            { allPass = false; report.AppendLine("FAIL: Resume on DC must not re-arm"); }

            // Immediate 0s unplug trigger when UnplugDelayEnabled = false
            up.Evaluate(true, 0, UnplugLidAction.Hibernate, BatteryKeepAwakeMode.Off, false, tenSec, t0.AddSeconds(21));
            if (up.Evaluate(false, 0, UnplugLidAction.Hibernate, BatteryKeepAwakeMode.Off, false, tenSec, t0.AddSeconds(22)) != UnplugTriggerResult.FireSuspend)
            { allPass = false; report.AppendLine("FAIL: Closed lid unplug without delay must fire immediately"); }

            // Battery keep-awake enabled must suppress unplug suspend
            up.Evaluate(true, 0, UnplugLidAction.Hibernate, BatteryKeepAwakeMode.OnceUntilScreenOn, false, tenSec, t0.AddSeconds(23));
            if (up.Evaluate(false, 0, UnplugLidAction.Hibernate, BatteryKeepAwakeMode.OnceUntilScreenOn, false, tenSec, t0.AddSeconds(24)) != UnplugTriggerResult.None)
            { allPass = false; report.AppendLine("FAIL: Battery keep-awake enabled must suppress unplug suspend"); }

            // 3. OnceBatteryTracker tests
            OnceBatteryTracker once = new OnceBatteryTracker();
            once.SyncMode(BatteryKeepAwakeMode.OnceUntilScreenOn, 1, 1); // armed while lid open & screen on
            if (once.OnDisplayTransition(1, 1))
            { allPass = false; report.AppendLine("FAIL: Screen-on before ever going dark must not consume"); }
            if (once.OnLidTransition(0))
            { allPass = false; report.AppendLine("FAIL: Lid close should only mark dark, not consume"); }
            if (once.OnDisplayTransition(1, 0))
            { allPass = false; report.AppendLine("FAIL: Transient display-on while lid closed must be ignored"); }
            if (!once.OnLidTransition(1))
            { allPass = false; report.AppendLine("FAIL: Lid open after close must consume Once mode"); }

            // Armed while open, screen turns off then on (without closing lid)
            once.SyncMode(BatteryKeepAwakeMode.OnceUntilScreenOn, 1, 1);
            if (once.OnDisplayTransition(0, 1))
            { allPass = false; report.AppendLine("FAIL: Display-off must not consume"); }
            if (!once.OnDisplayTransition(1, 1))
            { allPass = false; report.AppendLine("FAIL: Next display-on must consume Once mode"); }

            // Armed while already lid-closed -> next lid-open consumes immediately
            once.SyncMode(BatteryKeepAwakeMode.OnceUntilScreenOn, 0, 0);
            if (!once.OnLidTransition(1))
            { allPass = false; report.AppendLine("FAIL: Armed while closed must consume on next lid open"); }

            // 4. Shutdown privilege & Hibernate capability checks
            string privErr;
            bool privOk = PowerProfileController.EnableShutdownPrivilege(out privErr);
            bool hiberAllowed = NativeMethods.IsPwrHibernateAllowed();
            bool suspendAllowed = NativeMethods.IsPwrSuspendAllowed();
            if (!privOk) { allPass = false; report.AppendLine("FAIL: EnableShutdownPrivilege: " + privErr); }
            if (!hiberAllowed && !suspendAllowed) { allPass = false; report.AppendLine("FAIL: Neither Hibernate nor Suspend allowed"); }

            // 5. Native AC and DC power read/write roundtrips
            PowerProfileController ctrl = new PowerProfileController();
            AcPowerSettings beforeAc;
            DcPowerSettings beforeDc;
            string err;
            if (!ctrl.TryReadActiveAcSettings(out beforeAc, out err))
            {
                allPass = false;
                report.AppendLine("FAIL: TryReadActiveAcSettings: " + err);
            }
            else
            {
                report.AppendLine("Current AC: " + beforeAc);
                if (!ctrl.TryApplyAcSettings(beforeAc, out err))
                {
                    allPass = false;
                    report.AppendLine("FAIL: TryApplyAcSettings roundtrip: " + err);
                }
            }

            if (!ctrl.TryReadActiveDcSettings(out beforeDc, out err))
            {
                allPass = false;
                report.AppendLine("FAIL: TryReadActiveDcSettings: " + err);
            }
            else
            {
                report.AppendLine("Current DC: " + beforeDc);
                if (!ctrl.TryApplyDcSettings(beforeDc, out err))
                {
                    allPass = false;
                    report.AppendLine("FAIL: TryApplyDcSettings roundtrip: " + err);
                }
            }

            report.AppendLine("Baseline AC: " + config.BaselineAc);
            report.AppendLine("Baseline DC: " + config.BaselineDc);
            report.AppendLine("BatteryMode: " + config.BatteryMode);
            report.AppendLine("AgyExitDelay: " + config.AgyExitDelayEnabled + " (" + config.AgyExitDelaySeconds + "s)");
            report.AppendLine("UnplugAction: " + config.UnplugAction + ", UnplugDelay: " + config.UnplugDelayEnabled + " (" + config.UnplugDelaySeconds + "s)");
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
