using System;
using System.IO;

namespace ChargingBacklight
{
    /// <summary>Very small, allocation-light file logger. Failures are swallowed on purpose.</summary>
    internal static class Log
    {
        private static readonly object Gate = new object();
        private static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ChargingBacklight");
        private static readonly string FilePath = Path.Combine(Dir, "service.log");
        private const long MaxLogBytes = 64 * 1024;

        /// <summary>Mirror lines to the console (used by the console/test modes).</summary>
        public static bool Echo { get; set; }

        public static void Info(string message) { Write("INFO", message); }

        public static void Error(string message) { Write("ERR ", message); }

        private static void Write(string level, string message)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + level + "  " + message;
            if (Echo) Console.WriteLine(line);

            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Dir);
                    var info = new FileInfo(FilePath);
                    if (info.Exists && info.Length > MaxLogBytes)
                    {
                        try { File.Delete(FilePath); } catch { /* keep going, append anyway */ }
                    }
                    File.AppendAllText(FilePath, line + Environment.NewLine);
                }
            }
            catch
            {
                // Logging must never take the service down.
            }
        }
    }
}
