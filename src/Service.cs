using System;
using System.ServiceProcess;
using System.Threading;

namespace ChargingBacklight
{
    /// <summary>
    /// Shared engine used by both the Windows service and the console mode.
    /// It is fully event/timer driven: no busy loops, no WMI, no COM.
    /// </summary>
    internal sealed class Engine
    {
        private const int HoldMs = 1000;          // how long the flash lasts
        private const int PollMs = 1000;          // safety net in case a power broadcast is missed
        private const int MinGapMs = 2000;        // ignore AC chatter right after a flash

        private readonly object _sync = new object();

        private Timer _timer;
        private Timer _trimTimer;
        private int _lastAc;
        private int _busy;
        private long _lastFlashTicks;

        public void Start()
        {
            _lastAc = Power.AcOnline();

            if (Backlight.IsAvailable)
                Log.Info("started; dll=" + Backlight.DllPath + "; power=" + Power.Describe(_lastAc));
            else
                Log.Error("started, but backlight is unavailable: " + Describe(Backlight.LoadError) +
                          " (power=" + Power.Describe(_lastAc) + ")");

            // 1 s wake-up, purely to catch a power broadcast the SCM did not deliver.
            _timer = new Timer(OnTimer, null, PollMs, PollMs);

            // Let the JIT settle, then release the startup pages.
            _trimTimer = new Timer(OnTrim, null, 10000, Timeout.Infinite);
        }

        public void Stop()
        {
            Timer trim = Interlocked.Exchange(ref _trimTimer, null);
            if (trim != null) trim.Dispose();

            Timer timer = Interlocked.Exchange(ref _timer, null);
            if (timer != null) timer.Dispose();
            Log.Info("stopped");
        }

        /// <summary>Called from the service power handler and from the timer.</summary>
        public void CheckPower()
        {
            int ac = Power.AcOnline();
            if (ac == Power.Unknown) return;

            lock (_sync)
            {
                if (_lastAc == Power.Unknown)
                {
                    _lastAc = ac;           // first reading after start: just remember it
                    return;
                }

                if (ac == _lastAc) return;
                _lastAc = ac;
            }

            if (ac == Power.Ac) TriggerFlash();
            else Log.Info("charger unplugged");
        }

        private void OnTimer(object state)
        {
            try { CheckPower(); } catch { /* never throw out of a timer callback */ }
        }

        private void OnTrim(object state)
        {
            Timer timer = _trimTimer;
            if (timer != null) timer.Change(Timeout.Infinite, Timeout.Infinite);
            Native.TrimWorkingSet();
        }

        private void TriggerFlash()
        {
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            {
                Log.Info("charger plugged in (flash already in progress, skipped)");
                return;
            }

            long now = DateTime.UtcNow.Ticks;
            long last = Interlocked.Read(ref _lastFlashTicks);
            if (last != 0 && now - last < MinGapMs * TimeSpan.TicksPerMillisecond)
            {
                Interlocked.Exchange(ref _busy, 0);
                Log.Info("charger plugged in (debounced)");
                return;
            }

            Interlocked.Exchange(ref _lastFlashTicks, now);
            Log.Info("charger plugged in");

            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Log.Info("flash: " + FlashRunner.Run(HoldMs)); }
                catch (Exception ex) { Log.Error("flash failed: " + Describe(ex)); }
                finally
                {
                    Interlocked.Exchange(ref _busy, 0);
                    Native.TrimWorkingSet();
                }
            });
        }

        private static string Describe(Exception ex)
        {
            return ex == null ? "n/a" : ex.GetType().Name + ": " + ex.Message;
        }
    }

    internal sealed class BacklightService : ServiceBase
    {
        private readonly Engine _engine = new Engine();

        public BacklightService()
        {
            ServiceName = Program.ServiceName;
            CanStop = true;
            CanShutdown = true;
            CanHandlePowerEvent = true;
            AutoLog = false;
        }

        protected override void OnStart(string[] args)
        {
            try { _engine.Start(); }
            catch (Exception ex) { Log.Error("start failed: " + ex.Message); throw; }
        }

        protected override void OnStop()
        {
            _engine.Stop();
        }

        protected override void OnShutdown()
        {
            _engine.Stop();
            base.OnShutdown();
        }

        protected override bool OnPowerEvent(PowerBroadcastStatus powerStatus)
        {
            switch (powerStatus)
            {
                case PowerBroadcastStatus.PowerStatusChange:
                case PowerBroadcastStatus.ResumeAutomatic:
                case PowerBroadcastStatus.ResumeSuspend:
                    _engine.CheckPower();
                    break;
            }
            return true;
        }
    }
}

