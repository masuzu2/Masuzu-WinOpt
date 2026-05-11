using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks;

/// <summary>
/// <c>HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\DisablePagingExecutive</c>.
/// Default 0 (kernel-mode pageable code MAY be paged out to disk if memory pressure rises). Setting 1
/// locks the kernel image + drivers into RAM. Costs ~50–200 MB of resident memory; payoff is the
/// elimination of "hitching" caused by kernel/driver page faults during gameplay.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DisablePagingExecutiveTweak : IGamingTweak
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
    public const string ValueName = "DisablePagingExecutive";
    public const int RecommendedValue = 1;

    public string Id => "disable_paging_executive";
    public string Title => "Keep kernel in RAM";
    public string Description => "Stop the kernel's pageable code from being paged out to disk.";
    public string Rationale =>
        "Kernel + driver code is pageable by default. Under memory pressure, parts get swapped to pagefile " +
        "— causing micro-stutters when the game subsequently triggers a kernel call. Locking the kernel " +
        "image into RAM costs ~50–200 MB; recommended only if you have 8 GB+ free.";
    public GamingCategory Category => GamingCategory.Memory;
    public SafetyLevel Safety => SafetyLevel.Moderate;
    public bool RequiresReboot => true;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        if (v is null) return new TweakReading("(absent — pageable)", "missing", false, true);
        return new TweakReading(v == 1 ? "locked in RAM" : "pageable", $"0x{v:X}", v == RecommendedValue, false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        // Only recommend on 8+ GB systems. Below that, locking the kernel can starve user code.
        const ulong MinRamBytes = 8UL * 1024 * 1024 * 1024;
        if (hardware.Memory.TotalBytes < MinRamBytes) return null;

        var r = Read();
        if (r.IsAtRecommended) return null;
        return new TweakAction(
            TargetValueDisplay: "locked in RAM",
            TargetValueTechnical: "0x1",
            Reason: $"You have {hardware.Memory.TotalBytes / (1024d * 1024 * 1024):0.#} GB RAM — locking the " +
                    "kernel image eliminates page-fault stutter during gameplay.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, RecommendedValue);
    }
}
