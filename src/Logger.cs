using System;
using System.IO;
using System.Text;

namespace AntigravityLidGuard
{
    internal static class Logger
    {
        private static readonly object Sync = new object();
        private const long MaxBytes = 256 * 1024;
        private static readonly string _logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "guard.log");

        public static string LogPath { get { return _logPath; } }

        public static void Info(string message) { Write("INFO", message); }
        public static void Error(string message) { Write("ERROR", message); }

        private static void Write(string level, string message)
        {
            lock (Sync)
            {
                try
                {
                    if (File.Exists(_logPath))
                    {
                        FileInfo fi = new FileInfo(_logPath);
                        if (fi.Length > MaxBytes)
                        {
                            string backup = _logPath + ".old";
                            if (File.Exists(backup)) File.Delete(backup);
                            File.Move(_logPath, backup);
                        }
                    }

                    string line = string.Format("{0:yyyy-MM-dd HH:mm:ss} [{1}] {2}{3}",
                        DateTime.Now, level, message, Environment.NewLine);
                    File.AppendAllText(_logPath, line, Encoding.UTF8);
                }
                catch
                {
                    // Logging failures must never interrupt the guard daemon.
                }
            }
        }
    }
}
