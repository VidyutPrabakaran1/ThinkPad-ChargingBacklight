using System;
using System.Diagnostics;

namespace ChargingBacklight
{
    /// <summary>
    /// One flash with the Lenovo OSD muted around it: the OSD host is stopped just before the
    /// light changes and started again right after, so the popup never gets a chance to appear
    /// while every other moment keeps its normal overlays.
    /// </summary>
    internal static class FlashRunner
    {
        public static string Run(int holdMs)
        {
            bool muted = Osd.Suspend();
            var watch = Stopwatch.StartNew();
            try
            {
                return Backlight.Flash(holdMs);
            }
            finally
            {
                if (muted)
                {
                    Osd.Resume();
                    Log.Info("osd muted for " + watch.ElapsedMilliseconds + "ms");
                }
            }
        }
    }
}
