using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AntigravityLidGuard
{
    internal sealed class PowerProfileController
    {
        public bool TryGetActiveSchemeGuid(out Guid scheme, out string error)
        {
            return TryGetActiveScheme(out scheme, out error);
        }

        public bool TryReadActiveAcSettings(out AcPowerSettings settings, out string error)
        {
            settings = null;
            error = null;
            Guid scheme;
            if (!TryGetActiveScheme(out scheme, out error)) return false;

            uint lid, lockSec, aspm, usb;
            if (!TryReadAc(scheme, PowerGuids.SubButtons, PowerGuids.LidAction, out lid, out error)) return false;
            if (!TryReadAc(scheme, PowerGuids.SubVideo, PowerGuids.VideoConLock, out lockSec, out error)) return false;
            if (!TryReadAc(scheme, PowerGuids.SubPciExpress, PowerGuids.PcieAspm, out aspm, out error)) return false;
            if (!TryReadAc(scheme, PowerGuids.SubUsb, PowerGuids.UsbSelectiveSuspend, out usb, out error)) return false;

            settings = new AcPowerSettings(lid, lockSec, aspm, usb);
            return true;
        }

        public bool TryApplyAcSettings(AcPowerSettings target, out string error)
        {
            error = null;
            Guid scheme;
            if (!TryGetActiveScheme(out scheme, out error)) return false;

            // Only AC (plugged-in) indexes are modified; DC (battery) indexes remain untouched.
            if (!TryWriteAc(scheme, PowerGuids.SubButtons, PowerGuids.LidAction, target.LidActionAc, out error)) return false;
            if (!TryWriteAc(scheme, PowerGuids.SubVideo, PowerGuids.VideoConLock, target.VideoConLockAc, out error)) return false;
            if (!TryWriteAc(scheme, PowerGuids.SubPciExpress, PowerGuids.PcieAspm, target.PcieAspmAc, out error)) return false;
            if (!TryWriteAc(scheme, PowerGuids.SubUsb, PowerGuids.UsbSelectiveSuspend, target.UsbSelectiveSuspendAc, out error)) return false;

            uint res = NativeMethods.PowerSetActiveScheme(IntPtr.Zero, ref scheme);
            if (res != 0)
            {
                error = "PowerSetActiveScheme failed with code " + res;
                return false;
            }

            return true;
        }

        public static bool IsOnAcPower()
        {
            NativeMethods.SYSTEM_POWER_STATUS status;
            if (!NativeMethods.GetSystemPowerStatus(out status)) return false;
            return status.ACLineStatus == 1;
        }

        public static bool IsAntigravityRunning()
        {
            Process[] procs = Process.GetProcessesByName("Antigravity");
            try
            {
                return procs.Length > 0;
            }
            finally
            {
                for (int i = 0; i < procs.Length; i++) procs[i].Dispose();
            }
        }

        public static void SetSystemKeepAwake(bool keepAwake)
        {
            uint flags = keepAwake
                ? (NativeMethods.ES_CONTINUOUS | NativeMethods.ES_SYSTEM_REQUIRED)
                : NativeMethods.ES_CONTINUOUS;
            NativeMethods.SetThreadExecutionState(flags);
        }

        public static bool EnableShutdownPrivilege(out string error)
        {
            error = null;
            IntPtr token = IntPtr.Zero;
            if (!NativeMethods.OpenProcessToken(
                NativeMethods.GetCurrentProcess(),
                NativeMethods.TOKEN_ADJUST_PRIVILEGES | NativeMethods.TOKEN_QUERY,
                out token))
            {
                error = "OpenProcessToken failed: " + Marshal.GetLastWin32Error();
                return false;
            }

            try
            {
                NativeMethods.LUID luid;
                if (!NativeMethods.LookupPrivilegeValue(null, "SeShutdownPrivilege", out luid))
                {
                    error = "LookupPrivilegeValue failed: " + Marshal.GetLastWin32Error();
                    return false;
                }

                NativeMethods.TOKEN_PRIVILEGES tp = new NativeMethods.TOKEN_PRIVILEGES
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = NativeMethods.SE_PRIVILEGE_ENABLED
                };

                if (!NativeMethods.AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero))
                {
                    error = "AdjustTokenPrivileges failed: " + Marshal.GetLastWin32Error();
                    return false;
                }

                int errCode = Marshal.GetLastWin32Error();
                if (errCode != 0)
                {
                    error = "SeShutdownPrivilege not granted (Win32=" + errCode + ")";
                    return false;
                }

                return true;
            }
            finally
            {
                NativeMethods.CloseHandle(token);
            }
        }

        public static bool TrySuspendSystem(UnplugLidAction action, out string detail)
        {
            detail = null;
            if (action == UnplugLidAction.Off)
            {
                detail = "Action is Off";
                return false;
            }

            string privErr;
            EnableShutdownPrivilege(out privErr);

            bool wantHibernate = (action == UnplugLidAction.Hibernate);
            if (wantHibernate && !NativeMethods.IsPwrHibernateAllowed())
            {
                Logger.Info("Hibernate not allowed by system; falling back to Sleep.");
                wantHibernate = false;
            }

            // Release any wake lock held by this process before suspending.
            SetSystemKeepAwake(false);

            bool ok = NativeMethods.SetSuspendState(wantHibernate, false, false);
            if (ok)
            {
                detail = wantHibernate ? "Hibernate" : "Sleep";
                return true;
            }

            int err = Marshal.GetLastWin32Error();
            // Fall back to Sleep (including Modern Standby S0) if Hibernate fails.
            if (wantHibernate)
            {
                Logger.Error("SetSuspendState(Hibernate) failed (Win32=" + err + "); falling back to Sleep.");
                bool sleepOk = NativeMethods.SetSuspendState(false, false, false);
                if (sleepOk)
                {
                    detail = "Sleep(Fallback)";
                    return true;
                }
                err = Marshal.GetLastWin32Error();
            }

            detail = "SetSuspendState failed (Win32=" + err + (privErr != null ? ", priv=" + privErr : "") + ")";
            return false;
        }

        private static bool TryGetActiveScheme(out Guid scheme, out string error)
        {
            scheme = Guid.Empty;
            error = null;
            IntPtr ptr;
            uint res = NativeMethods.PowerGetActiveScheme(IntPtr.Zero, out ptr);
            if (res != 0 || ptr == IntPtr.Zero)
            {
                error = "PowerGetActiveScheme failed with code " + res;
                return false;
            }

            try
            {
                scheme = (Guid)Marshal.PtrToStructure(ptr, typeof(Guid));
                return true;
            }
            finally
            {
                NativeMethods.LocalFree(ptr);
            }
        }

        private static bool TryReadAc(Guid scheme, Guid subGroup, Guid setting, out uint value, out string error)
        {
            error = null;
            uint res = NativeMethods.PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref subGroup, ref setting, out value);
            if (res != 0)
            {
                error = string.Format("PowerReadACValueIndex({0}) failed with code {1}", setting, res);
                return false;
            }
            return true;
        }

        private static bool TryWriteAc(Guid scheme, Guid subGroup, Guid setting, uint value, out string error)
        {
            error = null;
            uint res = NativeMethods.PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subGroup, ref setting, value);
            if (res != 0)
            {
                error = string.Format("PowerWriteACValueIndex({0}={1}) failed with code {2}", setting, value, res);
                return false;
            }
            return true;
        }
    }
}
