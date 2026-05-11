using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks.Graphics;

/// <summary>
/// <c>HKLM\SOFTWARE\Microsoft\Windows\Dwm\OverlayTestMode</c> = 5 disables Multi-Plane Overlay support
/// in DWM. MPO causes hard-to-diagnose flicker / black-frame stutter on dual-monitor + HDR setups
/// (especially with mixed refresh rates). Disabling = lose a tiny CPU saving for far more stable presentation.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MultiPlaneOverlayDisableTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SOFTWARE\Microsoft\Windows\Dwm";
    public const string ValueName = "OverlayTestMode";

    public string Id => "mpo_disable";
    public string Title => "Disable Multi-Plane Overlay (MPO)";
    public string Description => "Stops DWM from using hardware overlay planes for window composition. Fixes flicker / black-frame stutter.";
    public string Rationale =>
        "MPO lets DWM ask the display engine to merge windows in hardware instead of compositing on the GPU. " +
        "Saves a tiny amount of CPU/GPU but is buggy on mixed-refresh-rate + HDR multi-monitor setups: causes " +
        "intermittent flickering, black frames, and weirdly-sized overlays. OverlayTestMode=5 disables MPO entirely.";
    public GamingCategory Category => GamingCategory.Graphics;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => true;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(default — MPO enabled)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading(v == 5 ? "MPO disabled" : $"Mode {v}", $"{v}", IsAtRecommended: v == 5, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction("MPO disabled", "5", "Disable hardware overlay planes — fixes flicker / black-frame issues.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, 5);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, ValueName);
    }
}

/// <summary>
/// <c>HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\HwSchMode</c> toggle. 2 = HAGS on, 1 = off.
/// HAGS reduces CPU overhead by letting the GPU schedule its own queues — recommended ON for modern
/// NVIDIA Pascal+ / AMD RDNA+ GPUs with a recent driver.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class HwSchModeToggleTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    public const string ValueName = "HwSchMode";

    public string Id => "hw_sch_mode_toggle";
    public string Title => "Hardware-Accelerated GPU Scheduling (HAGS) → On";
    public string Description => "Lets the GPU schedule its own work queues — reduces driver CPU overhead.";
    public string Rationale =>
        "Without HAGS, the OS scheduler queues GPU commands and the driver does the heavy translation on the CPU. " +
        "HAGS hands queue ownership to the GPU's hardware scheduler — fewer kernel transitions, lower CPU usage, " +
        "and meaningfully better frametimes on CPU-bound games. Works on NVIDIA Turing+ / AMD RDNA1+ with current drivers.";
    public GamingCategory Category => GamingCategory.Graphics;
    public SafetyLevel Safety => SafetyLevel.Moderate;
    public bool RequiresReboot => true;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(default — driver decides)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading(v == 2 ? "HAGS on" : v == 1 ? "HAGS off" : $"Mode {v}", $"{v}",
                               IsAtRecommended: v == 2, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction("HAGS on", "2", "Hardware-Accelerated GPU Scheduling reduces driver CPU overhead.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, 2);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, ValueName);
    }
}

/// <summary>
/// Extends the MMCSS Games task profile with additional values for absolute-best scheduler treatment.
/// Adds <c>Latency Sensitive=True</c>, <c>BackgroundOnly=False</c>, <c>Clock Rate=10000</c>, <c>Affinity=0</c>.
/// Companion to <c>GamesTaskProfileTweak</c> (which sets GPU Priority + Priority + Scheduling Category + SFIO).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class GamesTaskExtendedTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";

    public string Id => "games_task_extended";
    public string Title => "MMCSS Games Task — Extended Values";
    public string Description => "Latency-sensitive + 10 kHz clock + affinity-unconstrained MMCSS profile.";
    public string Rationale =>
        "Sets the extra MMCSS Games-profile values that the base tweak doesn't cover: Latency Sensitive marks " +
        "the thread as low-latency for the kernel timer service; Clock Rate=10000 forces a 100 µs scheduler tick " +
        "while a games-tagged thread is running; Affinity=0 (no mask) lets the thread float to whichever core " +
        "is currently fastest (P-cores on hybrid CPUs).";
    public GamingCategory Category => GamingCategory.Scheduling;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        using var key = root.OpenSubKey(SubKey);
        var ls = key?.GetValue("Latency Sensitive") as string;
        var bg = key?.GetValue("BackgroundOnly") as string;
        var clk = key?.GetValue("Clock Rate") is int i ? (int?)i : null;
        var aff = key?.GetValue("Affinity") is int a ? (int?)a : null;
        bool ok = ls == "True" && bg == "False" && clk == 10000 && aff == 0;
        return new TweakReading(
            ok ? "All four values set" : "Partial / default",
            $"ls={ls ?? "—"} bg={bg ?? "—"} clk={clk?.ToString() ?? "—"} aff={aff?.ToString() ?? "—"}",
            IsAtRecommended: ok,
            IsAbsent: ls is null && bg is null && clk is null && aff is null);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (r.IsAtRecommended) return null;
        return new TweakAction("All four values set",
            "Latency Sensitive=True, BackgroundOnly=False, Clock Rate=10000, Affinity=0",
            "Maximally tune the MMCSS Games profile.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        using var key = root.CreateSubKey(SubKey, writable: true)!;
        key.SetValue("Latency Sensitive", "True", RegistryValueKind.String);
        key.SetValue("BackgroundOnly", "False", RegistryValueKind.String);
        key.SetValue("Clock Rate", 10000, RegistryValueKind.DWord);
        key.SetValue("Affinity", 0, RegistryValueKind.DWord);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, "Latency Sensitive");
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, "BackgroundOnly");
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, "Clock Rate");
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, "Affinity");
    }
}
