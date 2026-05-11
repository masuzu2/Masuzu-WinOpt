using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WinOpt.App.Orchestration;
using WinOpt.App.Services;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;
using WinOpt.Infrastructure.Generation;

namespace WinOpt.App.ViewModels;

/// <summary>
/// First-page summary: greeting, active plan, hardware-at-a-glance, the One-Click Boost hero,
/// and one-click power-plan intents. Reuses <see cref="MainWindowViewModel"/>'s active-plan refresh
/// so the shell stays in sync after a boost or quick-apply.
/// </summary>
public partial class DashboardViewModel : ObservableObject
{
    private readonly IHardwareAnalyzer _hardware;
    private readonly IPowerPlanService _plans;
    private readonly PlanApplicationService _orchestrator;
    private readonly OneClickOptimizer _oneClick;
    private readonly MaximumOptimizer _maximum;
    private readonly MainWindowViewModel _shell;
    private readonly IDialogService _dialogs;
    private readonly ILogger<DashboardViewModel> _logger;

    [ObservableProperty] private string _greeting = "Welcome back";
    [ObservableProperty] private string _machineName = Environment.MachineName;
    [ObservableProperty] private HardwareProfile? _profile;
    [ObservableProperty] private PowerPlan? _activePlan;
    [ObservableProperty] private int _planCount;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isApplying;
    [ObservableProperty] private string? _status;

    // Computed "summary chips" that get bound into the hero card.
    [ObservableProperty] private string _cpuSummary = "—";
    [ObservableProperty] private string _gpuSummary = "—";
    [ObservableProperty] private string _ramSummary = "—";
    [ObservableProperty] private string _storageSummary = "—";
    [ObservableProperty] private string _osSummary = "—";
    [ObservableProperty] private string _powerStateSummary = "—";
    [ObservableProperty] private string _elevationSummary = "Checking…";
    [ObservableProperty] private bool _isElevated;

    // ===== One-Click Boost state =====
    [ObservableProperty] private bool _isBoosting;
    [ObservableProperty] private bool _includeAdvancedTweaks;
    [ObservableProperty] private string? _boostStageTitle;
    [ObservableProperty] private string? _boostStageDetail;
    [ObservableProperty] private double _boostOverallFraction;
    [ObservableProperty] private string? _boostElapsedText;
    [ObservableProperty] private OneClickResult? _boostResult;
    [ObservableProperty] private MaximumResult? _maximumResult;
    [ObservableProperty] private string? _boostSubdetail;       // e.g. "Auto-tune 2/3 · BoostMode — round 12/25 testing Aggressive"
    [ObservableProperty] private string? _boostError;

    private CancellationTokenSource? _boostCts;

    public ObservableCollection<QuickIntent> QuickIntents { get; }

    public DashboardViewModel(
        IHardwareAnalyzer hardware,
        IPowerPlanService plans,
        PlanApplicationService orchestrator,
        OneClickOptimizer oneClick,
        MaximumOptimizer maximum,
        MainWindowViewModel shell,
        IDialogService dialogs,
        ILogger<DashboardViewModel> logger)
    {
        _hardware = hardware;
        _plans = plans;
        _orchestrator = orchestrator;
        _oneClick = oneClick;
        _maximum = maximum;
        _shell = shell;
        _dialogs = dialogs;
        _logger = logger;

        QuickIntents = new ObservableCollection<QuickIntent>
        {
            new(ProfileIntent.Gaming,             "Gaming",            "Stable frame-pacing, headroom, removed latency sinks.",            "🎮"),
            new(ProfileIntent.UltraLowLatency,    "Low Latency",       "Pinned P-state, no ASPM, no USB suspend.",                          "⚡"),
            new(ProfileIntent.WorkstationCreator, "Workstation",       "Sustained multi-core clocks for compile / render.",                 "🛠"),
            new(ProfileIntent.IntelligentBalanced,"Smart Balanced",    "Better defaults than Windows Balanced.",                            "⚖"),
            new(ProfileIntent.BatterySaverAi,     "Battery (AI)",      "Aggressive DC throttling adapted to battery health.",               "🔋"),
            new(ProfileIntent.SilentEfficiency,   "Silent",            "Caps boost; passive cooling; quiet fans for media / office work.","🔇"),
        };

        Greeting = TimeBasedGreeting();
        _ = ReloadAsync();
    }

    [RelayCommand]
    public async Task ReloadAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        try
        {
            var profile = await _hardware.AnalyzeAsync();
            Profile = profile;
            IsElevated = profile.Os.RunningAsAdministrator;
            ElevationSummary = profile.Os.RunningAsAdministrator
                ? "Running with administrator privileges"
                : "Not elevated — plan writes will fail";

            CpuSummary     = $"{Trim(profile.Cpu.Name)} • {profile.Cpu.PhysicalCores}c/{profile.Cpu.LogicalProcessors}t" +
                             (profile.Cpu.IsHybrid ? $" • {profile.Cpu.PerformanceCoreCount}P + {profile.Cpu.EfficiencyCoreCount}E" : "");
            GpuSummary     = profile.Gpus.Count > 0
                                ? $"{Trim(profile.Gpus[0].Name)} • {profile.Gpus[0].Kind}"
                                : "No GPU detected";
            RamSummary     = $"{profile.Memory.TotalBytes / (1024d * 1024d * 1024d):0.#} GB" +
                             (profile.Memory.ConfiguredClockMHz > 0 ? $" @ {profile.Memory.ConfiguredClockMHz} MHz" : "") +
                             $" • {profile.Memory.ModuleCount} stick(s)";
            StorageSummary = SummarizeStorage(profile.Storage);
            OsSummary      = $"{profile.Os.Caption.Trim()} • build {profile.Os.BuildNumber}";
            PowerStateSummary = profile.Battery is null
                ? "AC power (desktop)"
                : $"Battery {profile.Battery.EstimatedChargeRemainingPct}% • health {profile.Battery.HealthRatio:P0}";

            var list = await _plans.ListAsync();
            PlanCount = list.Count;
            ActivePlan = list.FirstOrDefault(p => p.IsActive);
            await _shell.RefreshActivePlanAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Dashboard reload failed.");
            Status = $"Reload failed: {ex.Message}";
        }
        finally { IsLoading = false; }
    }

    // ============================================================
    // ONE-CLICK BOOST
    // ============================================================

    [RelayCommand]
    private Task RunQuickBoostAsync() => RunBoostAsync(OneClickMode.Quick);

    [RelayCommand]
    private Task RunDeepBoostAsync() => RunBoostAsync(OneClickMode.Deep);

    [RelayCommand]
    private void CancelBoost()
    {
        _boostCts?.Cancel();
        Status = "Cancelling — current stage will finish then bail out.";
    }

    [RelayCommand]
    private async Task UndoBoostAsync()
    {
        if (BoostResult is null || IsBoosting) return;

        if (!_dialogs.ConfirmYesNo(
            "Undo One-Click Boost?",
            "This will:\n\n" +
            "  • Re-activate the previously active power plan\n" +
            "  • Delete the generated plan\n" +
            "  • Re-import the gaming registry .reg snapshot\n\n" +
            "Tweaks that require reboot (TdrDelay / DisablePagingExecutive) only fully revert after the next reboot.",
            DialogSeverity.Question))
        {
            return;
        }

        IsBoosting = true;
        BoostStageTitle = "Rolling back changes…";
        BoostStageDetail = null;
        BoostOverallFraction = 0;
        BoostError = null;
        try
        {
            var undo = await _oneClick.UndoAsync(BoostResult!, CancellationToken.None);
            Status = undo.Success
                ? "Undo complete — registry restored, original power plan re-activated."
                : "Undo finished with warnings: " + string.Join(" · ", undo.Errors);
            BoostResult = null;
            BoostStageTitle = null;
            BoostStageDetail = null;
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            BoostError = ex.Message;
            _logger.LogError(ex, "OneClick undo failed.");
        }
        finally
        {
            IsBoosting = false;
        }
    }

    // ============================================================
    // MAXIMUM AUTO-TUNE — empirical per-machine optimization
    // ============================================================

    [RelayCommand]
    private async Task RunMaximumBoostAsync()
    {
        if (IsBoosting) return;

        if (!_dialogs.ConfirmYesNo(
            "Run Maximum Auto-Tune?",
            "WinOpt will spend ~12–15 minutes empirically tuning this specific PC:\n\n" +
            "  • Snapshot gaming registry + every existing power plan\n" +
            "  • Generate a Gaming-intent power plan and activate it as the baseline\n" +
            "  • Heavy 50-round Win32PrioritySeparation test (7 candidates)\n" +
            "  • Auto-tune sweep: System Responsiveness (5 candidates)\n" +
            "  • Auto-tune sweep: Processor Boost Mode (4 candidates)\n" +
            "  • Auto-tune sweep: Minimum Processor State (4 candidates)\n" +
            "  • Apply remaining gaming tweaks INCLUDING Advanced (TdrDelay + DisablePagingExecutive)\n" +
            "  • One reboot required at the end to commit reboot-only tweaks.\n\n" +
            "Everything is undoable from this same card. The PC will not be touched in any way that can't be reversed. Continue?",
            DialogSeverity.Question))
        {
            return;
        }

        IsBoosting = true;
        BoostResult = null;
        MaximumResult = null;
        BoostError = null;
        BoostStageTitle = "Starting Maximum Auto-Tune…";
        BoostStageDetail = null;
        BoostSubdetail = null;
        BoostOverallFraction = 0;
        BoostElapsedText = "00:00";
        Status = null;
        _boostCts = new CancellationTokenSource();

        var progress = new Progress<MaximumProgress>(p =>
        {
            BoostStageTitle = $"Step {p.StageIndex}/{p.TotalStages} · {p.StageTitle}";
            BoostStageDetail = p.StageDetail;
            BoostOverallFraction = p.OverallFraction;
            BoostElapsedText = p.Elapsed.ToString(@"mm\:ss");

            if (p.AutoTuneDetail is { } at)
            {
                BoostSubdetail =
                    $"Tunable {at.TunableIndex + 1}/{at.TotalTunables} · {at.TunableTitle} · " +
                    $"round {at.Round}/{at.TotalRounds} · testing {at.CandidateLabel} · " +
                    $"sample {at.CompletedSamples}/{at.TotalSamples}";
            }
            else BoostSubdetail = null;
        });

        try
        {
            var result = await _maximum.RunAsync(progress, _boostCts.Token);
            MaximumResult = result;
            if (!result.Success)
            {
                BoostError = result.Errors.Count > 0
                    ? string.Join(" · ", result.Errors)
                    : "Completed with some failures — see results below.";
            }
            await ReloadAsync();

            // Reboot prompt
            if (result.RebootRequired && result.Errors.Count == 0)
            {
                if (_dialogs.ConfirmYesNo(
                    "Reboot now?",
                    "Maximum Auto-Tune applied tweaks that require a reboot to take effect " +
                    "(TdrDelay / DisablePagingExecutive). Reboot the system now to commit them?\n\n" +
                    "If you decline, the reboot-required tweaks will take effect on your next normal restart.",
                    DialogSeverity.Question))
                {
                    TriggerReboot();
                }
            }
        }
        catch (OperationCanceledException)
        {
            BoostError = "Cancelled.";
        }
        catch (Exception ex)
        {
            BoostError = ex.Message;
            _logger.LogError(ex, "Maximum auto-tune failed.");
        }
        finally
        {
            IsBoosting = false;
            BoostSubdetail = null;
            _boostCts?.Dispose();
            _boostCts = null;
        }
    }

    [RelayCommand]
    private async Task UndoMaximumAsync()
    {
        if (MaximumResult is null || IsBoosting) return;

        if (!_dialogs.ConfirmYesNo(
            "Undo Maximum Auto-Tune?",
            "This will:\n\n" +
            "  • Re-activate the previously active power plan\n" +
            "  • Delete the generated WinOpt plan\n" +
            "  • Re-import the gaming registry .reg snapshot\n\n" +
            "Reboot-required tweaks (TdrDelay / DisablePagingExecutive) only fully revert after the next reboot.",
            DialogSeverity.Question))
        {
            return;
        }

        IsBoosting = true;
        BoostStageTitle = "Rolling back Maximum Auto-Tune…";
        BoostStageDetail = null;
        BoostOverallFraction = 0;
        BoostError = null;
        try
        {
            var undo = await _maximum.UndoAsync(MaximumResult!, CancellationToken.None);
            Status = undo.Success
                ? "Maximum undo complete — registry restored, original plan re-activated."
                : "Undo finished with warnings: " + string.Join(" · ", undo.Errors);
            MaximumResult = null;
            BoostStageTitle = null;
            BoostStageDetail = null;
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            BoostError = ex.Message;
            _logger.LogError(ex, "Maximum undo failed.");
        }
        finally
        {
            IsBoosting = false;
        }
    }

    private void TriggerReboot()
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("shutdown.exe", "/r /t 10 /c \"WinOpt Maximum Auto-Tune complete — restarting to commit reboot-required tweaks.\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            System.Diagnostics.Process.Start(psi);
            Status = "Reboot scheduled in 10 seconds. Run `shutdown /a` to abort.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to schedule reboot.");
            _dialogs.ShowMessage("Reboot failed", $"Could not schedule reboot: {ex.Message}\n\nReboot manually to commit reboot-required tweaks.", DialogSeverity.Warning);
        }
    }

    private async Task RunBoostAsync(OneClickMode mode)
    {
        if (IsBoosting) return;

        var modeLabel = mode == OneClickMode.Deep ? "Deep Boost (~4–5 min)" : "Quick Boost (~30 s)";
        var pipeline = mode == OneClickMode.Deep
            ? "  • Snapshot gaming registry + every existing power plan\n" +
              "  • Run heavy 50-round Win32PrioritySeparation test\n" +
              "  • Apply test winner + all recommended registry tweaks\n" +
              "  • Generate + activate Gaming-intent power plan\n"
            : "  • Snapshot gaming registry + every existing power plan\n" +
              "  • Apply all recommended registry tweaks (scheduler → 0x26 default)\n" +
              "  • Generate + activate Gaming-intent power plan\n";
        var advancedNote = IncludeAdvancedTweaks
            ? "\nAdvanced tweaks ARE included — TdrDelay + DisablePagingExecutive require a reboot to take effect."
            : "\nAdvanced tweaks (require reboot) are SKIPPED.";

        if (!_dialogs.ConfirmYesNo(
            $"Run {modeLabel}?",
            $"WinOpt will perform the following, all undoable from this same page:\n\n{pipeline}{advancedNote}",
            DialogSeverity.Question))
        {
            return;
        }

        IsBoosting = true;
        BoostResult = null;
        MaximumResult = null;
        BoostError = null;
        BoostStageTitle = "Starting…";
        BoostStageDetail = null;
        BoostSubdetail = null;
        BoostOverallFraction = 0;
        BoostElapsedText = "00:00";
        Status = null;
        _boostCts = new CancellationTokenSource();

        // Progress<T> captures the current SynchronizationContext at construction (we're on the UI
        // thread here because RelayCommand invoked us synchronously), so updates are auto-marshaled.
        var progress = new Progress<OneClickProgress>(p =>
        {
            BoostStageTitle = p.StageTitle;
            BoostStageDetail = p.StageDetail;
            BoostOverallFraction = p.OverallFraction;
            BoostElapsedText = p.Elapsed.ToString(@"mm\:ss");
        });

        try
        {
            var result = await _oneClick.RunAsync(
                new OneClickOptions(mode, IncludeAdvancedTweaks),
                progress,
                _boostCts.Token);

            BoostResult = result;
            if (!result.Success)
            {
                BoostError = result.Errors.Count > 0
                    ? string.Join(" · ", result.Errors)
                    : "Completed with some tweak failures — see results below.";
            }
            await ReloadAsync();
        }
        catch (OperationCanceledException)
        {
            BoostError = "Cancelled.";
        }
        catch (Exception ex)
        {
            BoostError = ex.Message;
            _logger.LogError(ex, "OneClick boost failed.");
        }
        finally
        {
            IsBoosting = false;
            _boostCts?.Dispose();
            _boostCts = null;
        }
    }

    // ============================================================
    // EXISTING: Quick intent (power plan only) buttons
    // ============================================================

    [RelayCommand]
    private async Task QuickApplyAsync(QuickIntent? intent)
    {
        if (intent is null || IsApplying) return;

        if (!_dialogs.ConfirmYesNo(
            $"Apply {intent.Title}?",
            $"This will:\n\n  1. Snapshot every existing power scheme (rollback-able from Backups page)\n" +
            $"  2. Duplicate the appropriate base scheme\n" +
            $"  3. Tune every relevant setting for: {intent.Description}\n" +
            $"  4. Activate the new plan\n\n" +
            "Continue?",
            DialogSeverity.Question))
        {
            return;
        }

        IsApplying = true;
        Status = $"Applying {intent.Title}…";
        try
        {
            var profile = await _hardware.AnalyzeAsync();
            var result = await _orchestrator.GenerateAndApplyAsync(
                intent.Intent,
                profile,
                new GenerationOptions(IncludeAdvancedSafetyLevel: false, TargetBatterySide: profile.IsLaptop),
                activate: true);

            await ReloadAsync();
            Status = result.Success
                ? $"Applied {intent.Title}. {result.AppliedCount} settings written, {result.SkippedCount} skipped."
                : $"Applied {intent.Title} with {result.FailedCount} failure(s). See log.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Quick-apply failed.");
            Status = $"Apply failed: {ex.Message}";
            _dialogs.ShowMessage("Apply failed", ex.Message, DialogSeverity.Error);
        }
        finally { IsApplying = false; }
    }

    private static string SummarizeStorage(IReadOnlyList<StorageInfo> disks)
    {
        if (disks.Count == 0) return "No storage detected";
        var primary = disks.OrderByDescending(d => d.SizeBytes).First();
        var more = disks.Count - 1;
        var size = $"{primary.SizeBytes / (1024d * 1024d * 1024d):0} GB";
        var tail = more > 0 ? $" • +{more} more" : "";
        return $"{primary.Media} • {size}{tail}";
    }

    private static string Trim(string s) => s.Length > 64 ? s[..61] + "…" : s;

    private static string TimeBasedGreeting()
    {
        var h = DateTime.Now.Hour;
        return h switch
        {
            < 5 => "Good evening",
            < 12 => "Good morning",
            < 18 => "Good afternoon",
            _ => "Good evening",
        };
    }
}

public sealed record QuickIntent(ProfileIntent Intent, string Title, string Description, string Glyph);
