using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;
using WinOpt.Core.Tuning;
using WinOpt.Gaming;
using WinOpt.Gaming.Tweaks;
using WinOpt.Infrastructure.Generation;

namespace WinOpt.App.Orchestration;

/// <summary>
/// "Push this PC as hard as it'll go" pipeline. Takes ~12–15 minutes. Does everything the Deep boost
/// does PLUS empirical sweeps of System Responsiveness, Processor Boost Mode, and Minimum Processor
/// State — each candidate value benchmarked on this specific CPU under contention. Always includes
/// Advanced tweaks (TdrDelay + DisablePagingExecutive on ≥8 GB RAM); requires one reboot at the end.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MaximumOptimizer
{
    private readonly IHardwareAnalyzer _hardware;
    private readonly IPowerPlanService _plans;
    private readonly PlanApplicationService _planApply;
    private readonly GamingOrchestrator _gaming;
    private readonly GamingBackupService _gamingBackups;
    private readonly Win32PrioritySeparationTweak _priorityTweak;
    private readonly AutoTuneEngine _engine;
    private readonly IReadOnlyList<ITunable> _tunables;
    private readonly ILogger<MaximumOptimizer> _logger;

    public MaximumOptimizer(
        IHardwareAnalyzer hardware,
        IPowerPlanService plans,
        PlanApplicationService planApply,
        GamingOrchestrator gaming,
        GamingBackupService gamingBackups,
        Win32PrioritySeparationTweak priorityTweak,
        AutoTuneEngine engine,
        IEnumerable<ITunable> tunables,
        ILogger<MaximumOptimizer> logger)
    {
        _hardware = hardware;
        _plans = plans;
        _planApply = planApply;
        _gaming = gaming;
        _gamingBackups = gamingBackups;
        _priorityTweak = priorityTweak;
        _engine = engine;
        _tunables = tunables.ToList();
        _logger = logger;
    }

    public async Task<MaximumResult> RunAsync(
        IProgress<MaximumProgress>? progress,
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
        IReadOnlyList<TunableSweepResult>? tunableResults = null;
        bool rebootRequired = false;

        // Approx budget by stage (sum = 1.0). Numbers tuned for the actual time each stage takes
        // on a hybrid 16-thread CPU.
        const double BudgetBackup    = 0.01;
        const double BudgetAnalyze   = 0.01;
        const double BudgetPlan      = 0.03;
        const double BudgetScheduler = 0.30;
        const double BudgetAutoTune  = 0.60;
        const double BudgetTweaks    = 0.04;

        double cumulative = 0;

        try
        {
            // ===== STAGE 1: BACKUP =====
            Report(progress, 1, "Snapshotting current state",
                "Exporting every targeted registry location to a .reg file.",
                cumulative, sw, null);
            try
            {
                gamingBackupPath = _gaming.SnapshotAll();
                _logger.LogInformation("Maximum: gaming backup → {Path}", gamingBackupPath);
            }
            catch (Exception ex)
            {
                errors.Add($"Gaming registry backup failed: {ex.Message}");
                _logger.LogError(ex, "Maximum: gaming backup failed.");
            }
            cumulative += BudgetBackup;
            ct.ThrowIfCancellationRequested();

            // ===== STAGE 2: HARDWARE =====
            Report(progress, 2, "Analyzing hardware",
                "WMI + GetLogicalProcessorInformationEx — CPU, GPU, memory, hybrid detection.",
                cumulative, sw, null);
            var profile = await _hardware.AnalyzeAsync(ct).ConfigureAwait(false);
            cumulative += BudgetAnalyze;
            ct.ThrowIfCancellationRequested();

            // ===== STAGE 3: GENERATE BASELINE PLAN + ACTIVATE =====
            Report(progress, 3, "Generating baseline Gaming power plan",
                "Creating an adaptive Gaming-intent plan tuned to this CPU topology, then activating it as the baseline for tuning.",
                cumulative, sw, null);
            try
            {
                originalPlanId = await _plans.GetActiveAsync(ct).ConfigureAwait(false);
                var planResult = await _planApply.GenerateAndApplyAsync(
                    ProfileIntent.Gaming,
                    profile,
                    new GenerationOptions(IncludeAdvancedSafetyLevel: true, TargetBatterySide: profile.IsLaptop),
                    activate: true,
                    ct).ConfigureAwait(false);

                planBackupFolder = planResult.BackupFolder;
                if (planResult.NewPlanId != Guid.Empty)
                {
                    newPlanId = planResult.NewPlanId;
                    newPlanName = planResult.Generated.Name;
                }
                if (!planResult.Success)
                    foreach (var e in planResult.Errors) errors.Add($"Plan generate: {e}");
            }
            catch (Exception ex)
            {
                errors.Add($"Generate baseline plan: {ex.Message}");
                _logger.LogError(ex, "Maximum: baseline plan generation failed.");
            }
            cumulative += BudgetPlan;
            ct.ThrowIfCancellationRequested();

            // ===== STAGE 4: SCHEDULER 50-ROUND TEST =====
            var schedStart = cumulative;
            try
            {
                var schedProgress = new Progress<TweakTestProgress>(p =>
                {
                    var stageFrac = p.TotalSamples > 0 ? (double)p.CompletedSamples / p.TotalSamples : 0;
                    Report(progress, 4,
                        $"Scheduler test — round {p.Round}/{p.TotalRounds}",
                        p.CurrentLabel,
                        schedStart + BudgetScheduler * stageFrac, sw, null);
                });

                var schedResult = await _priorityTweak.TestAsync(TestOptions.Heavy, schedProgress, ct)
                    .ConfigureAwait(false);

                int bestRawInt = (int)schedResult.BestRawValue;
                winnerRaw = bestRawInt;
                winnerDesc = schedResult.BestValueTechnical;

                var best = schedResult.Candidates.First(c => c.IsRecommended);
                var worst = schedResult.Candidates.OrderBy(c => c.TrimmedMean).First();
                winnerGainPct = worst.TrimmedMean > 0
                    ? (best.TrimmedMean - worst.TrimmedMean) / worst.TrimmedMean * 100
                    : 0;

                _priorityTweak.Apply(new TweakAction(
                    TargetValueDisplay: schedResult.BestValueDisplay,
                    TargetValueTechnical: $"0x{bestRawInt:X2}",
                    Reason: $"Heavy 50-round test winner — trimmed mean {best.TrimmedMean:0.##} Mops/s."));
                applied.Add(_priorityTweak.Id);
                _logger.LogInformation("Maximum: scheduler winner 0x{Value:X2} (+{Gain:0.0}%).", bestRawInt, winnerGainPct);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                errors.Add($"Scheduler test: {ex.Message}");
                _logger.LogError(ex, "Maximum: scheduler test failed.");
            }
            cumulative = schedStart + BudgetScheduler;
            ct.ThrowIfCancellationRequested();

            // ===== STAGE 5: AUTOTUNE SWEEPS =====
            var atStart = cumulative;
            try
            {
                var atProgress = new Progress<AutoTuneProgress>(p =>
                {
                    Report(progress, 5,
                        $"Auto-tune {p.TunableIndex + 1}/{p.TotalTunables} · {p.TunableTitle}",
                        $"Round {p.Round}/{p.TotalRounds} — testing {p.CandidateLabel}",
                        atStart + BudgetAutoTune * p.OverallFraction,
                        sw, p);
                });

                tunableResults = await _engine.RunAsync(
                    _tunables, profile, AutoTuneOptions.Default, atProgress, ct)
                    .ConfigureAwait(false);

                foreach (var t in tunableResults)
                {
                    applied.Add(t.TunableId);
                    _logger.LogInformation("Maximum: tunable {Id} → {Display} (+{Gain:0.0}%).",
                        t.TunableId, t.WinnerDisplay, t.GainPctOverWorst);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                errors.Add($"Auto-tune: {ex.Message}");
                _logger.LogError(ex, "Maximum: auto-tune failed.");
            }
            cumulative = atStart + BudgetAutoTune;
            ct.ThrowIfCancellationRequested();

            // ===== STAGE 6: APPLY REMAINING STATIC GAMING TWEAKS =====
            Report(progress, 6, "Applying remaining gaming tweaks",
                "NetworkThrottling, GameBar, MouseAccel, GamesTaskProfile, PowerThrottling, TdrDelay, DisablePagingExecutive.",
                cumulative, sw, null);

            // Filter out tweaks already covered by tunables / scheduler test.
            var coveredIds = new HashSet<string>(applied) { _priorityTweak.Id };
            var tweaksToApply = _gaming.AllTweaks
                .Where(t => !coveredIds.Contains(t.Id))
                .Where(t => t.Recommend(profile) is not null)
                .ToList();

            if (tweaksToApply.Count > 0)
            {
                var batch = _gaming.ApplyMany(profile, tweaksToApply, takeBackupFirst: false);
                foreach (var r in batch.Results)
                {
                    if (r.Success) applied.Add(r.TweakId);
                    else failed.Add(new OneClickTweakFailure(r.TweakId, r.ErrorMessage ?? "unknown"));
                }
                rebootRequired = tweaksToApply
                    .Where(t => applied.Contains(t.Id))
                    .Any(t => t.RequiresReboot);
            }
            cumulative += BudgetTweaks;

            // ===== STAGE 7: FINALIZE =====
            Report(progress, 7,
                errors.Count == 0 && failed.Count == 0 ? "Maximum tune complete." : "Maximum tune complete with warnings.",
                $"Applied {applied.Count} optimization(s) in {sw.Elapsed:mm\\:ss}.",
                1.0, sw, null);
            sw.Stop();
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            _logger.LogInformation("Maximum: cancelled after {Elapsed}.", sw.Elapsed);
            errors.Add("Cancelled by user.");
        }

        return new MaximumResult(
            Success: errors.Count == 0 && failed.Count == 0,
            GamingBackupPath: gamingBackupPath,
            PowerPlanBackupFolder: planBackupFolder,
            AppliedIds: applied,
            FailedTweaks: failed,
            PrioritySeparationWinnerRaw: winnerRaw,
            PrioritySeparationWinnerDescription: winnerDesc,
            PrioritySeparationGainPct: winnerGainPct,
            TunableSweeps: tunableResults ?? Array.Empty<TunableSweepResult>(),
            OriginalActivePlanId: originalPlanId,
            NewPlanId: newPlanId,
            NewPlanName: newPlanName,
            RebootRequired: rebootRequired,
            TotalDuration: sw.Elapsed,
            Errors: errors);
    }

    public async Task<OneClickUndoResult> UndoAsync(MaximumResult result, CancellationToken ct)
    {
        var errors = new List<string>();
        bool gamingRestored = false;
        bool planRestored = false;
        bool generatedPlanDeleted = false;

        if (result.OriginalActivePlanId.HasValue)
        {
            try
            {
                await _plans.SetActiveAsync(result.OriginalActivePlanId.Value, ct).ConfigureAwait(false);
                planRestored = true;
            }
            catch (Exception ex) { errors.Add($"Re-activate original plan: {ex.Message}"); }
        }
        if (result.NewPlanId.HasValue && planRestored)
        {
            try { await _plans.DeleteAsync(result.NewPlanId.Value, ct).ConfigureAwait(false); generatedPlanDeleted = true; }
            catch (Exception ex) { errors.Add($"Delete generated plan: {ex.Message}"); }
        }
        if (!string.IsNullOrEmpty(result.GamingBackupPath) && File.Exists(result.GamingBackupPath))
        {
            try { _gamingBackups.Restore(result.GamingBackupPath); gamingRestored = true; }
            catch (Exception ex) { errors.Add($"Gaming registry restore: {ex.Message}"); }
        }

        return new OneClickUndoResult(
            Success: errors.Count == 0,
            GamingRegistryRestored: gamingRestored,
            PowerPlanRestored: planRestored,
            GeneratedPlanDeleted: generatedPlanDeleted,
            Errors: errors);
    }

    private static void Report(
        IProgress<MaximumProgress>? p,
        int stage,
        string title,
        string detail,
        double overall,
        Stopwatch sw,
        AutoTuneProgress? auto)
    {
        p?.Report(new MaximumProgress(
            StageIndex: stage,
            TotalStages: 7,
            StageTitle: title,
            StageDetail: detail,
            OverallFraction: Math.Clamp(overall, 0, 1),
            Elapsed: sw.Elapsed,
            AutoTuneDetail: auto));
    }
}

public sealed record MaximumProgress(
    int StageIndex,
    int TotalStages,
    string StageTitle,
    string StageDetail,
    double OverallFraction,
    TimeSpan Elapsed,
    AutoTuneProgress? AutoTuneDetail);

public sealed record MaximumResult(
    bool Success,
    string? GamingBackupPath,
    string? PowerPlanBackupFolder,
    IReadOnlyList<string> AppliedIds,
    IReadOnlyList<OneClickTweakFailure> FailedTweaks,
    int? PrioritySeparationWinnerRaw,
    string? PrioritySeparationWinnerDescription,
    double? PrioritySeparationGainPct,
    IReadOnlyList<TunableSweepResult> TunableSweeps,
    Guid? OriginalActivePlanId,
    Guid? NewPlanId,
    string? NewPlanName,
    bool RebootRequired,
    TimeSpan TotalDuration,
    IReadOnlyList<string> Errors);
