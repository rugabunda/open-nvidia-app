using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace OpenNvidia.Core.Startup;

/// <summary>
/// Reads and toggles NVIDIA Display Container's optional <c>_nvtopps</c>
/// plugin via its documented DisableLoad switch. Disabling it is the common
/// workaround for a driver SSD-write bug, but it also removes the shared
/// memory mapping used by live RTX HDR / Dynamic Vibrance NVAPI calls.
/// Requires administrator rights to change and restarts the Display Container.
/// </summary>
public static class NvToppsPlugin
{
    public const string KeyPath =
        @"SYSTEM\CurrentControlSet\Services\NVDisplay.ContainerLocalSystem\Parameters\LocalSystem\_nvtopps";
    public const string ValueName = "DisableLoad";
    public const string ServiceName = "NVDisplay.ContainerLocalSystem";

    /// <summary>True when the plugin is disabled via DisableLoad != 0 (default absent/0 = enabled).</summary>
    public static bool IsDisabled()
    {
        try
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using RegistryKey? key = baseKey.OpenSubKey(KeyPath, writable: false);
            return IsDisabledValue(key?.GetValue(ValueName));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return false;
        }
    }

    /// <summary>Interprets the DisableLoad DWORD; absent/0 means enabled.</summary>
    public static bool IsDisabledValue(object? value)
        => value is int number && number != 0;

    /// <summary>
    /// Sets DisableLoad (1 = disabled, 0 = enabled) and restarts the NVIDIA
    /// Display Container service so the change takes effect immediately.
    /// Throws Win32Exception/Access errors when not elevated or the service fails.
    /// </summary>
    public static void SetDisabled(bool disabled)
    {
        using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        using (RegistryKey key = baseKey.CreateSubKey(KeyPath, writable: true)
            ?? throw new InvalidOperationException("Could not open the NVIDIA _nvtopps registry key."))
        {
            key.SetValue(ValueName, disabled ? 1 : 0, RegistryValueKind.DWord);
        }

        RestartDisplayContainer();
    }

    private static void RestartDisplayContainer()
    {
        IntPtr manager = OpenSCManagerW(null, null, ScManagerConnect);
        if (manager == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not open the Windows Service Control Manager.");
        try
        {
            IntPtr service = OpenServiceW(manager, ServiceName, ServiceStop | ServiceStart | ServiceQueryStatus);
            if (service == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"Could not open service {ServiceName}.");
            try
            {
                if (!QueryServiceStatus(service, out ServiceStatus status))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), $"Could not query service {ServiceName}.");

                if (status.CurrentState != ServiceStopped)
                {
                    if (!ControlService(service, ServiceControlStop, out _))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error != ErrorServiceNotActive)
                            throw new Win32Exception(error, $"Could not stop service {ServiceName}.");
                    }

                    WaitForState(service, ServiceStopped, TimeSpan.FromSeconds(15));
                }

                if (!StartServiceW(service, 0, IntPtr.Zero))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != ErrorServiceAlreadyRunning)
                        throw new Win32Exception(error, $"Could not start service {ServiceName}.");
                }

                WaitForState(service, ServiceRunning, TimeSpan.FromSeconds(15));
            }
            finally
            {
                CloseServiceHandle(service);
            }
        }
        finally
        {
            CloseServiceHandle(manager);
        }
    }

    private static void WaitForState(IntPtr service, uint expected, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (!QueryServiceStatus(service, out ServiceStatus status))
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"Could not query service {ServiceName}.");
            if (status.CurrentState == expected)
                return;
            Thread.Sleep(200);
        }

        throw new TimeoutException($"Service {ServiceName} did not reach state {expected} within {timeout.TotalSeconds:0}s.");
    }

    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceQueryStatus = 0x0004;
    private const uint ServiceStop = 0x0020;
    private const uint ServiceStart = 0x0010;
    private const uint ServiceControlStop = 1;
    private const uint ServiceStopped = 1;
    private const uint ServiceRunning = 4;
    private const int ErrorServiceNotActive = 1062;
    private const int ErrorServiceAlreadyRunning = 1056;

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public uint ServiceType;
        public uint CurrentState;
        public uint ControlsAccepted;
        public uint Win32ExitCode;
        public uint ServiceSpecificExitCode;
        public uint CheckPoint;
        public uint WaitHint;
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint access);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenServiceW(IntPtr manager, string serviceName, uint access);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool ControlService(IntPtr service, uint control, out ServiceStatus status);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatus(IntPtr service, out ServiceStatus status);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool StartServiceW(IntPtr service, uint argumentCount, IntPtr arguments);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(IntPtr handle);
}
