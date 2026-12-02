using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;

namespace ChargingBacklight
{
    /// <summary>
    /// Wrapper around Lenovo's keyboard-backlight library ("the backlight dll"):
    /// Keyboard_Core.dll -> Keyboard_Core.KeyboardLight, which talks to the PMDRVS driver
    /// (the same path Lenovo Vantage uses for the ThinkPad keyboard light).
    ///
    /// The assembly is resolved and loaded at runtime via reflection, so a Vantage update
    /// (new folder / new version) never breaks an already built exe.
    /// </summary>
    internal static class Backlight
    {
        public const int Off = 0;
        public const int Low = 1;
        public const int High = 2;
        public const int Auto = 3;

        private const string DllFileName = "Keyboard_Core.dll";
        private const string TypeName = "Keyboard_Core.KeyboardLight";
        private const string EnumTypeName = "Keyboard_Core.KBDLIGHT_STATUS";

        private static readonly object Gate = new object();

        private static object _agent;
        private static Type _statusEnum;
        private static MethodInfo _getStatus;
        private static MethodInfo _setStatus;
        private static string _dllPath;
        private static Exception _loadError;

        public static bool IsAvailable
        {
            get { EnsureLoaded(); return _agent != null; }
        }

        public static string DllPath
        {
            get { EnsureLoaded(); return _dllPath; }
        }

        public static Exception LoadError
        {
            get { EnsureLoaded(); return _loadError; }
        }

        public static string Name(int status)
        {
            switch (status)
            {
                case Off: return "off";
                case Low: return "low";
                case High: return "high";
                case Auto: return "auto";
                default: return "unknown(" + status + ")";
            }
        }

        /// <summary>Reads the current backlight state (Off/Low/High/Auto).</summary>
        public static bool TryGetStatus(out int status)
        {
            status = -1;
            lock (Gate)
            {
                EnsureLoadedLocked();
                if (_agent == null) return false;

                try
                {
                    // A "ref" parameter is written back into the arguments array by reflection.
                    object[] args = { Enum.ToObject(_statusEnum, Off) };
                    object ok = _getStatus.Invoke(_agent, args);
                    if (!(ok is bool) || !(bool)ok) return false;

                    status = Convert.ToInt32(args[0]);
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>Sets the backlight state (Off/Low/High/Auto).</summary>
        public static bool TrySetStatus(int status)
        {
            lock (Gate)
            {
                EnsureLoadedLocked();
                if (_agent == null) return false;

                try
                {
                    object ok = _setStatus.Invoke(_agent, new[] { Enum.ToObject(_statusEnum, status) });
                    return ok is bool && (bool)ok;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// The "charger plugged in" flash:
        ///   light off   -> high for <paramref name="holdMs"/>, then off
        ///   light on    -> off for <paramref name="holdMs"/>, then back to the previous level
        /// Returns a human readable description for the log.
        /// </summary>
        public static string Flash(int holdMs)
        {
            int before;
            if (!TryGetStatus(out before) || before < Off || before > Auto)
            {
                // Could not read the state - behave like "it was off".
                before = Off;
                TrySetStatus(High);
                Thread.Sleep(holdMs);
                TrySetStatus(Off);
                return "state unknown -> high " + holdMs + "ms -> off";
            }

            if (before == Off)
            {
                TrySetStatus(High);
                Thread.Sleep(holdMs);
                TrySetStatus(Off);
                return "was off -> high (" + holdMs + "ms) -> off";
            }

            TrySetStatus(Off);
            Thread.Sleep(holdMs);
            TrySetStatus(before);
            return "was " + Name(before) + " -> off (" + holdMs + "ms) -> " + Name(before);
        }

        private static void EnsureLoaded()
        {
            if (_agent != null || _loadError != null) return;

            lock (Gate)
            {
                EnsureLoadedLocked();
            }
        }

        private static void EnsureLoadedLocked()
        {
            if (_agent != null || _loadError != null) return;

            try
            {
                string path = FindDll();
                if (path == null)
                {
                    throw new FileNotFoundException(
                        DllFileName + " not found (looked next to the exe and in the Lenovo Vantage addin folder)");
                }

                Assembly assembly = Assembly.LoadFrom(path);
                Type lightType = assembly.GetType(TypeName, true);
                _statusEnum = assembly.GetType(EnumTypeName, true);
                _getStatus = lightType.GetMethod("GetStatus", new[] { _statusEnum.MakeByRefType() });
                _setStatus = lightType.GetMethod("SetStatus", new[] { _statusEnum });
                if (_getStatus == null || _setStatus == null)
                    throw new MissingMethodException("GetStatus/SetStatus not found in " + DllFileName);

                _agent = Activator.CreateInstance(lightType);
                _dllPath = path;
            }
            catch (Exception ex)
            {
                _loadError = ex;
            }
        }

        private static string FindDll()
        {
            string local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, DllFileName);
            if (File.Exists(local)) return local;

            string root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                @"Lenovo\Vantage\Addins\ThinkKeyboardAddin");

            if (!Directory.Exists(root)) return null;

            var candidates = new List<DirectoryInfo>(new DirectoryInfo(root).GetDirectories());
            candidates.Sort(delegate(DirectoryInfo a, DirectoryInfo b) { return CompareVersions(b.Name, a.Name); });

            foreach (DirectoryInfo dir in candidates)
            {
                string path = Path.Combine(dir.FullName, DllFileName);
                if (File.Exists(path)) return path;
            }

            return null;
        }

        private static int CompareVersions(string left, string right)
        {
            Version a, b;
            bool aOk = Version.TryParse(left, out a);
            bool bOk = Version.TryParse(right, out b);

            if (aOk && bOk) return a.CompareTo(b);
            if (aOk) return 1;
            if (bOk) return -1;
            return string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
        }
    }
}
