using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming;

/// <summary>
/// Coordinates the full gaming-optimization workflow: read all tweaks, ask each for a recommendation,
/// snapshot the targeted registry locations to a .reg backup, then apply selected actions.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class GamingOrchestrator
{
    private readonly IReadOnlyList<IGamingTweak> _tweaks;
    private readonly GamingBackupService _backups;
    private readonly ILogger<GamingOrchestrator> _logger;

    public GamingOrchestrator(
        IEnumerable<IGamingTweak> tweaks,
        GamingBackupService backups,
        ILogger<GamingOrchestrator> logger)
    {
        _tweaks = tweaks.OrderBy(t => t.Category.Order()).ThenBy(t => t.Title).ToList();
        _backups = backups;
        _logger = logger;
    }

    public IReadOnlyList<IGamingTweak> AllTweaks => _tweaks;

    /// <summary>Takes a fresh backup of all registry locations any tweak touches.</summary>
    public string SnapshotAll()
    {
        var targets = new List<RegistryTarget>();
        foreach (var t in _tweaks) targets.AddRange(TargetsFor(t));
        return _backups.Snapshot(targets);
    }

    public ApplyResult Apply(IGamingTweak tweak, TweakAction action, bool takeBackupFirst)
    {
        string? backupPath = null;
        if (takeBackupFirst) backupPath = _backups.Snapshot(TargetsFor(tweak));

        try
        {
            tweak.Apply(action);
            _logger.LogInformation("Applied tweak {Id} ({Title}).", tweak.Id, tweak.Title);
            return new ApplyResult(tweak.Id, Success: true, ErrorMessage: null, BackupPath: backupPath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Tweak {Id} apply failed.", tweak.Id);
            return new ApplyResult(tweak.Id, Success: false, ErrorMessage: ex.Message, BackupPath: backupPath);
        }
    }

    public BatchApplyResult ApplyMany(
        HardwareProfile hardware,
        IReadOnlyList<IGamingTweak> tweaks,
        bool takeBackupFirst)
    {
        string? backupPath = null;
        if (takeBackupFirst)
        {
            var targets = new List<RegistryTarget>();
            foreach (var t in tweaks) targets.AddRange(TargetsFor(t));
            backupPath = _backups.Snapshot(targets);
        }

        var results = new List<ApplyResult>(tweaks.Count);
        foreach (var t in tweaks)
        {
            var rec = t.Recommend(hardware);
            if (rec is null)
            {
                results.Add(new ApplyResult(t.Id, Success: true, ErrorMessage: "already optimal", BackupPath: backupPath));
                continue;
            }
            try
            {
                t.Apply(rec);
                results.Add(new ApplyResult(t.Id, Success: true, ErrorMessage: null, BackupPath: backupPath));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Batch apply failed for {Id}.", t.Id);
                results.Add(new ApplyResult(t.Id, Success: false, ErrorMessage: ex.Message, BackupPath: backupPath));
            }
        }
        return new BatchApplyResult(backupPath, results);
    }

    /// <summary>Maps a tweak to the registry value(s) it owns — declared here so backups stay accurate.</summary>
    private static IEnumerable<RegistryTarget> TargetsFor(IGamingTweak t)
    {
        // New-style tweaks (Debloat, PerGame) declare their own targets — those wins over the static switch.
        if (t is IExtensibleTargetTweak ext) return ext.GetTargets();
        return TargetsForLegacy(t);
    }

    private static IEnumerable<RegistryTarget> TargetsForLegacy(IGamingTweak t) => t.Id switch
    {
        "win32_priority_separation" => new[]
        {
            new RegistryTarget(RegistryHive.LocalMachine,
                global::WinOpt.Gaming.Tweaks.Win32PrioritySeparationTweak.SubKey,
                global::WinOpt.Gaming.Tweaks.Win32PrioritySeparationTweak.ValueName),
        },
        "system_responsiveness" => new[]
        {
            new RegistryTarget(RegistryHive.LocalMachine,
                global::WinOpt.Gaming.Tweaks.SystemResponsivenessTweak.SubKey,
                global::WinOpt.Gaming.Tweaks.SystemResponsivenessTweak.ValueName),
        },
        "network_throttling_index" => new[]
        {
            new RegistryTarget(RegistryHive.LocalMachine,
                global::WinOpt.Gaming.Tweaks.NetworkThrottlingIndexTweak.SubKey,
                global::WinOpt.Gaming.Tweaks.NetworkThrottlingIndexTweak.ValueName),
        },
        "games_task_profile" => new[]
        {
            new RegistryTarget(RegistryHive.LocalMachine, global::WinOpt.Gaming.Tweaks.GamesTaskProfileTweak.SubKey, "GPU Priority"),
            new RegistryTarget(RegistryHive.LocalMachine, global::WinOpt.Gaming.Tweaks.GamesTaskProfileTweak.SubKey, "Priority"),
            new RegistryTarget(RegistryHive.LocalMachine, global::WinOpt.Gaming.Tweaks.GamesTaskProfileTweak.SubKey, "Scheduling Category"),
            new RegistryTarget(RegistryHive.LocalMachine, global::WinOpt.Gaming.Tweaks.GamesTaskProfileTweak.SubKey, "SFIO Priority"),
        },
        "power_throttling_off" => new[]
        {
            new RegistryTarget(RegistryHive.LocalMachine,
                global::WinOpt.Gaming.Tweaks.PowerThrottlingOffTweak.SubKey,
                global::WinOpt.Gaming.Tweaks.PowerThrottlingOffTweak.ValueName),
        },
        "tdr_delay" => new[]
        {
            new RegistryTarget(RegistryHive.LocalMachine,
                global::WinOpt.Gaming.Tweaks.TdrDelayTweak.SubKey,
                global::WinOpt.Gaming.Tweaks.TdrDelayTweak.ValueName),
        },
        "disable_paging_executive" => new[]
        {
            new RegistryTarget(RegistryHive.LocalMachine,
                global::WinOpt.Gaming.Tweaks.DisablePagingExecutiveTweak.SubKey,
                global::WinOpt.Gaming.Tweaks.DisablePagingExecutiveTweak.ValueName),
        },
        "mouse_acceleration" => new[]
        {
            new RegistryTarget(RegistryHive.CurrentUser, global::WinOpt.Gaming.Tweaks.MouseAccelerationTweak.SubKey, "MouseSpeed"),
            new RegistryTarget(RegistryHive.CurrentUser, global::WinOpt.Gaming.Tweaks.MouseAccelerationTweak.SubKey, "MouseThreshold1"),
            new RegistryTarget(RegistryHive.CurrentUser, global::WinOpt.Gaming.Tweaks.MouseAccelerationTweak.SubKey, "MouseThreshold2"),
        },
        "game_dvr_off" => new[]
        {
            new RegistryTarget(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled"),
            new RegistryTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR"),
        },
        "hw_sch_mode" => new[]
        {
            new RegistryTarget(RegistryHive.LocalMachine,
                global::WinOpt.Gaming.Tweaks.HwSchModeTweak.SubKey,
                global::WinOpt.Gaming.Tweaks.HwSchModeTweak.ValueName),
        },
        _ => Array.Empty<RegistryTarget>(),
    };
}

public sealed record ApplyResult(string TweakId, bool Success, string? ErrorMessage, string? BackupPath);

public sealed record BatchApplyResult(string? BackupPath, IReadOnlyList<ApplyResult> Results)
{
    public int SucceededCount => Results.Count(r => r.Success);
    public int FailedCount    => Results.Count(r => !r.Success);
}
