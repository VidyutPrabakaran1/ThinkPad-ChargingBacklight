using System.Runtime.InteropServices;

namespace ChargingBacklight
{
    /// <summary>Cheap AC/battery state query (no WMI, no COM, ~1 microsecond).</summary>
    internal static class Power
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public uint BatteryLifeTime;
            public uint BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

        public const int Battery = 0;
        public const int Ac = 1;
        public const int Unknown = -1;

        /// <summary>Returns <see cref="Ac"/>, <see cref="Battery"/> or <see cref="Unknown"/>.</summary>
        public static int AcOnline()
        {
            SYSTEM_POWER_STATUS status;
            if (!GetSystemPowerStatus(out status)) return Unknown;

            switch (status.ACLineStatus)
            {
                case 1: return Ac;
                case 0: return Battery;
                default: return Unknown;
            }
        }

        public static string Describe(int state)
        {
            switch (state)
            {
                case Ac: return "AC";
                case Battery: return "battery";
                default: return "unknown";
            }
        }
    }
}
