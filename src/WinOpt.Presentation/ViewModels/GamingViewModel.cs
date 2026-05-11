using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WinOpt.App.Services;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;
using WinOpt.Gaming;
using WinOpt.Gaming.Tweaks;

namespace WinOpt.App.ViewModels;

public partial class GamingViewModel : ObservableObject
{
    private readonly GamingOrchestrator _orchestrator;
    private readonly Win32PrioritySeparationTweak _priorityTweak;
    private readonly IHardwareAnalyzer _hardware;
    private readonly IDialogService _dialogs;
    private readonly ILogger<GamingViewModel> _logger;

    [ObservableProperty] private bool _isTesting;
    [ObservableProperty] private bool _isApplying;
    [ObservableProperty] private double _testProgress;
    [ObservableProperty] private string? _statusMessage;

    [ObservableProperty] private TweakTestResult? _testResult;
    [ObservableProperty] private string? _testStatus;
    [ObservableProperty] private string? _testEta;
    [ObservableProperty] private int _testRound;
    [ObservableProperty] private int _testTotalRounds;
    [ObservableProperty] private string? _currentPrioritySeparation;
    [ObservableProperty] private string? _recommendedPrioritySeparation;
    [ObservableProperty] private string? _bestSummary;

    public ObservableCollection<TweakGroup> Groups { get; } = new();
    public ObservableCollection<CandidateRow> TestRows { get; } = new();

    public GamingViewModel(
        GamingOrchestrator orchestrator,
        Win32PrioritySeparationTweak priorityTweak,
        IHardwareAnalyzer hardware,
        IDialogService dialogs,
        ILogger<GamingViewModel> logger)
    {
        _orchestrator = orchestrator;
        _priorityTweak = priorityTweak;
        _hardware = hardware;
        _dialogs = dialogs;
        _logger = logger;

        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            var profile = await _hardware.AnalyzeAsync();
            var rows = _orchestrator.AllTweaks
                .Select(t => new TweakRow(t, profile))
                .ToList();

            Groups.Clear();
            foreach (var g in rows
                .GroupBy(r => r.Category)
                .OrderBy(g => g.Key.Order()))
            {
                Groups.Add(new TweakGroup(g.Key.Title(), g.ToList()));
            }

            CurrentPrioritySeparation = _priorityTweak.Read().CurrentValueDisplay;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Gaming page load failed.");
            StatusMessage = $"Load failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task RunPriorityTestAsync()
    {
        if (IsTesting) return;
        IsTesting = true;
        TestResult = null;
        TestRows.Clear();

        var options = TestOptions.Heavy;          // 50 rounds × 500 ms × 150 ms settle
        TestTotalRounds = options.Rounds;
        TestRound = 0;
        TestStatus = "Starting heavy 50-round test — saturating background workers + memory pressure…";
        TestProgress = 0;
        var estimateSec = EstimateTotalSeconds(options);
        TestEta = $"~{estimateSec / 60}m {estimateSec % 60:00}s estimated total";

        var startSw = Stopwatch.StartNew();

        try
        {
            var progress = new Progress<TweakTestProgress>(p =>
            {
                TestProgress = p.Fraction;
                TestRound = p.Round;
                TestStatus = p.CurrentLabel;
                if (p.CompletedSamples > 0)
                {
                    var elapsed = startSw.Elapsed.TotalSeconds;
                    var perSample = elapsed / p.CompletedSamples;
                    var remaining = perSample * (p.TotalSamples - p.CompletedSamples);
                    TestEta = $"ETA {TimeSpan.FromSeconds(remaining):mm\\:ss} · elapsed {TimeSpan.FromSeconds(elapsed):mm\\:ss}";
                }
            });

            var result = await _priorityTweak.TestAsync(options, progress, CancellationToken.None);
            TestResult = result;

            // Build rich UI rows with relative bar fractions.
            var maxTrimmed = result.Candidates.Max(c => c.TrimmedMean);
            var minTrimmed = result.Candidates.Min(c => c.TrimmedMean);
            foreach (var c in result.Candidates)
            {
                TestRows.Add(new CandidateRow(c, maxTrimmed, minTrimmed));
            }

            RecommendedPrioritySeparation = result.BestValueDisplay;
            CurrentPrioritySeparation = _priorityTweak.Read().CurrentValueDisplay;

            var bestRow = result.Candidates.First(c => c.IsRecommended);
            var pctOverWorst = minTrimmed > 0 ? (maxTrimmed - minTrimmed) / minTrimmed * 100 : 0;
            BestSummary = $"Winner: {result.BestValueTechnical} — trimmed mean " +
                          $"{bestRow.TrimmedMean:0.##} Mops/s, ±{bestRow.CoefficientOfVariation:P1} CV, " +
                          $"{pctOverWorst:0.0}% faster than worst candidate.";
            TestStatus = $"Done in {result.TotalDuration:mm\\:ss}. {result.RoundsPerCandidate} rounds × {result.Candidates.Count} values = {result.RoundsPerCandidate * result.Candidates.Count} samples.";
            TestEta = null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Priority test failed.");
            TestStatus = $"Test failed: {ex.Message}";
            _dialogs.ShowMessage("Priority test failed", ex.Message, DialogSeverity.Error);
        }
        finally
        {
            IsTesting = false;
            TestProgress = 1;
        }
    }

    private static int EstimateTotalSeconds(TestOptions o)
    {
        var perSample = (o.SettleMs + o.MeasurementMs + 130) / 1000.0;
        return (int)(perSample * o.Rounds * Win32PrioritySeparationTweak.Candidates.Length);
    }

    [RelayCommand]
    private async Task ApplyBestPrioritySeparationAsync()
    {
        if (TestResult is null) return;

        if (!_dialogs.ConfirmYesNo(
            "Apply best Win32PrioritySeparation?",
            $"Set the kernel scheduler to: {TestResult.BestValueDisplay}\n\n" +
            $"Raw value: {TestResult.BestValueTechnical}\n" +
            $"Based on {TestResult.RoundsPerCandidate} test rounds per candidate.\n\n" +
            "WinOpt will snapshot the current registry value to a .reg file first. Continue?",
            DialogSeverity.Question))
        {
            return;
        }

        try
        {
            var rawValue = (int)TestResult.BestRawValue;
            var action = new TweakAction(
                TargetValueDisplay: TestResult.BestValueDisplay,
                TargetValueTechnical: $"0x{rawValue:X2}",
                Reason: $"50-round heavy test winner (trimmed mean across {TestResult.Candidates.First(c => c.IsRecommended).SampleCount} samples).");
            var apply = _orchestrator.Apply(_priorityTweak, action, takeBackupFirst: true);
            CurrentPrioritySeparation = _priorityTweak.Read().CurrentValueDisplay;
            StatusMessage = apply.Success
                ? $"Applied. Backup at {apply.BackupPath}"
                : $"Apply failed: {apply.ErrorMessage}";
            await LoadAsync();
        }
        catch (Exception ex) { StatusMessage = $"Apply failed: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task ApplyAllRecommendedAsync()
    {
        if (IsApplying) return;
        var profile = await _hardware.AnalyzeAsync();
        var toApply = _orchestrator.AllTweaks
            .Where(t => t.Safety != SafetyLevel.Advanced)
            .Where(t => t.Recommend(profile) is not null)
            .ToList();

        if (toApply.Count == 0)
        {
            StatusMessage = "Everything is already at the recommended value.";
            return;
        }

        if (!_dialogs.ConfirmYesNo(
            "Apply all recommended tweaks?",
            $"Will apply {toApply.Count} tweak(s):\n\n  • " +
            string.Join("\n  • ", toApply.Select(t => t.Title)) +
            "\n\nWinOpt will snapshot every targeted registry location to a .reg file first.",
            DialogSeverity.Question))
        {
            return;
        }

        IsApplying = true;
        try
        {
            var result = _orchestrator.ApplyMany(profile, toApply, takeBackupFirst: true);
            StatusMessage = $"Applied {result.SucceededCount}/{toApply.Count} tweaks. " +
                            $"Backup: {Path.GetFileName(result.BackupPath ?? "")}";
            if (result.FailedCount > 0)
            {
                var failed = string.Join("\n• ", result.Results
                    .Where(r => !r.Success)
                    .Take(8)
                    .Select(r => $"{r.TweakId}: {r.ErrorMessage}"));
                _dialogs.ShowMessage("Some tweaks failed", $"• {failed}", DialogSeverity.Warning);
            }
            await LoadAsync();
        }
        finally { IsApplying = false; }
    }

    [RelayCommand]
    private async Task ApplyOneAsync(TweakRow? row)
    {
        if (row is null) return;
        var profile = await _hardware.AnalyzeAsync();
        var rec = row.Tweak.Recommend(profile);
        if (rec is null)
        {
            StatusMessage = $"{row.Title} already at recommended value.";
            return;
        }
        try
        {
            var apply = _orchestrator.Apply(row.Tweak, rec, takeBackupFirst: true);
            StatusMessage = apply.Success ? $"Applied: {row.Title}." : $"Apply failed: {apply.ErrorMessage}";
            await LoadAsync();
        }
        catch (Exception ex) { StatusMessage = $"Apply failed: {ex.Message}"; }
    }

    [RelayCommand]
    private void SnapshotNow()
    {
        try
        {
            var path = _orchestrator.SnapshotAll();
            StatusMessage = $"Backup written: {path}";
        }
        catch (Exception ex) { StatusMessage = $"Backup failed: {ex.Message}"; }
    }
}

/// <summary>UI wrapper around a <see cref="TestCandidate"/> with pre-computed display values.</summary>
public sealed class CandidateRow
{
    public TestCandidate Candidate { get; }

    public string ValueDisplay => Candidate.ValueDisplay;
    public string Description => Candidate.Description;
    public int SampleCount => Candidate.SampleCount;
    public double TrimmedMean => Candidate.TrimmedMean;
    public double Median => Candidate.Median;
    public double Mean => Candidate.Mean;
    public double StdDev => Candidate.StdDev;
    public double Min => Candidate.Min;
    public double Max => Candidate.Max;
    public double CoefficientOfVariation => Candidate.CoefficientOfVariation;
    public bool IsRecommended => Candidate.IsRecommended;
    public bool IsCurrentSystem => Candidate.IsCurrentSystem;

    /// <summary>0..1 — how this candidate compares to the best result. 1.0 = winner.</summary>
    public double BarFraction { get; }

    /// <summary>Pixel width of the score bar (max 240 px). Bound directly so the UI doesn't need a converter.</summary>
    public double BarPixelWidth => Math.Max(2, BarFraction * 240);

    /// <summary>"+12.3% over worst" or "—" for the worst candidate. Helps the user see relative gain.</summary>
    public string DeltaFromWorst { get; }

    /// <summary>Quality label for the CV pill: tighter = more reliable result.</summary>
    public string CvQualityLabel
    {
        get
        {
            if (CoefficientOfVariation < 0.02) return "EXCELLENT";
            if (CoefficientOfVariation < 0.05) return "GOOD";
            if (CoefficientOfVariation < 0.10) return "FAIR";
            return "NOISY";
        }
    }

    public CandidateRow(TestCandidate candidate, double bestTrimmed, double worstTrimmed)
    {
        Candidate = candidate;
        BarFraction = bestTrimmed > 0 ? candidate.TrimmedMean / bestTrimmed : 0;

        if (worstTrimmed > 0 && candidate.TrimmedMean > worstTrimmed)
        {
            var pct = (candidate.TrimmedMean - worstTrimmed) / worstTrimmed * 100;
            DeltaFromWorst = $"+{pct:0.0}% vs worst";
        }
        else
        {
            DeltaFromWorst = "— baseline";
        }
    }
}

public partial class TweakRow : ObservableObject
{
    public IGamingTweak Tweak { get; }

    public string Id => Tweak.Id;
    public string Title => Tweak.Title;
    public string Description => Tweak.Description;
    public string Rationale => Tweak.Rationale;
    public SafetyLevel Safety => Tweak.Safety;
    public GamingCategory Category => Tweak.Category;
    public bool RequiresReboot => Tweak.RequiresReboot;
    public bool IsTestable => Tweak is ITestableTweak;

    [ObservableProperty] private TweakReading _readCached;
    [ObservableProperty] private string _recommendedDisplay;
    [ObservableProperty] private string? _recommendedReason;
    [ObservableProperty] private bool _hasRecommendation;

    public TweakRow(IGamingTweak tweak, HardwareProfile hardware)
    {
        Tweak = tweak;
        _readCached = tweak.Read();
        var rec = tweak.Recommend(hardware);
        _hasRecommendation = rec is not null;
        _recommendedDisplay = rec?.TargetValueDisplay ?? (ReadCached.IsAtRecommended ? "(already optimal)" : "(no change — manual only)");
        _recommendedReason = rec?.Reason;
    }
}

public sealed record TweakGroup(string Title, IReadOnlyList<TweakRow> Rows);
