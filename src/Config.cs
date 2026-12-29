using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace LidGuard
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

    internal sealed class WatchTarget
    {
        public string Id { get; private set; }
        public string DisplayName { get; private set; }
        public string[] ProcessNames { get; private set; }
        public string[] CmdKeywords { get; private set; }
        public bool IsBuiltin { get; private set; }
        public bool Enabled { get; set; }

        public WatchTarget(
            string id,
            string displayName,
            string[] processNames,
            string[] cmdKeywords,
            bool isBuiltin,
            bool enabled)
        {
            Id = id;
            DisplayName = displayName;
            ProcessNames = processNames ?? new string[0];
            CmdKeywords = cmdKeywords ?? new string[0];
            IsBuiltin = isBuiltin;
            Enabled = enabled;
        }

        public static string NormalizeProcessName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string trimmed = raw.Trim().Trim('"', '\'');
            try
            {
                if (trimmed.IndexOf('\\') >= 0 || trimmed.IndexOf('/') >= 0)
                {
                    trimmed = Path.GetFileName(trimmed);
                }
            }
            catch
            {
                // Keep trimmed raw string if invalid path characters exist.
            }

            if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 4);
            }
            return trimmed.Trim();
        }

        public static WatchTarget CreateCustom(string rawName, bool enabled)
        {
            string normalized = NormalizeProcessName(rawName);
            return new WatchTarget(
                "custom:" + normalized.ToLowerInvariant(),
                normalized,
                new[] { normalized.ToLowerInvariant() },
                new string[0],
                false,
                enabled);
        }

        public static List<WatchTarget> CreateDefaultPresets()
        {
            return new List<WatchTarget>
            {
                new WatchTarget(
                    "antigravity",
                    "Antigravity",
                    new[] { "antigravity", "antigravity ide" },
                    new string[0],
                    true,
                    true),
                new WatchTarget(
                    "workbuddy",
                    "WorkBuddy",
                    new[] { "workbuddy" },
                    new string[0],
                    true,
                    false),
                new WatchTarget(
                    "opencode",
                    "OpenCode",
                    new[] { "opencode", "opencode-cli" },
                    new[] { "opencode" },
                    true,
                    false),
                new WatchTarget(
                    "claude-code",
                    "Claude Code",
                    new[] { "claude" },
                    new[] { "@anthropic-ai/claude-code", "claude-code", "claude.js", "claude.mjs", "claude.cjs" },
                    true,
                    false),
                new WatchTarget(
                    "uuremote",
                    "UU远程",
                    new[] { "gameviewer", "gameviewerserver", "uuremote" },
                    new string[0],
                    true,
                    false),
                new WatchTarget(
                    "codex",
                    "Codex",
                    new[] { "codex" },
                    new[] { "@openai/codex", "codex.js", "codex.mjs", "codex.cjs", "codex-cli" },
                    true,
                    false)
            };
        }

        public WatchTarget Clone()
        {
            string[] pn = new string[ProcessNames.Length];
            Array.Copy(ProcessNames, pn, ProcessNames.Length);
            string[] kw = new string[CmdKeywords.Length];
            Array.Copy(CmdKeywords, kw, CmdKeywords.Length);
            return new WatchTarget(Id, DisplayName, pn, kw, IsBuiltin, Enabled);
        }

        public override string ToString()
        {
            return IsBuiltin ? DisplayName : (DisplayName + " (.exe)");
        }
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
        public List<WatchTarget> Targets { get; set; }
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
            List<WatchTarget> targets,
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
            Targets = targets ?? WatchTarget.CreateDefaultPresets();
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
            List<WatchTarget> targets = WatchTarget.CreateDefaultPresets();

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

                    List<string> enabledPresets = ReadJsonStringArray(json, "EnabledPresets");
                    if (enabledPresets != null)
                    {
                        HashSet<string> enabledSet = new HashSet<string>(enabledPresets, StringComparer.OrdinalIgnoreCase);
                        foreach (WatchTarget preset in targets)
                        {
                            preset.Enabled = enabledSet.Contains(preset.Id);
                        }
                    }

                    List<WatchTarget> customTargets = ReadCustomTargets(json);
                    HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (WatchTarget t in targets) seenIds.Add(t.Id);
                    foreach (WatchTarget ct in customTargets)
                    {
                        if (!string.IsNullOrEmpty(ct.DisplayName) && seenIds.Add(ct.Id))
                        {
                            targets.Add(ct);
                        }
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
                targets,
                path);
        }

        public void Save()
        {
            List<string> enabledPresetIds = new List<string>();
            List<WatchTarget> customList = new List<WatchTarget>();
            foreach (WatchTarget t in Targets)
            {
                if (t.IsBuiltin)
                {
                    if (t.Enabled) enabledPresetIds.Add(t.Id);
                }
                else
                {
                    customList.Add(t);
                }
            }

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
            sb.AppendFormat("  \"BatteryMode\": \"{0}\",\r\n", BatteryMode.ToString());

            sb.Append("  \"EnabledPresets\": [");
            for (int i = 0; i < enabledPresetIds.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append("\"").Append(EscapeJson(enabledPresetIds[i])).Append("\"");
            }
            sb.AppendLine("],");

            sb.Append("  \"CustomTargets\": [");
            if (customList.Count > 0)
            {
                sb.AppendLine();
                for (int i = 0; i < customList.Count; i++)
                {
                    WatchTarget ct = customList[i];
                    sb.AppendFormat("    {{ \"Name\": \"{0}\", \"Enabled\": {1} }}{2}\r\n",
                        EscapeJson(ct.DisplayName),
                        ct.Enabled ? "true" : "false",
                        (i < customList.Count - 1) ? "," : "");
                }
                sb.Append("  ");
            }
            sb.AppendLine("]");
            sb.AppendLine("}");

            File.WriteAllText(ConfigPath, sb.ToString(), Encoding.UTF8);
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static string UnescapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\\\"", "\"").Replace("\\\\", "\\");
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

        private static List<string> ReadJsonStringArray(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
            if (!m.Success) return null;

            List<string> items = new List<string>();
            MatchCollection strMatches = Regex.Matches(m.Groups[1].Value, "\"((?:\\\\.|[^\"\\\\])*)\"");
            foreach (Match sm in strMatches)
            {
                items.Add(UnescapeJson(sm.Groups[1].Value));
            }
            return items;
        }

        private static List<WatchTarget> ReadCustomTargets(string json)
        {
            List<WatchTarget> list = new List<WatchTarget>();
            Match m = Regex.Match(json, "\"CustomTargets\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
            if (!m.Success) return list;

            MatchCollection objMatches = Regex.Matches(m.Groups[1].Value, "\\{(.*?)\\}", RegexOptions.Singleline);
            foreach (Match om in objMatches)
            {
                string body = om.Groups[1].Value;
                Match nm = Regex.Match(body, "\"Name\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
                if (!nm.Success) continue;
                string name = UnescapeJson(nm.Groups[1].Value);
                bool enabled = ReadJsonBool(body, "Enabled", true);
                WatchTarget ct = WatchTarget.CreateCustom(name, enabled);
                if (!string.IsNullOrEmpty(ct.DisplayName))
                {
                    list.Add(ct);
                }
            }
            return list;
        }
    }
}
