using System;
using System.Diagnostics;
using System.Threading;

namespace ChargingBacklight
{
    /// <summary>
    /// Lenovo's on-screen popups. The service TPHKLOAD ("Lenovo Hotkey Client Loader") starts
    /// tposd.exe inside the user session and paints every hotkey popup, including the keyboard
    /// backlight one. There is no per-feature switch (MLCGSupport / Enable have no effect), so
    /// the only way to silence the backlight popup is to stop the OSD host.
    ///
    /// The Fn keys themselves are handled by the EC/HID layer, so brightness, volume, etc. keep
    /// working - only the popups are gone.
    /// </summary>
    internal static class Osd
    {
        public const string ServiceName = "TPHKLOAD";

        public static bool IsInstalled
        {
            get { return ServiceManager.GetStartType(ServiceName) != 0; }
        }

        public static bool IsEnabled
        {
            get { return ServiceManager.GetStartType(ServiceName) == ServiceManager.StartAutomatic; }
        }

        public static bool IsRunning
        {
            get
            {
                try { return ServiceManager.IsRunning(ServiceName); }
                catch { return false; }
            }
        }

        public static string Describe()
        {
            if (!IsInstalled) return "not installed";
            return (IsEnabled ? "enabled" : "disabled") + ", " + (IsRunning ? "running" : "stopped");
        }

        public static void Enable()
        {
            ServiceManager.SetStartType(ServiceName, ServiceManager.StartAutomatic);
            ServiceManager.Start(ServiceName);
        }

        public static void Disable()
        {
            if (IsRunning) ServiceManager.Stop(ServiceName, 10000);
            ServiceManager.SetStartType(ServiceName, ServiceManager.StartManual);
        }

        /// <summary>
        /// Stops the OSD host for a moment. Returns true when it was running and has to be
        /// brought back with <see cref="Resume"/>.
        /// </summary>
        public static bool Suspend()
        {
            try
            {
                if (!IsRunning) return false;

                // Order matters: stop the host first so it cannot restart the renderer.
                ServiceManager.Stop(ServiceName, 5000);
                KillRenderers();
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("OSD suspend failed: " + ex.Message);
                return false;
            }
        }

        public static void Resume()
        {
            try { ServiceManager.Start(ServiceName); }
            catch (Exception ex) { Log.Error("OSD resume failed: " + ex.Message); }
        }

        /// <summary>tposd.exe actually draws the popup and keeps watching the light on its own.</summary>
        private static void KillRenderers()
        {
            Process[] renderers;
            try { renderers = Process.GetProcessesByName("tposd"); }
            catch (Exception ex)
            {
                Log.Error("OSD renderer enumeration failed: " + ex.Message);
                return;
            }

            foreach (Process renderer in renderers)
            {
                try
                {
                    renderer.Kill();
                    renderer.WaitForExit(2000);
                }
                catch (Exception ex)
                {
                    Log.Error("OSD renderer kill failed: " + ex.Message);
                }
                finally
                {
                    renderer.Dispose();
                }
            }
        }
    }
}
