using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;

namespace LidGuard
{
    internal static class ProcessMonitor
    {
        private static readonly string[] ScriptRuntimeNames = { "node", "bun", "python", "pythonw" };

        private static readonly HashSet<string> PickerIgnoredProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "lidguard",
            "antigravitylidguard",
            "idle",
            "system",
            "registry",
            "smss",
            "csrss",
            "wininit",
            "services",
            "lsass",
            "svchost",
            "fontdrvhost",
            "dwm",
            "conhost",
            "sihost",
            "taskhostw",
            "runtimebroker",
            "dllhost",
            "searchindexer",
            "searchhost",
            "startmenuexperiencehost",
            "shellexperiencehost",
            "textinputhost",
            "ctfmon",
            "audiodg",
            "spoolsv",
            "wmiprvse",
            "memory compression"
        };

        /// <summary>
        /// Evaluates enabled watch targets against a single process snapshot.
        /// Uses O(1) process-name matching first, and falls back to targeted WMI command-line
        /// inspection only for enabled CLI presets when node/bun/python is running.
        /// </summary>
        public static List<string> FindRunningTargets(IList<WatchTarget> targets)
        {
            List<string> matched = new List<string>();
            if (targets == null || targets.Count == 0) return matched;

            HashSet<string> runningNames = SnapshotRunningProcessNames();
            return MatchTargets(targets, runningNames, QueryScriptRuntimeCommandLines);
        }

        /// <summary>
        /// Pure matching logic separated for deterministic self-tests.
        /// </summary>
        public static List<string> MatchTargets(
            IList<WatchTarget> targets,
            HashSet<string> runningProcessNames,
            Func<List<string>> scriptCommandLinesProvider)
        {
            List<string> matched = new List<string>();
            if (targets == null || runningProcessNames == null) return matched;

            List<WatchTarget> pendingCmdTargets = null;

            for (int i = 0; i < targets.Count; i++)
            {
                WatchTarget target = targets[i];
                if (target == null || !target.Enabled) continue;

                bool hit = false;
                for (int j = 0; j < target.ProcessNames.Length; j++)
                {
                    if (runningProcessNames.Contains(target.ProcessNames[j]))
                    {
                        hit = true;
                        break;
                    }
                }

                if (hit)
                {
                    matched.Add(target.DisplayName);
                }
                else if (target.CmdKeywords != null && target.CmdKeywords.Length > 0)
                {
                    if (pendingCmdTargets == null) pendingCmdTargets = new List<WatchTarget>();
                    pendingCmdTargets.Add(target);
                }
            }

            if (pendingCmdTargets != null && pendingCmdTargets.Count > 0 && HasAnyScriptRuntime(runningProcessNames))
            {
                List<string> cmdLines = scriptCommandLinesProvider != null ? scriptCommandLinesProvider() : null;
                if (cmdLines != null && cmdLines.Count > 0)
                {
                    for (int i = 0; i < pendingCmdTargets.Count; i++)
                    {
                        WatchTarget target = pendingCmdTargets[i];
                        if (MatchesAnyCommandLine(cmdLines, target.CmdKeywords))
                        {
                            matched.Add(target.DisplayName);
                        }
                    }
                }
            }

            return matched;
        }

        public static List<string> ListSelectableRunningProcesses()
        {
            HashSet<string> names = SnapshotRunningProcessNames();
            List<string> result = new List<string>();
            foreach (string name in names)
            {
                if (!string.IsNullOrWhiteSpace(name) && !PickerIgnoredProcesses.Contains(name))
                {
                    result.Add(name);
                }
            }
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        private static HashSet<string> SnapshotRunningProcessNames()
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Process[] procs = Process.GetProcesses();
            try
            {
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        string name = procs[i].ProcessName;
                        if (!string.IsNullOrEmpty(name))
                        {
                            names.Add(name);
                        }
                    }
                    catch
                    {
                        // Process exited mid-snapshot.
                    }
                }
            }
            finally
            {
                for (int i = 0; i < procs.Length; i++)
                {
                    procs[i].Dispose();
                }
            }
            return names;
        }

        private static bool HasAnyScriptRuntime(HashSet<string> runningNames)
        {
            for (int i = 0; i < ScriptRuntimeNames.Length; i++)
            {
                if (runningNames.Contains(ScriptRuntimeNames[i])) return true;
            }
            return false;
        }

        private static List<string> QueryScriptRuntimeCommandLines()
        {
            List<string> results = new List<string>();
            try
            {
                const string query =
                    "SELECT CommandLine FROM Win32_Process WHERE Name = 'node.exe' OR Name = 'bun.exe' OR Name = 'python.exe' OR Name = 'pythonw.exe'";
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query))
                using (ManagementObjectCollection collection = searcher.Get())
                {
                    foreach (ManagementBaseObject obj in collection)
                    {
                        using (obj)
                        {
                            object val = obj["CommandLine"];
                            if (val != null)
                            {
                                string cmd = val.ToString();
                                if (!string.IsNullOrWhiteSpace(cmd))
                                {
                                    results.Add(cmd);
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // WMI may be briefly unavailable during shutdown/resume; fail gracefully.
            }
            return results;
        }

        private static bool MatchesAnyCommandLine(List<string> cmdLines, string[] keywords)
        {
            for (int i = 0; i < cmdLines.Count; i++)
            {
                string cmd = cmdLines[i];
                for (int k = 0; k < keywords.Length; k++)
                {
                    if (cmd.IndexOf(keywords[k], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
