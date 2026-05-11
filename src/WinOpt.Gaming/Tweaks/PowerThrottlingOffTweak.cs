using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks;

/// <summary>
/// <c>HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling\PowerThrottlingOff</c>.
/// Windows 10 1709+ introduced per-process Power Throttling — the OS marks background processes as
/// "EcoQoS" and clocks them down even on plugged-in desktops. Setting <c>PowerThrottlingOff = 1</c>
/// disables the entire mechanism system-wide.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class PowerThrottlingOffTweak : IGamingTweak
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling";
    public const string ValueName = "PowerThrottlingOff";
    public const int RecommendedValue = 1;

    public string Id => "power_throttling_off";
    public string Title => "Disable per-process power throttling";
    public string Description => "Stop Windows from EcoQoS-throttling background processes a game depends on.";
    public string Rationale =>
        "Background-process Power Throttling clocks game launchers, voice-chat clients, anti-cheat services " +
        "down to base frequency when minimized. The throttle has measurable latency cost when those " +
        "processes need to wake (input device polling, voice mixing). Disabling it costs ~2–5 W extra idle " +
        "draw on a laptop; on a desktop it's free.";
    public GamingCategory Category => GamingCategory.Power;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        if (v is null) return new TweakReading("(absent — throttling enabled)", "missing", false, true);
        bool disabled = v.Value == 1;
        return new TweakReading(disabled ? "disabled" : "enabled", $"0x{v:X}", disabled, false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (r.IsAtRecommended) return null;
        return new TweakAction(
            TargetValueDisplay: "disabled",
            TargetValueTechnical: "0x1",
            Reason: "Disable EcoQoS background throttling so game-adjacent processes (launchers, anti-cheat, " +
                    "voice chat) stay at full clock.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, RecommendedValue);
    }
}
