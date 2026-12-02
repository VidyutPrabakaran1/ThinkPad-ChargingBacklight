using System;
using System.Reflection;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;

namespace ChargingBacklight
{
    internal static class Program
    {
        public const string ServiceName = "ChargingBacklight";
        public const string DisplayName = "ThinkPad Charging Backlight";
        public const string Description = "Flashes the ThinkPad keyboard backlight when the charger is plugged in.";

        private static int Main(string[] args)
        {
            string command = args.Length == 0 ? "console" : args[0].TrimStart('-', '/').ToLowerInvariant();

            switch (command)
            {
                case "":
                case "console":
                    return ConsoleHost.Run();
                case "service":
                    ServiceBase.Run(new BacklightService());
                    return 0;
                case "flash":
                    return Commands.Flash();
                case "start":
                    return Commands.StartService();
                case "stop":
                    return Commands.StopService();
                case "status":
                    return Commands.Status();
                case "osd":
                    return Commands.OsdCommand(args.Length > 1 ? args[1].ToLowerInvariant() : null);
                case "install":
                    return Commands.Install();
                case "uninstall":
                    return Commands.Uninstall();
                default:
                    Commands.Help();
                    return 2;
            }
        }

        internal static bool IsElevated
        {
            get
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
        }

        internal static string ExecutablePath
        {
            get { return Assembly.GetEntryAssembly().Location; }
        }
    }

    /// <summary>Foreground mode: identical behaviour to the service, useful for testing.</summary>
    internal static class ConsoleHost
    {
        public static int Run()
        {
            Log.Echo = true;
            var engine = new Engine();
            engine.Start();

            Console.WriteLine();
            Console.WriteLine("ChargingBacklight - watching the power source (Ctrl+C to quit).");
            if (!Backlight.IsAvailable)
                Console.WriteLine("WARNING: backlight dll unavailable: " + Backlight.LoadError.Message);

            using (var quit = new ManualResetEvent(false))
            {
                Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e)
                {
                    e.Cancel = true;
                    quit.Set();
                };
                quit.WaitOne();
            }

            engine.Stop();
            return 0;
        }
    }

    internal static class Commands
    {
        public static int Flash()
        {
            Log.Echo = true;
            if (!Backlight.IsAvailable)
            {
                Log.Error("backlight dll unavailable: " + Describe(Backlight.LoadError));
                return 1;
            }

            Log.Info("dll: " + Backlight.DllPath);

            int before;
            Log.Info("state before: " + (Backlight.TryGetStatus(out before) ? Backlight.Name(before) : "unreadable"));
            Log.Info("flash: " + FlashRunner.Run(1000));

            int after;
            Log.Info("state after: " + (Backlight.TryGetStatus(out after) ? Backlight.Name(after) : "unreadable"));
            return 0;
        }

        public static int Status()
        {
            Log.Echo = true;
            Console.WriteLine("service : " + (ServiceManager.IsInstalled(Program.ServiceName) ? "installed" : "not installed"));
            Console.WriteLine("running : " + (SafeRunning() ? "yes" : "no"));
            Console.WriteLine("autostart: " + (ServiceManager.GetStartType(Program.ServiceName) == ServiceManager.StartAutomatic
                ? "delayed-auto" : "manual"));
            Console.WriteLine("power   : " + Power.Describe(Power.AcOnline()));
            Console.WriteLine("dll     : " + (Backlight.IsAvailable
                ? Backlight.DllPath
                : "NOT AVAILABLE (" + Describe(Backlight.LoadError) + ")"));

            int level;
            Console.WriteLine("light   : " + (Backlight.TryGetStatus(out level) ? Backlight.Name(level) : "unreadable"));
            Console.WriteLine("osd     : " + Osd.Describe());
            return 0;
        }

        private static bool SafeRunning()
        {
            try { return ServiceManager.IsRunning(Program.ServiceName); }
            catch { return false; }
        }

        public static int StartService()
        {
            try
            {
                ServiceManager.Start(Program.ServiceName);
                Console.WriteLine("Service started.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Start failed: " + Describe(ex));
                Console.Error.WriteLine("Run as administrator if the service ACL has not been updated by install.ps1.");
                return 1;
            }
        }

        public static int StopService()
        {
            try
            {
                ServiceManager.Stop(Program.ServiceName, 10000);
                Console.WriteLine("Service stopped.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Stop failed: " + Describe(ex));
                Console.Error.WriteLine("Run as administrator if the service ACL has not been updated by install.ps1.");
                return 1;
            }
        }

        public static int OsdCommand(string mode)
        {
            if (!Osd.IsInstalled)
            {
                Console.Error.WriteLine("Lenovo OSD service (" + Osd.ServiceName + ") is not installed on this machine.");
                return 1;
            }

            if (string.IsNullOrEmpty(mode) || mode == "status")
            {
                Console.WriteLine("osd : " + Osd.Describe());
                return 0;
            }

            if (!Program.IsElevated)
            {
                Console.Error.WriteLine("Changing the OSD needs an elevated prompt (Run as administrator).");
                return 1;
            }

            try
            {
                switch (mode)
                {
                    case "on":
                    case "enable":
                    case "1":
                        Osd.Enable();
                        Console.WriteLine("Lenovo OSD popups enabled.");
                        return 0;
                    case "off":
                    case "disable":
                    case "0":
                        Osd.Disable();
                        Console.WriteLine("Lenovo OSD popups disabled.");
                        return 0;
                    default:
                        Help();
                        return 2;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("OSD change failed: " + Describe(ex));
                return 1;
            }
        }

        public static int Install()
        {
            if (!Program.IsElevated)
            {
                Console.Error.WriteLine("Install needs an elevated prompt (Run as administrator).");
                return 1;
            }

            string exe = Program.ExecutablePath;
            Console.WriteLine("Installing " + Program.ServiceName + " from " + exe);

            try
            {
                ServiceManager.Install(Program.ServiceName, Program.DisplayName, Program.Description,
                    "\"" + exe + "\" --service");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Install failed: " + Describe(ex));
                return 1;
            }

            Console.WriteLine("Installed and started. Log: %ProgramData%\\ChargingBacklight\\service.log");
            return 0;
        }

        public static int Uninstall()
        {
            if (!Program.IsElevated)
            {
                Console.Error.WriteLine("Uninstall needs an elevated prompt (Run as administrator).");
                return 1;
            }

            try
            {
                ServiceManager.Uninstall(Program.ServiceName);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Uninstall failed: " + Describe(ex));
                return 1;
            }

            Console.WriteLine("Service removed.");
            return 0;
        }

        public static void Help()
        {
            Console.WriteLine(@"ChargingBacklight - ThinkPad keyboard backlight flash on charger plug-in

Usage: ChargingBacklight.exe [command]

  (no command), console   run in the foreground (for testing)
  service                 service entry point (used by the Windows service manager)
  flash                   one test flash right now
  start | stop            start or stop the Windows service
  status                  show service/dll/backlight/power/OSD state
  osd on | osd off        show or hide Lenovo's on-screen popups (admin to change)
  install                 register + start the Windows service (admin)
  uninstall               stop + remove the Windows service (admin)
  help                    this text");
        }

        private static string Describe(Exception ex)
        {
            return ex == null ? "n/a" : ex.GetType().Name + ": " + ex.Message;
        }
    }
}

