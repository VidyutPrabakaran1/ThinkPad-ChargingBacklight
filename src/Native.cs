using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ChargingBacklight
{
    internal static class Native
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimum, IntPtr maximum);

        /// <summary>
        /// Hands idle pages back to the OS so Task Manager shows a small footprint for an
        /// otherwise idle process. Costs nothing at runtime (pages are faulted back in on use).
        /// </summary>
        public static void TrimWorkingSet()
        {
            try
            {
                SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, new IntPtr(-1), new IntPtr(-1));
            }
            catch
            {
                // Optional optimisation only.
            }
        }
    }
}
