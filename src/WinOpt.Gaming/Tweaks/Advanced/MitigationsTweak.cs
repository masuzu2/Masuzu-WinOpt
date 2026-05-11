using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks.Advanced;

/// <summary>
/// Disables Spectre / Meltdown / MDS / L1TF kernel-level speculative-execution mitigations via the
/// <c>FeatureSettingsOverride</c> + <c>FeatureSettingsOverrideMask</c> values under
/// <c>HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management</c>. <b>Security trade-off:
/// you lose protection against side-channel attacks for ~5–30% perf gain depending on CPU generation.</b>
/// Marked <see cref="SafetyLevel.Advanced"/> — never applied by "Apply all recommended".
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MitigationsOffTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";

    public string Id => "mitigations_off";
    public string Title => "Disable CPU Mitigations (Spectre / Meltdown / MDS)";
    public string Description => "Turns off kernel speculative-execution defenses for max CPU performance.";
    public string Rationale =>
        "Modern OSes pay 5–30% CPU performance to protect against Spectre-class side-channel attacks. On a " +
        "single-user gaming machine where no untrusted code runs, the trade-off is unbalanced — you give up " +
        "real frame-rate for a vulnerability that requires arbitrary code execution to exploit. Disabling " +
        "writes FeatureSettingsOverride=3 + FeatureSettingsOverrideMask=3 which the bootloader honors.\n\n" +
        "⚠ SECURITY: do NOT apply on a machine where you run unknown executables, mods from random sources, " +
        "or browsers with extensions you don't trust. Anti-cheat may also flag it (rare, but possible).";
    public GamingCategory Category => GamingCategory.Scheduling;
    public SafetyLevel Safety => SafetyLevel.Advanced;
    public bool RequiresReboot => true;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, "FeatureSettingsOverride");
        var m = Reg.ReadDword(root, SubKey, "FeatureSettingsOverrideMask");
        bool ok = v == 3 && m == 3;
        return new TweakReading(
            ok ? "Mitigations disabled" : "Mitigations active",
            $"FSO={v?.ToString() ?? "—"} mask={m?.ToString() ?? "—"}",
            IsAtRecommended: ok,
            IsAbsent: v is null && m is null);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        // Recommend() returns null for Advanced — only applied if user explicitly clicks the tweak's Apply.
        // The "Apply all recommended" path on the Gaming page filters out Advanced, so this is safe.
        var r = Read();
        if (r.IsAtRecommended) return null;
        return new TweakAction("Mitigations disabled", "FSO=3 mask=3",
            "Recover the perf cost of Spectre/Meltdown mitigations. SECURITY TRADE-OFF — read the rationale.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, "FeatureSettingsOverride", 3);
        Reg.WriteDword(root, SubKey, "FeatureSettingsOverrideMask", 3);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, "FeatureSettingsOverride");
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, "FeatureSettingsOverrideMask");
    }
}
