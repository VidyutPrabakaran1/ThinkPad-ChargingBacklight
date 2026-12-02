using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace ChargingBacklight
{
    /// <summary>
    /// Minimal Windows service installer built on the SCM API (no sc.exe, no InstallUtil),
    /// so paths containing spaces are handled correctly.
    /// </summary>
    internal static class ServiceManager
    {
        private const uint SC_MANAGER_CONNECT = 0x0001;
        private const uint SC_MANAGER_CREATE_SERVICE = 0x0002;
        private const uint SERVICE_QUERY_STATUS = 0x0004;
        private const uint SERVICE_START = 0x0010;
        private const uint SERVICE_STOP = 0x0020;
        private const uint SERVICE_CHANGE_CONFIG = 0x0002;
        private const uint SERVICE_NO_CHANGE = 0xFFFFFFFF;
        private const uint DELETE = 0x00010000;
        private const uint SERVICE_ALL_ACCESS = 0xF01FF;
        public const uint StartAutomatic = 0x00000002;
        public const uint StartManual = 0x00000003;

        private const uint SERVICE_WIN32_OWN_PROCESS = 0x00000010;
        private const uint SERVICE_AUTO_START = 0x00000002;
        private const uint SERVICE_ERROR_NORMAL = 0x00000001;

        private const uint SERVICE_CONFIG_DESCRIPTION = 1;
        private const uint SERVICE_CONFIG_FAILURE_ACTIONS = 2;
        private const uint SERVICE_CONFIG_DELAYED_AUTO_START_INFO = 3;

        private const uint SERVICE_CONTROL_STOP = 0x00000001;
        private const uint SERVICE_STOPPED = 0x00000001;
        private const uint SERVICE_START_PENDING = 0x00000002;
        private const uint SERVICE_RUNNING = 0x00000004;
        private const uint SC_ACTION_RESTART = 1;

        private const int ERROR_SERVICE_ALREADY_RUNNING = 1056;
        private const int ERROR_SERVICE_NOT_ACTIVE = 1060;
        private const int ERROR_SERVICE_CANNOT_ACCEPT_CTRL = 1061;
        private const int ERROR_SERVICE_DOES_NOT_EXIST = 1060;
        private const int ERROR_SERVICE_MARKED_FOR_DELETE = 1072;

        [StructLayout(LayoutKind.Sequential)]
        private struct SERVICE_STATUS
        {
            public uint dwServiceType;
            public uint dwCurrentState;
            public uint dwControlsAccepted;
            public uint dwWin32ExitCode;
            public uint dwServiceSpecificExitCode;
            public uint dwCheckPoint;
            public uint dwWaitHint;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SERVICE_DESCRIPTION
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string lpDescription;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SERVICE_DELAYED_AUTO_START_INFO
        {
            public int fDelayedAutostart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SC_ACTION
        {
            public uint Type;
            public uint Delay;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SERVICE_FAILURE_ACTIONS
        {
            public uint dwResetPeriod;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpRebootMsg;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpCommand;
            public uint cActions;
            public IntPtr lpsaActions;
        }

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenSCManager(string machineName, string databaseName, uint access);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateService(IntPtr scManager, string serviceName, string displayName,
            uint access, uint serviceType, uint startType, uint errorControl, string binaryPathName,
            string loadOrderGroup, IntPtr tagId, string dependencies, string account, string password);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenService(IntPtr scManager, string serviceName, uint access);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ChangeServiceConfig(IntPtr service, uint serviceType, uint startType,
            uint errorControl, string binaryPathName, string loadOrderGroup, IntPtr tagId, string dependencies,
            string account, string password, string displayName);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ChangeServiceConfig2(IntPtr service, uint infoLevel, IntPtr info);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool StartService(IntPtr service, int numArgs, IntPtr args);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ControlService(IntPtr service, uint control, ref SERVICE_STATUS status);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryServiceStatus(IntPtr service, ref SERVICE_STATUS status);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteService(IntPtr service);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseServiceHandle(IntPtr handle);

        public static bool IsInstalled(string name)
        {
            IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
            if (scm == IntPtr.Zero) return false;

            try
            {
                IntPtr service = OpenService(scm, name, SERVICE_QUERY_STATUS);
                if (service == IntPtr.Zero) return false;

                CloseServiceHandle(service);
                return true;
            }
            finally
            {
                CloseServiceHandle(scm);
            }
        }

        /// <summary>Reads the SCM start type (2 = auto, 3 = manual, 4 = disabled); 0 if unknown.</summary>
        public static uint GetStartType(string name)
        {
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name))
            {
                if (key == null) return 0;
                return (uint)Convert.ToInt32(key.GetValue("Start", 3));
            }
        }

        public static void SetStartType(string name, uint startType)
        {
            using (var scope = new ServiceScope(name, SERVICE_CHANGE_CONFIG))
            {
                if (!ChangeServiceConfig(scope.Handle, SERVICE_NO_CHANGE, startType, SERVICE_NO_CHANGE,
                        null, null, IntPtr.Zero, null, null, null, null))
                    throw Fail("ChangeServiceConfig(" + name + ")");
            }
        }

        public static bool IsRunning(string name)
        {
            using (var scope = new ServiceScope(name, SERVICE_QUERY_STATUS))
            {
                var status = new SERVICE_STATUS();
                if (!QueryServiceStatus(scope.Handle, ref status)) throw Fail("QueryServiceStatus(" + name + ")");
                return status.dwCurrentState == SERVICE_RUNNING;
            }
        }

        public static void Start(string name)
        {
            using (var scope = new ServiceScope(name, SERVICE_START | SERVICE_QUERY_STATUS))
            {
                if (!StartService(scope.Handle, 0, IntPtr.Zero))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != ERROR_SERVICE_ALREADY_RUNNING)
                        throw new Win32Exception(error, "StartService(" + name + ")");
                }
            }
        }

        public static void Stop(string name, int timeoutMs)
        {
            using (var scope = new ServiceScope(name, SERVICE_STOP | SERVICE_QUERY_STATUS))
            {
                var status = new SERVICE_STATUS();
                if (!ControlService(scope.Handle, SERVICE_CONTROL_STOP, ref status))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == ERROR_SERVICE_NOT_ACTIVE) return;
                    throw new Win32Exception(error, "ControlService(" + name + ")");
                }

                int waited = 0;
                while (status.dwCurrentState != SERVICE_STOPPED && waited < timeoutMs)
                {
                    Thread.Sleep(100);
                    waited += 100;
                    if (!QueryServiceStatus(scope.Handle, ref status)) break;
                }
            }
        }

        private sealed class ServiceScope : IDisposable
        {
            private IntPtr _manager;
            private IntPtr _service;

            public ServiceScope(string name, uint access)
            {
                _manager = OpenSCManager(null, null, SC_MANAGER_CONNECT);
                if (_manager == IntPtr.Zero) throw Fail("OpenSCManager");

                _service = OpenService(_manager, name, access);
                if (_service == IntPtr.Zero)
                {
                    int error = Marshal.GetLastWin32Error();
                    Dispose();
                    throw new Win32Exception(error, "OpenService(" + name + ")");
                }
            }

            public IntPtr Handle { get { return _service; } }

            public void Dispose()
            {
                if (_service != IntPtr.Zero)
                {
                    CloseServiceHandle(_service);
                    _service = IntPtr.Zero;
                }
                if (_manager != IntPtr.Zero)
                {
                    CloseServiceHandle(_manager);
                    _manager = IntPtr.Zero;
                }
            }
        }

        public static void Install(string name, string displayName, string description, string binaryPath)
        {
            IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CREATE_SERVICE | SC_MANAGER_CONNECT);
            if (scm == IntPtr.Zero) throw Fail("OpenSCManager");

            try
            {
                IntPtr service = OpenService(scm, name, SERVICE_ALL_ACCESS);

                if (service == IntPtr.Zero)
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != ERROR_SERVICE_DOES_NOT_EXIST)
                        throw new Win32Exception(error, "OpenService");

                    service = CreateService(scm, name, displayName, SERVICE_ALL_ACCESS,
                        SERVICE_WIN32_OWN_PROCESS, SERVICE_AUTO_START, SERVICE_ERROR_NORMAL, binaryPath,
                        null, IntPtr.Zero, null, null, null);
                    if (service == IntPtr.Zero) throw Fail("CreateService");
                }
                else
                {
                    // Already present (reinstall/upgrade): point it at the current exe.
                    if (!ChangeServiceConfig(service, SERVICE_WIN32_OWN_PROCESS, SERVICE_AUTO_START,
                            SERVICE_ERROR_NORMAL, binaryPath, null, IntPtr.Zero, null, null, null, displayName))
                        throw Fail("ChangeServiceConfig");
                }

                try
                {
                    SetDescription(service, description);
                    SetDelayedAutoStart(service);
                    SetRestartOnFailure(service);

                    if (!StartService(service, 0, IntPtr.Zero))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error != ERROR_SERVICE_ALREADY_RUNNING)
                            throw new Win32Exception(error, "StartService");
                    }
                }
                finally
                {
                    CloseServiceHandle(service);
                }
            }
            finally
            {
                CloseServiceHandle(scm);
            }
        }

        public static void Uninstall(string name)
        {
            IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
            if (scm == IntPtr.Zero) throw Fail("OpenSCManager");

            try
            {
                IntPtr service = OpenService(scm, name, DELETE | SERVICE_STOP | SERVICE_QUERY_STATUS);
                if (service == IntPtr.Zero)
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == ERROR_SERVICE_DOES_NOT_EXIST)
                        throw new InvalidOperationException("Service is not installed.");
                    if (error == ERROR_SERVICE_MARKED_FOR_DELETE)
                        throw new InvalidOperationException(
                            "Service is already marked for deletion. Stop it, wait a moment and retry.");
                    throw new Win32Exception(error, "OpenService");
                }

                try
                {
                    // A running service keeps its exe locked, and DeleteService only marks a
                    // running service for deletion. Stop it first and wait for the process.
                    var status = new SERVICE_STATUS();
                    if (!ControlService(service, SERVICE_CONTROL_STOP, ref status))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error != ERROR_SERVICE_NOT_ACTIVE && error != ERROR_SERVICE_CANNOT_ACCEPT_CTRL)
                            throw new Win32Exception(error, "ControlService(" + name + ")");
                    }

                    int waited = 0;
                    while (waited < 15000)
                    {
                        if (!QueryServiceStatus(service, ref status)) break;
                        if (status.dwCurrentState == SERVICE_STOPPED) break;
                        Thread.Sleep(100);
                        waited += 100;
                    }

                    if (!DeleteService(service)) throw Fail("DeleteService");

                    // Give the SCM a moment to release the service and the exe.
                    for (int i = 0; i < 100; i++)
                    {
                        if (!IsInstalled(name)) break;
                        Thread.Sleep(100);
                    }
                }
                finally
                {
                    CloseServiceHandle(service);
                }
            }
            finally
            {
                CloseServiceHandle(scm);
            }
        }

        private static void SetDescription(IntPtr service, string description)
        {
            var info = new SERVICE_DESCRIPTION { lpDescription = description };
            SetConfig2(service, SERVICE_CONFIG_DESCRIPTION, info);
        }

        private static void SetDelayedAutoStart(IntPtr service)
        {
            var info = new SERVICE_DELAYED_AUTO_START_INFO { fDelayedAutostart = 1 };
            SetConfig2(service, SERVICE_CONFIG_DELAYED_AUTO_START_INFO, info);
        }

        private static void SetRestartOnFailure(IntPtr service)
        {
            var actions = new[]
            {
                new SC_ACTION { Type = SC_ACTION_RESTART, Delay = 2000 },
                new SC_ACTION { Type = SC_ACTION_RESTART, Delay = 5000 },
                new SC_ACTION { Type = SC_ACTION_RESTART, Delay = 10000 }
            };

            int size = Marshal.SizeOf(typeof(SC_ACTION));
            IntPtr array = Marshal.AllocHGlobal(size * actions.Length);
            try
            {
                for (int i = 0; i < actions.Length; i++)
                    Marshal.StructureToPtr(actions[i], new IntPtr(array.ToInt64() + i * size), false);

                var info = new SERVICE_FAILURE_ACTIONS
                {
                    dwResetPeriod = 86400,
                    lpRebootMsg = null,
                    lpCommand = null,
                    cActions = (uint)actions.Length,
                    lpsaActions = array
                };

                SetConfig2(service, SERVICE_CONFIG_FAILURE_ACTIONS, info);
            }
            finally
            {
                Marshal.FreeHGlobal(array);
            }
        }

        private static void SetConfig2(IntPtr service, uint level, object info)
        {
            IntPtr buffer = Marshal.AllocHGlobal(Marshal.SizeOf(info));
            try
            {
                Marshal.StructureToPtr(info, buffer, false);
                if (!ChangeServiceConfig2(service, level, buffer))
                {
                    int error = Marshal.GetLastWin32Error();
                    Log.Error("ChangeServiceConfig2(" + level + ") failed: " + new Win32Exception(error).Message);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static Win32Exception Fail(string call)
        {
            return new Win32Exception(Marshal.GetLastWin32Error(), call + " failed");
        }
    }
}
