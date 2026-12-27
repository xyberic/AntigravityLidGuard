using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace AntigravityLidGuard
{
    internal enum UnplugLidAction
    {
        Off = 0,
        Sleep = 1,
        Hibernate = 2
    }

    internal sealed class AcPowerSettings
    {
        public uint LidActionAc { get; private set; }
        public uint VideoConLockAc { get; private set; }
        public uint PcieAspmAc { get; private set; }
        public uint UsbSelectiveSuspendAc { get; private set; }

        public AcPowerSettings(uint lidActionAc, uint videoConLockAc, uint pcieAspmAc, uint usbSelectiveSuspendAc)
        {
            LidActionAc = lidActionAc;
            VideoConLockAc = videoConLockAc;
            PcieAspmAc = pcieAspmAc;
            UsbSelectiveSuspendAc = usbSelectiveSuspendAc;
        }

        public static readonly AcPowerSettings KeepAwake = new AcPowerSettings(0, 0, 0, 0);
        public static readonly AcPowerSettings DefaultNormal = new AcPowerSettings(1, 30, 2, 1);

        public override string ToString()
        {
            return string.Format("Lid={0}, VideoConLock={1}s, ASPM={2}, UsbSuspend={3}",
                LidActionAc, VideoConLockAc, PcieAspmAc, UsbSelectiveSuspendAc);
        }
    }

    internal sealed class GuardConfig
    {
        public AcPowerSettings BaselineAc { get; private set; }
        public UnplugLidAction UnplugAction { get; set; }
        public int UnplugDelaySeconds { get; private set; }
        public string ConfigPath { get; private set; }

        public GuardConfig(AcPowerSettings baselineAc, UnplugLidAction unplugAction, int unplugDelaySeconds, string configPath)
        {
            BaselineAc = baselineAc;
            UnplugAction = unplugAction;
            UnplugDelaySeconds = unplugDelaySeconds;
            ConfigPath = configPath;
        }

        public static GuardConfig Load(string path)
        {
            AcPowerSettings baseline = AcPowerSettings.DefaultNormal;
            UnplugLidAction action = UnplugLidAction.Hibernate;
            int delaySec = 10;

            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    uint lid = ReadJsonUInt(json, "LidActionAc", baseline.LidActionAc);
                    uint lockTimeout = ReadJsonUInt(json, "VideoConLockAc", baseline.VideoConLockAc);
                    uint aspm = ReadJsonUInt(json, "PcieAspmAc", baseline.PcieAspmAc);
                    uint usb = ReadJsonUInt(json, "UsbSelectiveSuspendAc", baseline.UsbSelectiveSuspendAc);
                    baseline = new AcPowerSettings(lid, lockTimeout, aspm, usb);

                    string actionStr = ReadJsonString(json, "UnplugLidAction", "Hibernate");
                    UnplugLidAction parsedAction;
                    if (Enum.TryParse(actionStr, true, out parsedAction))
                    {
                        action = parsedAction;
                    }

                    uint parsedDelay = ReadJsonUInt(json, "UnplugLidDelaySeconds", 10);
                    if (parsedDelay >= 3 && parsedDelay <= 120)
                    {
                        delaySec = (int)parsedDelay;
                    }
                }
            }
            catch
            {
                // Fall back safely to defaults on malformed config.
            }

            return new GuardConfig(baseline, action, delaySec, path);
        }

        public void Save()
        {
            string json = string.Format(
                "{{\r\n  \"LidActionAc\": {0},\r\n  \"VideoConLockAc\": {1},\r\n  \"PcieAspmAc\": {2},\r\n  \"UsbSelectiveSuspendAc\": {3},\r\n  \"UnplugLidAction\": \"{4}\",\r\n  \"UnplugLidDelaySeconds\": {5}\r\n}}\r\n",
                BaselineAc.LidActionAc,
                BaselineAc.VideoConLockAc,
                BaselineAc.PcieAspmAc,
                BaselineAc.UsbSelectiveSuspendAc,
                UnplugAction.ToString(),
                UnplugDelaySeconds);
            File.WriteAllText(ConfigPath, json, Encoding.UTF8);
        }

        private static uint ReadJsonUInt(string json, string key, uint fallback)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(\\d+)");
            uint parsed;
            if (m.Success && uint.TryParse(m.Groups[1].Value, out parsed))
            {
                return parsed;
            }
            return fallback;
        }

        private static string ReadJsonString(string json, string key, string fallback)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"([^\"]+)\"");
            return m.Success ? m.Groups[1].Value : fallback;
        }
    }
}
