using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks;

/// <summary>
/// <c>HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\NetworkThrottlingIndex</c>.
/// Throttles network packet processing to one packet per <c>NetworkThrottlingIndex × 16 ms</c>. Default 10
/// (which means 10 × 0.1 ms = ~1 ms per packet ceiling) — fine for HD playback but raises ping by 10–30 ms
/// on busy network paths. Setting to <c>0xFFFFFFFF</c> disables the throttle entirely.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class NetworkThrottlingIndexTweak : IGamingTweak
{
    public const string SubKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    public const string ValueName = "NetworkThrottlingIndex";
    public const int RecommendedValue = unchecked((int)0xFFFFFFFF);

    public string Id => "network_throttling_index";
    public string Title => "Network throttling";
    public string Description => "Disable the multimedia network packet throttle.";
    public string Rationale =>
        "Windows throttles network interrupts to leave CPU room for media playback. For online games this is " +
        "pure latency overhead — disabling it drops ping by 5–20 ms in measurable cases. Safe; pre-Vista " +
        "behaviour is the same as disabled.";
    public GamingCategory Category => GamingCategory.Network;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        if (v is null) return new TweakReading("(absent — kernel uses 10)", "missing", false, true);
        bool disabled = v.Value == unchecked((int)0xFFFFFFFF);
        return new TweakReading(
            disabled ? "disabled" : $"{v} (~{v * 0.1:0.0} ms / packet ceiling)",
            $"0x{v:X8}",
            disabled,
            false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (r.IsAtRecommended) return null;
        return new TweakAction(
            TargetValueDisplay: "disabled",
            TargetValueTechnical: "0xFFFFFFFF",
            Reason: "Remove the per-packet throttle that costs ~5–20 ms of latency for online games.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, RecommendedValue);
    }
}
