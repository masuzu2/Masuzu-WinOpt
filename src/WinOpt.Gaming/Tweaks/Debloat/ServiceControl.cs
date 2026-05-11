using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace WinOpt.Gaming.Tweaks.Debloat;

/// <summary>
/// Helpers for reading + writing Windows service start type via <c>sc.exe</c>. Direct registry writes
/// to <c>HKLM\SYSTEM\CurrentControlSet\Services\&lt;name&gt;\Start</c> would change the value but not
/// notify the SCM — sc.exe is the supported way that takes effect immediately. We also try to stop
/// the service after disabling so the running instance dies.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class ServiceControl
{
    /// <summary>Reads the <c>Start</c> DWORD: 2 = Auto, 3 = Manual, 4 = Disabled, 0/1 = Boot/System.</summary>
    public static int? ReadStartType(string serviceName)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        using var key = root.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}");
        var v = key?.GetValue("Start");
        return v is int i ? i : null;
    }

    /// <summary>Disables a service (set Start=4) and tries to stop it. Returns true if the registry write succeeded.</summary>
    public static bool Disable(string serviceName)
    {
        var configExit = RunSc("config", serviceName, "start=disabled");
        // Best-effort stop — some services refuse and that's fine for our purposes.
        RunSc("stop", serviceName);
        return configExit == 0 || configExit == 1060;  // 1060 = service doesn't exist (already disabled effectively)
    }

    /// <summary>Sets a service back to its typical default start type (Manual for most we touch).</summary>
    public static bool SetStartType(string serviceName, int startType)
    {
        var token = startType switch { 2 => "auto", 3 => "demand", 4 => "disabled", _ => "demand" };
        var exit = RunSc("config", serviceName, $"start={token}");
        return exit == 0;
    }

    private static int RunSc(params string[] args)
    {
        var psi = new ProcessStartInfo("sc.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi);
            if (p is null) return -1;
            p.WaitForExit(15_000);
            return p.ExitCode;
        }
        catch { return -1; }
    }
}
