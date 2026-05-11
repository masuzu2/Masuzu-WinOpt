using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks;

/// <summary>
/// <c>HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\HwSchMode</c> — Hardware-Accelerated GPU
/// Scheduling. 2 = on, 1 = off. Reduces CPU overhead per frame on supported GPUs (NVIDIA Turing+,
/// AMD RX 5000+, Intel Arc). HAGS is a hardware-AND-driver feature: writing the registry value enables
/// it on next boot ONLY IF the installed driver supports it. We expose this as info-recommend rather
/// than auto-apply because changing it without supported hardware can cause GPU reset loops.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class HwSchModeTweak : IGamingTweak
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    public const string ValueName = "HwSchMode";

    public string Id => "hw_sch_mode";
    public string Title => "Hardware-accelerated GPU scheduling (HAGS)";
    public string Description => "Reduces per-frame CPU overhead on supported GPUs. Requires reboot + supported driver.";
    public string Rationale =>
        "Offloads GPU command-buffer scheduling from the kernel-mode display miniport to the GPU itself, " +
        "removing one CPU thread of work per frame. Measurable FPS improvement in CPU-bound games on " +
        "NVIDIA Turing+ / AMD RX 5000+ / Intel Arc. WinOpt only REPORTS the status — enable manually under " +
        "Settings → Display → Graphics → Default graphics settings, so Windows can verify driver support " +
        "and roll back safely if needed.";
    public GamingCategory Category => GamingCategory.Graphics;
    public SafetyLevel Safety => SafetyLevel.Advanced;
    public bool RequiresReboot => true;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        if (v is null) return new TweakReading("(absent)", "missing", false, true);
        return v switch
        {
            2 => new TweakReading("enabled", "0x2", true, false),
            1 => new TweakReading("disabled — supported by HW but turned off", "0x1", false, false),
            _ => new TweakReading($"unknown ({v})", $"0x{v:X}", false, false),
        };
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        // Info-only: we do not auto-apply. The card will display "manual" in the UI.
        return null;
    }

    public void Apply(TweakAction action)
    {
        throw new InvalidOperationException(
            "HwSchMode must be toggled via Windows Settings → Display → Graphics → Default graphics settings " +
            "so the OS can verify driver support and reboot cleanly.");
    }
}
