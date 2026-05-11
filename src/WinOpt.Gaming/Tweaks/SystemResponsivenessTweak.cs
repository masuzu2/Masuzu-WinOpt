using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks;

/// <summary>
/// <c>HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\SystemResponsiveness</c>.
/// Percentage of CPU time the kernel reserves for low-priority background work (audio/video/network).
/// Lower = more time available to the MMCSS-registered foreground task — meaning fewer audio glitches
/// + slightly better input thread responsiveness inside games. Microsoft's own "low-latency audio"
/// recommendation is to drop this from 20 → 10.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemResponsivenessTweak : IGamingTweak
{
    public const string SubKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    public const string ValueName = "SystemResponsiveness";
    public const int RecommendedValue = 10;

    public string Id => "system_responsiveness";
    public string Title => "System Responsiveness";
    public string Description => "Cap how much CPU the kernel reserves for low-priority background tasks.";
    public string Rationale =>
        "Default 20% reservation was tuned for audio playback under sustained background load. For gaming, " +
        "10% leaves more headroom for the MMCSS-scheduled game thread and reduces audio glitches under heavy " +
        "GPU load. Going below 10 can starve audio in extreme cases — stick with 10 unless you've verified.";
    public GamingCategory Category => GamingCategory.Multimedia;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(absent — kernel uses 20)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading($"{v}%", $"0x{v:X} ({v})", IsAtRecommended: v == RecommendedValue, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction(
            TargetValueDisplay: $"{RecommendedValue}%",
            TargetValueTechnical: $"0x{RecommendedValue:X} ({RecommendedValue})",
            Reason: "Reduce reservation 20 → 10 so the MMCSS Games task gets more scheduler quantum.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, RecommendedValue);
    }
}
