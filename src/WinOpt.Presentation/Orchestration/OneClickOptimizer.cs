using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;
using WinOpt.Gaming;
using WinOpt.Gaming.Tweaks;
using WinOpt.Infrastructure.Generation;

namespace WinOpt.App.Orchestration;

/// <summary>
/// End-to-end "do everything that's safe to do" optimization pipeline. Snapshots system state,
/// optionally runs the heavy 50-round scheduler test, applies every recommended gaming registry
/// tweak, generates a Gaming-intent power plan tuned to this CPU's topology, and activates it.
/// Every modification has a documented rollback path; the entire run can be undone via <see cref="UndoAsync"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class OneClickOptimizer
{
    private readonly IHardwareAnalyzer _hardware;
    private readonly IPowerPlanService _plans;
    private readonly PlanApplicationService _planApply;
    private readonly GamingOrchestrator _gaming;
    private readonly GamingBackupService _gamingBackups;
    private readonly Win32PrioritySeparationTweak _priorityTweak;
    private readonly ILogger<OneClickOptimizer> _logger;

    public OneClickOptimizer(
        IHardwareAnalyzer hardware,
        IPowerPlanService plans,
        PlanApplicationService planApply,
        GamingOrchestrator gaming,
        GamingBackupService gamingBackups,
        Win32PrioritySeparationTweak priorityTweak,
        ILogger<OneClickOptimizer> logger)
    {
        _hardware = hardware;
        _plans = plans;
        _planApply = planApply;
        _gaming = gaming;
        _gamingBackups = gamingBackups;
        _priorityTweak = priorityTweak;
        _logger = logger;
    }

    /// <summary>
    /// Runs the full pipeline. Reports progress per-stage; safe to cancel at any point.
    /// </summary>
    public async Task<OneClickResult> RunAsync(
        OneClickOptions options,
        IProgress<OneClickProgress>? progress,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var errors = new List<string>();
        var applied = new List<string>();
        var failed = new List<OneClickTweakFailure>();
        string? gamingBackupPath = null;
        string? planBackupFolder = null;
        Guid? originalPlanId = null;
        Guid? newPlanId = null;
        string? newPlanName = null;
        int? winnerRaw = null;
        string? winnerDesc = null;
        double? winnerGainPct = null;
        bool rebootRequired = false;

        // Budgets sum to 1.0 — power plan apply takes ~2s, tweaks ~1s, hardware analyze ~1s,
        // gaming reg snapshot ~0.3s. In Deep mode the 50-round test eats ~4.6 min so it dominates.
        var budgets = options.Mode == OneClickMode.Deep
            ? new StageBudget(0.02, 0.02, 0.92, 0.02, 0.02)
            : new StageBudget(0.12, 0.08, 0.00, 0.40, 0.40);

        double cumulative = 0;

        try
        {
            // ===== STAGE 1: BACKUP GAMING REGISTRY =====
            progress?.Report(new OneClickProgress(
                OneClickStage.Backup,
                "Snapshotting current state",
                "Exporting every targeted registry location to a .reg file.",
                0.0, cumulative, sw.Elapsed));
            try
            {
                gamingBackupPath = _gaming.SnapshotAll();
                _logger.LogInformation("OneClick gaming backup → {Path}", gamingBackupPath);
            }
            catch (Exception ex)
            {
                errors.Add($"Gaming registry backup failed: {ex.Message}");
                _logger.LogError(ex, "OneClick: gaming registry snapshot failed.");
            }
            cumulative += budgets.Backup;
            progress?.Report(new OneClickProgress(
                OneClickStage.Backup,
                "Snapshot complete",
                gamingBackupPath is null ? "Backup failed — continuing without rollback safety net."
                                         : $"Saved to {Path.GetFileName(gamingBackupPath)}.",
                1.0, cumulative, sw.Elapsed));
            ct.ThrowIfCancellationRequested();

            // ===== STAGE 2: HARDWARE ANALYZE =====
            progress?.Report(new OneClickProgress(
                OneClickStage.Analyze,
                "Analyzing hardware",
                "WMI + GetLogicalProcessorInformationEx — CPU, GPU, memory, storage.",
                0.0, cumulative, sw.Elapsed));
            var profile = await _hardware.AnalyzeAsync(ct).ConfigureAwait(false);
            cumulative += budgets.Analyze;
            progress?.Report(new OneClickProgress(
                OneClickStage.Analyze,
                "Hardware analysis complete",
                $"{Trim(profile.Cpu.Name)} • {profile.Cpu.PhysicalCores}c/{profile.Cpu.LogicalProcessors}t" +
                (profile.Cpu.IsHybrid ? $" • {profile.Cpu.PerformanceCoreCount}P+{profile.Cpu.EfficiencyCoreCount}E" : ""),
                1.0, cumulative, sw.Elapsed));
            ct.ThrowIfCancellationRequested();

            // ===== STAGE 3: HEAVY 50-ROUND SCHEDULER TEST (Deep mode only) =====
            if (options.Mode == OneClickMode.Deep)
            {
                var cumStart = cumulative;
                var testProgress = new Progress<TweakTestProgress>(p =>
                {
                    var stageFrac = p.TotalSamples > 0 ? (double)p.CompletedSamples / p.TotalSamples : 0;
                    progress?.Report(new OneClickProgress(
                        OneClickStage.SchedulerTest,
                        $"Heavy scheduler test — round {p.Round}/{p.TotalRounds}",
                        p.CurrentLabel,
                        stageFrac,
                        cumStart + budgets.Test * stageFrac,
                        sw.Elapsed));
                });
                try
                {
                    var testResult = await _priorityTweak.TestAsync(TestOptions.Heavy, testProgress, ct).ConfigureAwait(false);
                    int bestRawInt = (int)testResult.BestRawValue;
                    winnerRaw = bestRawInt;
                    winnerDesc = testResult.BestValueTechnical;

                    var best = testResult.Candidates.First(c => c.IsRecommended);
                    var worst = testResult.Candidates.OrderBy(c => c.TrimmedMean).First();
                    winnerGainPct = worst.TrimmedMean > 0
                        ? (best.TrimmedMean - worst.TrimmedMean) / worst.TrimmedMean * 100
                        : 0;

                    _priorityTweak.Apply(new TweakAction(
                        TargetValueDisplay: testResult.BestValueDisplay,
                        TargetValueTechnical: $"0x{bestRawInt:X2}",
                        Reason: $"Heavy 50-round test winner — trimmed mean {best.TrimmedMean:0.##} Mops/s."));
                    applied.Add(_priorityTweak.Id);

                    _logger.LogInformation(
                        "OneClick: scheduler winner 0x{Value:X2} (+{Gain:0.0}% vs worst).",
                        bestRawInt, winnerGainPct);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    errors.Add($"Scheduler test failed: {ex.Message}");
                    _logger.LogError(ex, "OneClick: scheduler test stage failed.");
                }
                cumulative = cumStart + budgets.Test;
            }
            ct.ThrowIfCancellationRequested();

            // ===== STAGE 4: APPLY GAMING TWEAKS =====
            // Build the list: exclude Win32PrioritySep if Deep mode already applied the test winner;
            // include it (with the static 0x26 recommendation) in Quick mode.
            // Skip Advanced tweaks unless the user opted in.
            var tweaksToApply = _gaming.AllTweaks
                .Where(t => !(options.Mode == OneClickMode.Deep && t.Id == _priorityTweak.Id))
                .Where(t => options.IncludeAdvancedTweaks || t.Safety != SafetyLevel.Advanced)
                .Where(t => t.Recommend(profile) is not null)
                .ToList();

            if (tweaksToApply.Count > 0)
            {
                progress?.Report(new OneClickProgress(
                    OneClickStage.ApplyTweaks,
                    "Applying recommended tweaks",
                    $"Writing {tweaksToApply.Count} registry value(s).",
                    0.0, cumulative, sw.Elapsed));

                // We took our own snapshot in Stage 1 — don't take another one.
                var batch = _gaming.ApplyMany(profile, tweaksToApply, takeBackupFirst: false);
                foreach (var r in batch.Results)
                {
                    if (r.Success) applied.Add(r.TweakId);
                    else failed.Add(new OneClickTweakFailure(r.TweakId, r.ErrorMessage ?? "unknown error"));
                }

                rebootRequired = tweaksToApply
                    .Where(t => applied.Contains(t.Id))
                    .Any(t => t.RequiresReboot);
            }
            cumulative += budgets.Tweaks;
            progress?.Report(new OneClickProgress(
                OneClickStage.ApplyTweaks,
                "Tweaks applied",
                $"{applied.Count} applied, {failed.Count} failed.",
                1.0, cumulative, sw.Elapsed));
            ct.ThrowIfCancellationRequested();

            // ===== STAGE 5: POWER PLAN =====
            progress?.Report(new OneClickProgress(
                OneClickStage.PowerPlan,
                "Generating + activating power plan",
                "Creating a Gaming-intent plan tuned to this CPU's topology.",
                0.0, cumulative, sw.Elapsed));
            try
            {
                // Remember the previously-active plan for undo.
                originalPlanId = await _plans.GetActiveAsync(ct).ConfigureAwait(false);

                var planResult = await _planApply.GenerateAndApplyAsync(
                    ProfileIntent.Gaming,
                    profile,
                    new GenerationOptions(
                        IncludeAdvancedSafetyLevel: options.IncludeAdvancedTweaks,
                        TargetBatterySide: profile.IsLaptop),
                    activate: true,
                    ct).ConfigureAwait(false);

                planBackupFolder = planResult.BackupFolder;
                if (planResult.NewPlanId != Guid.Empty)
                {
                    newPlanId = planResult.NewPlanId;
                    newPlanName = planResult.Generated.Name;
                }
                if (!planResult.Success)
                {
                    foreach (var e in planResult.Errors) errors.Add($"Power plan: {e}");
                }
            }
            catch (Exception ex)
            {
                errors.Add($"Power plan apply failed: {ex.Message}");
                _logger.LogError(ex, "OneClick: power plan stage failed.");
            }
            cumulative += budgets.PowerPlan;

            // ===== DONE =====
            sw.Stop();
            progress?.Report(new OneClickProgress(
                OneClickStage.Done,
                errors.Count == 0 && failed.Count == 0
                    ? "Optimization complete."
                    : "Optimization complete with warnings.",
                $"Applied {applied.Count} tweak(s) in {sw.Elapsed:mm\\:ss}.",
                1.0, 1.0, sw.Elapsed));
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            _logger.LogInformation("OneClick run cancelled after {Elapsed}.", sw.Elapsed);
            errors.Add("Cancelled by user.");
        }

        return new OneClickResult(
            Success: errors.Count == 0 && failed.Count == 0,
            Mode: options.Mode,
            GamingBackupPath: gamingBackupPath,
            PowerPlanBackupFolder: planBackupFolder,
            AppliedTweakIds: applied,
            FailedTweaks: failed,
            PrioritySeparationWinnerRaw: winnerRaw,
            PrioritySeparationWinnerDescription: winnerDesc,
            PrioritySeparationGainPct: winnerGainPct,
            OriginalActivePlanId: originalPlanId,
            NewPlanId: newPlanId,
            NewPlanName: newPlanName,
            RebootRequired: rebootRequired,
            TotalDuration: sw.Elapsed,
            Errors: errors);
    }

    /// <summary>
    /// Rolls back a completed <see cref="RunAsync"/> result: re-activates the previously-active power plan,
    /// deletes the generated plan, and re-imports the gaming .reg backup.
    /// </summary>
    public async Task<OneClickUndoResult> UndoAsync(OneClickResult result, CancellationToken ct)
    {
        var errors = new List<string>();
        bool gamingRestored = false;
        bool planRestored = false;
        bool generatedPlanDeleted = false;

        // 1) Re-activate the previously active scheme (before we delete the new one).
        if (result.OriginalActivePlanId.HasValue)
        {
            try
            {
                await _plans.SetActiveAsync(result.OriginalActivePlanId.Value, ct).ConfigureAwait(false);
                planRestored = true;
                _logger.LogInformation("OneClick undo: re-activated original plan {Id}.", result.OriginalActivePlanId.Value);
            }
            catch (Exception ex)
            {
                errors.Add($"Re-activate original plan: {ex.Message}");
                _logger.LogError(ex, "OneClick undo: re-activate failed.");
            }
        }

        // 2) Delete the generated plan (only safe AFTER another plan is active).
        if (result.NewPlanId.HasValue && planRestored)
        {
            try
            {
                await _plans.DeleteAsync(result.NewPlanId.Value, ct).ConfigureAwait(false);
                generatedPlanDeleted = true;
            }
            catch (Exception ex)
            {
                errors.Add($"Delete generated plan: {ex.Message}");
                _logger.LogError(ex, "OneClick undo: delete generated plan failed.");
            }
        }

        // 3) Restore gaming registry from the .reg snapshot.
        if (!string.IsNullOrEmpty(result.GamingBackupPath) && File.Exists(result.GamingBackupPath))
        {
            try
            {
                _gamingBackups.Restore(result.GamingBackupPath);
                gamingRestored = true;
                _logger.LogInformation("OneClick undo: gaming registry restored from {Path}.", result.GamingBackupPath);
            }
            catch (Exception ex)
            {
                errors.Add($"Gaming registry restore: {ex.Message}");
                _logger.LogError(ex, "OneClick undo: gaming registry restore failed.");
            }
        }

        return new OneClickUndoResult(
            Success: errors.Count == 0,
            GamingRegistryRestored: gamingRestored,
            PowerPlanRestored: planRestored,
            GeneratedPlanDeleted: generatedPlanDeleted,
            Errors: errors);
    }

    private static string Trim(string s) => s.Length > 48 ? s[..45] + "…" : s;

    private readonly record struct StageBudget(double Backup, double Analyze, double Test, double Tweaks, double PowerPlan);
}

// ===== Public API records =====

public enum OneClickMode
{
    /// <summary>~30 seconds. Applies recommended tweaks + Gaming power plan. Win32PrioritySeparation uses Windows-default 0x26.</summary>
    Quick,
    /// <summary>~4–5 minutes. Adds the heavy 50-round Win32PrioritySeparation test so the winner is empirical for THIS CPU.</summary>
    Deep,
}

public enum OneClickStage
{
    Backup,
    Analyze,
    SchedulerTest,
    ApplyTweaks,
    PowerPlan,
    Done,
}

public sealed record OneClickOptions(
    OneClickMode Mode,
    bool IncludeAdvancedTweaks);

public sealed record OneClickProgress(
    OneClickStage Stage,
    string StageTitle,
    string StageDetail,
    double StageFraction,
    double OverallFraction,
    TimeSpan Elapsed);

public sealed record OneClickTweakFailure(string TweakId, string Error);

public sealed record OneClickResult(
    bool Success,
    OneClickMode Mode,
    string? GamingBackupPath,
    string? PowerPlanBackupFolder,
    IReadOnlyList<string> AppliedTweakIds,
    IReadOnlyList<OneClickTweakFailure> FailedTweaks,
    int? PrioritySeparationWinnerRaw,
    string? PrioritySeparationWinnerDescription,
    double? PrioritySeparationGainPct,
    Guid? OriginalActivePlanId,
    Guid? NewPlanId,
    string? NewPlanName,
    bool RebootRequired,
    TimeSpan TotalDuration,
    IReadOnlyList<string> Errors);

public sealed record OneClickUndoResult(
    bool Success,
    bool GamingRegistryRestored,
    bool PowerPlanRestored,
    bool GeneratedPlanDeleted,
    IReadOnlyList<string> Errors);
