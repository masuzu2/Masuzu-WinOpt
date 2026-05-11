using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks;

/// <summary>
/// <c>HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\TdrDelay</c> — Timeout Detection &amp; Recovery.
/// Default 2 s; if a GPU command doesn't make progress in that window, the kernel resets the GPU
/// (causing the famous "Display driver stopped responding" crash). Modern games with on-the-fly shader
/// compilation routinely hold the GPU for &gt;3 s on first launch — raising TdrDelay to 10 s prevents
/// false-positive recoveries.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class TdrDelayTweak : IGamingTweak
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    public const string ValueName = "TdrDelay";
    public const int RecommendedValue = 10;

    public string Id => "tdr_delay";
    public string Title => "GPU TDR delay";
    public string Description => "Raise GPU watchdog timeout to prevent false-positive driver resets.";
    public string Rationale =>
        "Heavy shader compilation (Unreal Engine 5, modern AAA titles) commonly stalls the GPU for 3–8 " +
        "seconds on first launch. The default 2 s watchdog triggers the recovery path, crashing the game. " +
        "10 s is the value Microsoft recommends for development workstations; it has zero downside on " +
        "stable hardware (a truly hung GPU still recovers, just later).";
    public GamingCategory Category => GamingCategory.Graphics;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => true;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(absent — kernel uses 2 s)", "missing", false, true)
            : new TweakReading($"{v} s", $"0x{v:X} ({v})", v == RecommendedValue, false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (r.IsAtRecommended) return null;
        return new TweakAction(
            TargetValueDisplay: $"{RecommendedValue} s",
            TargetValueTechnical: $"0x{RecommendedValue:X} ({RecommendedValue})",
            Reason: "Prevent false-positive GPU resets during long shader compiles.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, RecommendedValue);
    }
}
