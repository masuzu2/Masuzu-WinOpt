using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks.Filesystem;

/// <summary>
/// <c>HKLM\SYSTEM\CurrentControlSet\Control\FileSystem\NtfsDisableLastAccessUpdate</c> = 1 stops NTFS
/// from writing a timestamp every time a file is read. Removes a ton of small writes during game asset
/// streaming + reduces SSD wear.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class NtfsDisableLastAccessTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Control\FileSystem";
    public const string ValueName = "NtfsDisableLastAccessUpdate";

    public string Id => "ntfs_no_last_access";
    public string Title => "NTFS — Disable Last-Access Timestamp";
    public string Description => "Stops NTFS writing a metadata timestamp every time any file is read.";
    public string Rationale =>
        "By default NTFS updates Last-Accessed every read, which under heavy game-asset streaming generates " +
        "tens of MB of small metadata writes per minute. Disabling reduces SSD wear + eliminates that I/O. " +
        "Some forensic / backup tools rely on Last-Accessed — unusual on a gaming PC.";
    public GamingCategory Category => GamingCategory.Cleanup;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => true;

    // 0x80000001 = "User-Managed, Disabled" — Windows 10+ canonical disabled value.
    private const int RecommendedValue = unchecked((int)0x80000001);

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(default — updates on read)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading(
                v switch
                {
                    unchecked((int)0x80000001) => "User-managed Disabled",
                    1 => "Disabled",
                    unchecked((int)0x80000000) => "User-managed Enabled",
                    0 => "Enabled (default)",
                    _ => $"0x{v:X}",
                },
                $"0x{v:X}",
                IsAtRecommended: v == RecommendedValue || v == 1,
                IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction("User-managed Disabled", "0x80000001", "Stop NTFS Last-Access timestamp writes.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, RecommendedValue);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, ValueName);
    }
}

/// <summary>
/// <c>HKLM\SYSTEM\CurrentControlSet\Control\FileSystem\NtfsDisable8dot3NameCreation</c> = 1 stops NTFS
/// generating legacy 8.3 short filenames for every new file. Removes a small per-create overhead
/// + tiny security improvement (8.3 names leak path info in some old Windows APIs).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class Ntfs8dot3DisableTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Control\FileSystem";
    public const string ValueName = "NtfsDisable8dot3NameCreation";

    public string Id => "ntfs_no_8dot3";
    public string Title => "NTFS — Disable 8.3 Short Names";
    public string Description => "Stops NTFS creating MS-DOS-style short filenames for every new file.";
    public string Rationale =>
        "Used by 16-bit and very old 32-bit apps. Game installers don't need them. Disabling removes a small " +
        "but real per-file-create overhead (~5% on file-heavy installs) and removes an info-leak vector.";
    public GamingCategory Category => GamingCategory.Cleanup;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => true;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(default — 8.3 names created)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading(v == 1 ? "Disabled" : "Enabled", $"{v}", IsAtRecommended: v == 1, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction("Disabled", "1", "Stop generating MS-DOS short names.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, 1);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, ValueName);
    }
}

/// <summary>
/// <c>HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\StorageSense\AllowStorageSenseGlobal</c> = 0
/// disables Storage Sense, the automatic cleanup task that wakes up periodically to scan + delete
/// temp files. Prevents background I/O surprises during gaming sessions.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class StorageSenseOffTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\StorageSense";
    public const string ValueName = "AllowStorageSenseGlobal";

    public string Id => "storage_sense_off";
    public string Title => "Disable Storage Sense";
    public string Description => "Stops Windows from running automatic disk-cleanup scans in the background.";
    public string Rationale =>
        "Storage Sense scans every drive periodically for stale temp files, downloads, and Recycle Bin items. " +
        "On a 4 TB SSD with many game installs the scan can chew CPU + I/O for minutes — exactly the surprise " +
        "you don't want mid-match. Disable + run Disk Cleanup manually when you actually need it.";
    public GamingCategory Category => GamingCategory.Cleanup;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(default — Storage Sense enabled)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading(v == 0 ? "Disabled" : "Enabled", $"{v}", IsAtRecommended: v == 0, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction("Disabled", "0", "Stop background disk-cleanup scans.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, 0);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, ValueName);
    }
}
