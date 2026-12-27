using System;
using Microsoft.Win32;

namespace AntigravityLidGuard
{
    internal static class AutostartManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "AntigravityLidGuard";

        public static bool IsEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
            {
                if (key == null) return false;
                object val = key.GetValue(ValueName);
                return val != null && !string.IsNullOrEmpty(val.ToString());
            }
        }

        public static void SetEnabled(bool enable, string exePath)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key == null) throw new InvalidOperationException("Unable to open HKCU Run key.");
                if (enable)
                {
                    key.SetValue(ValueName, "\"" + exePath + "\"", RegistryValueKind.String);
                }
                else if (key.GetValue(ValueName) != null)
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
