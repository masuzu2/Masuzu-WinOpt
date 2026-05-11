using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WinOpt.App.Services;
using WinOpt.Benchmarks;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;

namespace WinOpt.App.ViewModels;

/// <summary>
/// Drives the Benchmarks page. Holds one <see cref="BenchmarkRow"/> per registered <see cref="IBenchmark"/> and
/// keeps it in sync with the latest result + the baseline-comparison delta.
/// </summary>
public partial class BenchmarksViewModel : ObservableObject
{
    private readonly IReadOnlyList<IBenchmark> _benchmarks;
    private readonly BenchmarkRunner _runner;
    private readonly BenchmarkHistory _history;
    private readonly IHardwareAnalyzer _hardware;
    private readonly IPowerPlanService _plans;
    private readonly IDialogService _dialogs;
    private readonly ILogger<BenchmarksViewModel> _logger;

    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private double _runProgress;
    [ObservableProperty] private string? _runningStatus;
    [ObservableProperty] private string? _resultsMessage;
    [ObservableProperty] private BenchmarkRun? _baseline;
    [ObservableProperty] private BenchmarkRun? _currentRun;
    [ObservableProperty] private string? _activePlanName;

    public ObservableCollection<BenchmarkRow> Rows { get; } = new();
    public ObservableCollection<BenchmarkRun> History { get; } = new();

    public BenchmarksViewModel(
        IEnumerable<IBenchmark> benchmarks,
        BenchmarkRunner runner,
        BenchmarkHistory history,
        IHardwareAnalyzer hardware,
        IPowerPlanService plans,
        IDialogService dialogs,
        ILogger<BenchmarksViewModel> logger)
    {
        _benchmarks = benchmarks.ToList();
        _runner = runner;
        _history = history;
        _hardware = hardware;
        _plans = plans;
        _dialogs = dialogs;
        _logger = logger;

        foreach (var b in _benchmarks)
            Rows.Add(new BenchmarkRow(b));

        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            Baseline = await _history.LoadBaselineAsync();
            foreach (var r in await _history.LoadAllAsync()) History.Add(r);
            await RefreshActivePlanNameAsync();
            ApplyBaselineToRows();
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Benchmark history load failed."); }
    }

    private async Task RefreshActivePlanNameAsync()
    {
        try
        {
            var list = await _plans.ListAsync();
            ActivePlanName = list.FirstOrDefault(p => p.IsActive)?.Name ?? "(unknown)";
        }
        catch { ActivePlanName = "(unknown)"; }
    }

    private void ApplyBaselineToRows()
    {
        foreach (var row in Rows)
        {
            row.SetBaseline(Baseline?.FindResult(row.Id));
        }
    }

    [RelayCommand]
    private async Task RunAllAsync()
    {
        if (IsRunning) return;
        IsRunning = true;
        RunProgress = 0;
        RunningStatus = "Starting…";
        ResultsMessage = null;
        foreach (var row in Rows) row.ResetCurrent();

        await RefreshActivePlanNameAsync();
        var profile = await _hardware.AnalyzeAsync();
        var activePlanId = await _plans.GetActiveAsync();

        var progress = new Progress<BenchmarkProgress>(p =>
        {
            RunningStatus = p.LastResult is null && p.Error is null
                ? $"Running {p.CurrentName}…"
                : p.Error is null
                    ? $"Finished {p.CurrentName} → {p.LastResult!.Score:0.##} {p.LastResult.Unit}"
                    : $"{p.CurrentName} failed: {p.Error}";
            RunProgress = p.Fraction;
            if (p.LastResult is { } r)
            {
                var row = Rows.FirstOrDefault(x => x.Id == r.BenchmarkId);
                row?.SetCurrent(r);
            }
        });

        try
        {
            var results = await _runner.RunAsync(_benchmarks, progress);
            var run = new BenchmarkRun(
                Id: Guid.NewGuid().ToString("N"),
                CompletedAt: DateTimeOffset.Now,
                PowerPlanName: ActivePlanName ?? "(unknown)",
                PowerPlanId: activePlanId,
                Cpu: profile.Cpu.Name.Trim(),
                Os: profile.Os.Caption.Trim(),
                RanAsAdmin: profile.Os.RunningAsAdministrator,
                Results: results);

            CurrentRun = run;
            await _history.SaveAsync(run);
            History.Insert(0, run);

            ResultsMessage = Baseline is null
                ? $"Run complete. {results.Count} benchmarks ran on '{run.PowerPlanName}'. Click 'Save as baseline' to anchor future comparisons."
                : $"Run complete. Comparing against baseline taken on '{Baseline.PowerPlanName}' at {Baseline.CompletedAt:yyyy-MM-dd HH:mm}.";
        }
        catch (OperationCanceledException) { ResultsMessage = "Run canceled."; }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Benchmark run failed.");
            ResultsMessage = $"Run failed: {ex.Message}";
            _dialogs.ShowMessage("Benchmark failed", ex.Message, DialogSeverity.Error);
        }
        finally
        {
            IsRunning = false;
            RunningStatus = null;
            RunProgress = 1;
        }
    }

    [RelayCommand]
    private async Task SaveAsBaselineAsync()
    {
        if (CurrentRun is null)
        {
            _dialogs.ShowMessage("No current run", "Run the suite first, then save it as the baseline.", DialogSeverity.Information);
            return;
        }
        await _history.SetBaselineAsync(CurrentRun);
        Baseline = CurrentRun;
        ApplyBaselineToRows();
        ResultsMessage = $"Baseline set to this run ('{CurrentRun.PowerPlanName}', {CurrentRun.CompletedAt:yyyy-MM-dd HH:mm}).";
    }

    [RelayCommand]
    private void ClearBaseline()
    {
        _history.ClearBaseline();
        Baseline = null;
        ApplyBaselineToRows();
        ResultsMessage = "Baseline cleared.";
    }

    [RelayCommand]
    private async Task UseHistoricalAsBaselineAsync(BenchmarkRun? run)
    {
        if (run is null) return;
        await _history.SetBaselineAsync(run);
        Baseline = run;
        ApplyBaselineToRows();
        ResultsMessage = $"Baseline set to historical run from {run.CompletedAt:yyyy-MM-dd HH:mm} ('{run.PowerPlanName}').";
    }
}

public partial class BenchmarkRow : ObservableObject
{
    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public string Unit { get; }
    public bool HigherIsBetter { get; }
    public TimeSpan ExpectedDuration { get; }

    [ObservableProperty] private BenchmarkResult? _current;
    [ObservableProperty] private BenchmarkResult? _baseline;
    [ObservableProperty] private double? _deltaPct;
    [ObservableProperty] private string _state = "idle"; // idle | running | done | failed

    public BenchmarkRow(IBenchmark b)
    {
        Id = b.Id; Name = b.Name; Description = b.Description; Unit = b.Unit;
        HigherIsBetter = b.HigherIsBetter; ExpectedDuration = b.ExpectedDuration;
    }

    public string CurrentText => Current is null ? "—" : $"{Current.Score:0.##} {Current.Unit}";
    public string BaselineText => Baseline is null ? "no baseline" : $"{Baseline.Score:0.##} {Baseline.Unit}";
    public string DeltaText => DeltaPct is null ? "" : (DeltaPct >= 0 ? $"+{DeltaPct:0.0}%" : $"{DeltaPct:0.0}%");
    public string Notes => Current?.Notes ?? "";

    public bool HasBaseline => Baseline is not null;
    public bool HasCurrent => Current is not null;
    public bool IsImproved => DeltaPct is > 0.5;
    public bool IsRegressed => DeltaPct is < -0.5;

    public void SetBaseline(BenchmarkResult? r)
    {
        Baseline = r;
        Recompute();
    }

    public void SetCurrent(BenchmarkResult r)
    {
        Current = r;
        State = "done";
        Recompute();
    }

    public void ResetCurrent()
    {
        Current = null;
        DeltaPct = null;
        State = "running";
    }

    partial void OnCurrentChanged(BenchmarkResult? value)
    {
        OnPropertyChanged(nameof(CurrentText));
        OnPropertyChanged(nameof(HasCurrent));
        OnPropertyChanged(nameof(Notes));
    }
    partial void OnBaselineChanged(BenchmarkResult? value)
    {
        OnPropertyChanged(nameof(BaselineText));
        OnPropertyChanged(nameof(HasBaseline));
    }
    partial void OnDeltaPctChanged(double? value)
    {
        OnPropertyChanged(nameof(DeltaText));
        OnPropertyChanged(nameof(IsImproved));
        OnPropertyChanged(nameof(IsRegressed));
    }

    private void Recompute()
    {
        if (Current is null || Baseline is null || Baseline.Score <= 0)
        {
            DeltaPct = null;
            return;
        }
        var raw = (Current.Score - Baseline.Score) / Baseline.Score * 100.0;
        DeltaPct = HigherIsBetter ? raw : -raw;
    }
}
