using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks;

/// <summary>
/// Disables the Xbox Game DVR background capture daemon. Even when the user never opens the Game Bar,
/// the DVR service runs in the background and hooks DXGI present calls — measurable FPS impact on some
/// titles, and on lower-end systems the background encode can spike disk write rates. We do NOT disable
/// the Game Bar itself (it's tied to Auto-HDR + per-app full-screen optimizations).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class GameBarDvrTweak : IGamingTweak
{
    public string Id => "game_dvr_off";
    public string Title => "Disable Game DVR background capture";
    public string Description => "Stop the Xbox Game Bar's background recorder. Keeps the bar itself usable.";
    public string Rationale =>
        "GameDVR's background-record hook inserts itself into the DirectX present chain, measurably costing " +
        "1–4% FPS in CPU-bound titles. We disable only the capture daemon (HKCU + HKLM policy), not the " +
        "Game Bar UI or Auto-HDR.";
    public GamingCategory Category => GamingCategory.Cleanup;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        var hkcuVal = Reg.ReadDword(hkcu, @"System\GameConfigStore", "GameDVR_Enabled");

        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var policyVal = Reg.ReadDword(hklm, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR");

        var hkcuOff   = hkcuVal == 0;
        var policyOff = policyVal == 0;
        var allOff    = hkcuOff && policyOff;

        return new TweakReading(
            CurrentValueDisplay: allOff ? "disabled" : $"GameDVR_Enabled={hkcuVal?.ToString() ?? "absent"}, policy={policyVal?.ToString() ?? "absent"}",
            CurrentValueTechnical: $"HKCU\\System\\GameConfigStore\\GameDVR_Enabled={hkcuVal?.ToString() ?? "absent"}\nHKLM policy AllowGameDVR={policyVal?.ToString() ?? "absent"}",
            IsAtRecommended: allOff,
            IsAbsent: hkcuVal is null && policyVal is null);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (r.IsAtRecommended) return null;
        return new TweakAction(
            TargetValueDisplay: "disabled (both HKCU + HKLM policy)",
            TargetValueTechnical: "GameDVR_Enabled=0\nAllowGameDVR=0",
            Reason: "Disable the background DVR capture daemon while keeping the Game Bar UI available.");
    }

    public void Apply(TweakAction action)
    {
        using var hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        Reg.WriteDword(hkcu, @"System\GameConfigStore", "GameDVR_Enabled", 0);

        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(hklm, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0);
    }
}
