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

    internal enum BatteryKeepAwakeMode
    {
        Off = 0,
        OnceUntilScreenOn = 1,
        Always = 2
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

    internal sealed class DcPowerSettings
    {
        public uint LidActionDc { get; private set; }
        public uint VideoConLockDc { get; private set; }
        public uint VideoIdleDc { get; private set; }
        public uint StandbyIdleDc { get; private set; }
        public uint PcieAspmDc { get; private set; }
        public uint UsbSelectiveSuspendDc { get; private set; }
        public uint ConnectivityInStandbyDc { get; private set; }
        public uint WifiPowerSavingDc { get; private set; }

        public DcPowerSettings(
            uint lidActionDc,
            uint videoConLockDc,
            uint videoIdleDc,
            uint standbyIdleDc,
            uint pcieAspmDc,
            uint usbSelectiveSuspendDc,
            uint connectivityInStandbyDc,
            uint wifiPowerSavingDc)
        {
            LidActionDc = lidActionDc;
            VideoConLockDc = videoConLockDc;
            VideoIdleDc = videoIdleDc;
            StandbyIdleDc = standbyIdleDc;
            PcieAspmDc = pcieAspmDc;
            UsbSelectiveSuspendDc = usbSelectiveSuspendDc;
            ConnectivityInStandbyDc = connectivityInStandbyDc;
            WifiPowerSavingDc = wifiPowerSavingDc;
        }

        public static readonly DcPowerSettings KeepAwake = new DcPowerSettings(0, 0, 0, 0, 0, 0, 1, 0);
        public static readonly DcPowerSettings DefaultNormal = new DcPowerSettings(1, 30, 180, 180, 2, 1, 0, 2);

        public override string ToString()
        {
            return string.Format("Lid={0}, VideoConLock={1}s, VideoIdle={2}s, Standby={3}s, ASPM={4}, Usb={5}, Conn={6}, WiFi={7}",
                LidActionDc, VideoConLockDc, VideoIdleDc, StandbyIdleDc, PcieAspmDc, UsbSelectiveSuspendDc, ConnectivityInStandbyDc, WifiPowerSavingDc);
        }
    }

    internal sealed class GuardConfig
    {
        public AcPowerSettings BaselineAc { get; private set; }
        public DcPowerSettings BaselineDc { get; private set; }

        public bool AgyExitDelayEnabled { get; set; }
        public int AgyExitDelaySeconds { get; private set; }

        public UnplugLidAction UnplugAction { get; set; }
        public bool UnplugDelayEnabled { get; set; }
        public int UnplugDelaySeconds { get; private set; }

        public BatteryKeepAwakeMode BatteryMode { get; set; }
        public string ConfigPath { get; private set; }

        public GuardConfig(
            AcPowerSettings baselineAc,
            DcPowerSettings baselineDc,
            bool agyExitDelayEnabled,
            int agyExitDelaySeconds,
            UnplugLidAction unplugAction,
            bool unplugDelayEnabled,
            int unplugDelaySeconds,
            BatteryKeepAwakeMode batteryMode,
            string configPath)
        {
            BaselineAc = baselineAc;
            BaselineDc = baselineDc;
            AgyExitDelayEnabled = agyExitDelayEnabled;
            AgyExitDelaySeconds = agyExitDelaySeconds;
            UnplugAction = unplugAction;
            UnplugDelayEnabled = unplugDelayEnabled;
            UnplugDelaySeconds = unplugDelaySeconds;
            BatteryMode = batteryMode;
            ConfigPath = configPath;
        }

        public static GuardConfig Load(string path)
        {
            AcPowerSettings baselineAc = AcPowerSettings.DefaultNormal;
            DcPowerSettings baselineDc = DcPowerSettings.DefaultNormal;
            bool agyExitDelayEnabled = true;
            int agyExitDelaySec = 10;
            UnplugLidAction unplugAction = UnplugLidAction.Hibernate;
            bool unplugDelayEnabled = true;
            int unplugDelaySec = 10;
            BatteryKeepAwakeMode batteryMode = BatteryKeepAwakeMode.Off;

            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);

                    baselineAc = new AcPowerSettings(
                        ReadJsonUInt(json, "LidActionAc", baselineAc.LidActionAc),
                        ReadJsonUInt(json, "VideoConLockAc", baselineAc.VideoConLockAc),
                        ReadJsonUInt(json, "PcieAspmAc", baselineAc.PcieAspmAc),
                        ReadJsonUInt(json, "UsbSelectiveSuspendAc", baselineAc.UsbSelectiveSuspendAc));

                    baselineDc = new DcPowerSettings(
                        ReadJsonUInt(json, "LidActionDc", baselineDc.LidActionDc),
                        ReadJsonUInt(json, "VideoConLockDc", baselineDc.VideoConLockDc),
                        ReadJsonUInt(json, "VideoIdleDc", baselineDc.VideoIdleDc),
                        ReadJsonUInt(json, "StandbyIdleDc", baselineDc.StandbyIdleDc),
                        ReadJsonUInt(json, "PcieAspmDc", baselineDc.PcieAspmDc),
                        ReadJsonUInt(json, "UsbSelectiveSuspendDc", baselineDc.UsbSelectiveSuspendDc),
                        ReadJsonUInt(json, "ConnectivityInStandbyDc", baselineDc.ConnectivityInStandbyDc),
                        ReadJsonUInt(json, "WifiPowerSavingDc", baselineDc.WifiPowerSavingDc));

                    agyExitDelayEnabled = ReadJsonBool(json, "AgyExitDelayEnabled", true);
                    uint parsedAgyDelay = ReadJsonUInt(json, "AgyExitDelaySeconds", 10);
                    if (parsedAgyDelay >= 1 && parsedAgyDelay <= 120)
                    {
                        agyExitDelaySec = (int)parsedAgyDelay;
                    }

                    string actionStr = ReadJsonString(json, "UnplugLidAction", "Hibernate");
                    UnplugLidAction parsedAction;
                    if (Enum.TryParse(actionStr, true, out parsedAction))
                    {
                        unplugAction = parsedAction;
                    }

                    unplugDelayEnabled = ReadJsonBool(json, "UnplugDelayEnabled", true);
                    uint parsedUnplugDelay = ReadJsonUInt(json, "UnplugLidDelaySeconds", 10);
                    if (parsedUnplugDelay >= 1 && parsedUnplugDelay <= 120)
                    {
                        unplugDelaySec = (int)parsedUnplugDelay;
                    }

                    string batteryStr = ReadJsonString(json, "BatteryMode", "Off");
                    BatteryKeepAwakeMode parsedBattery;
                    if (Enum.TryParse(batteryStr, true, out parsedBattery))
                    {
                        batteryMode = parsedBattery;
                    }
                }
            }
            catch
            {
                // Fall back safely to defaults on malformed config.
            }

            return new GuardConfig(
                baselineAc,
                baselineDc,
                agyExitDelayEnabled,
                agyExitDelaySec,
                unplugAction,
                unplugDelayEnabled,
                unplugDelaySec,
                batteryMode,
                path);
        }

        public void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendFormat("  \"LidActionAc\": {0},\r\n", BaselineAc.LidActionAc);
            sb.AppendFormat("  \"VideoConLockAc\": {0},\r\n", BaselineAc.VideoConLockAc);
            sb.AppendFormat("  \"PcieAspmAc\": {0},\r\n", BaselineAc.PcieAspmAc);
            sb.AppendFormat("  \"UsbSelectiveSuspendAc\": {0},\r\n", BaselineAc.UsbSelectiveSuspendAc);
            sb.AppendFormat("  \"LidActionDc\": {0},\r\n", BaselineDc.LidActionDc);
            sb.AppendFormat("  \"VideoConLockDc\": {0},\r\n", BaselineDc.VideoConLockDc);
            sb.AppendFormat("  \"VideoIdleDc\": {0},\r\n", BaselineDc.VideoIdleDc);
            sb.AppendFormat("  \"StandbyIdleDc\": {0},\r\n", BaselineDc.StandbyIdleDc);
            sb.AppendFormat("  \"PcieAspmDc\": {0},\r\n", BaselineDc.PcieAspmDc);
            sb.AppendFormat("  \"UsbSelectiveSuspendDc\": {0},\r\n", BaselineDc.UsbSelectiveSuspendDc);
            sb.AppendFormat("  \"ConnectivityInStandbyDc\": {0},\r\n", BaselineDc.ConnectivityInStandbyDc);
            sb.AppendFormat("  \"WifiPowerSavingDc\": {0},\r\n", BaselineDc.WifiPowerSavingDc);
            sb.AppendFormat("  \"AgyExitDelayEnabled\": {0},\r\n", AgyExitDelayEnabled ? "true" : "false");
            sb.AppendFormat("  \"AgyExitDelaySeconds\": {0},\r\n", AgyExitDelaySeconds);
            sb.AppendFormat("  \"UnplugLidAction\": \"{0}\",\r\n", UnplugAction.ToString());
            sb.AppendFormat("  \"UnplugDelayEnabled\": {0},\r\n", UnplugDelayEnabled ? "true" : "false");
            sb.AppendFormat("  \"UnplugLidDelaySeconds\": {0},\r\n", UnplugDelaySeconds);
            sb.AppendFormat("  \"BatteryMode\": \"{0}\"\r\n", BatteryMode.ToString());
            sb.AppendLine("}");
            File.WriteAllText(ConfigPath, sb.ToString(), Encoding.UTF8);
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

        private static bool ReadJsonBool(string json, string key, bool fallback)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                return string.Equals(m.Groups[1].Value, "true", StringComparison.OrdinalIgnoreCase);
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
