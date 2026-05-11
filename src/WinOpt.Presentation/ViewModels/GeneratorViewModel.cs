using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WinOpt.App.Services;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;
using WinOpt.Core.PowerSettings;
using WinOpt.Infrastructure.Generation;

namespace WinOpt.App.ViewModels;

public partial class GeneratorViewModel : ObservableObject
{
    private readonly IHardwareAnalyzer _hardware;
    private readonly IPlanGenerator _generator;
    private readonly PlanApplicationService _orchestrator;
    private readonly MainWindowViewModel _shell;
    private readonly IDialogService _dialogs;
    private readonly ILogger<GeneratorViewModel> _logger;

    [ObservableProperty] private IntentOption? _selectedIntent;
    [ObservableProperty] private bool _includeAdvanced;
    [ObservableProperty] private bool _activateAfterApply = true;
    [ObservableProperty] private string? _customSuffix;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _statusMessage;
    [ObservableProperty] private GeneratedPlan? _preview;
    [ObservableProperty] private PlanApplicationResult? _lastResult;

    [ObservableProperty] private int _safeCount;
    [ObservableProperty] private int _moderateCount;
    [ObservableProperty] private int _advancedCount;

    public ObservableCollection<IntentOption> Intents { get; }
    public ObservableCollection<DeltaGroup> GroupedDeltas { get; } = new();

    public GeneratorViewModel(
        IHardwareAnalyzer hardware,
        IPlanGenerator generator,
        PlanApplicationService orchestrator,
        MainWindowViewModel shell,
        IDialogService dialogs,
        ILogger<GeneratorViewModel> logger)
    {
        _hardware = hardware;
        _generator = generator;
        _orchestrator = orchestrator;
        _shell = shell;
        _dialogs = dialogs;
        _logger = logger;

        Intents = new ObservableCollection<IntentOption>(
            Enum.GetValues<ProfileIntent>().Select(i => new IntentOption(i)));
        SelectedIntent = Intents.First();
    }

    // Using OnPropertyChanged keeps this file independent of partial-method declarations emitted by
    // [ObservableProperty]'s source generator.
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        switch (e.PropertyName)
        {
            case nameof(SelectedIntent):
            case nameof(IncludeAdvanced):
            case nameof(CustomSuffix):
                _ = RegeneratePreviewAsync();
                break;
        }
    }

    private async Task RegeneratePreviewAsync()
    {
        if (SelectedIntent is null) return;
        try
        {
            var profile = await _hardware.AnalyzeAsync();
            var generated = _generator.Generate(
                SelectedIntent.Intent,
                profile,
                new GenerationOptions(
                    IncludeAdvancedSafetyLevel: IncludeAdvanced,
                    TargetBatterySide: profile.IsLaptop,
                    CustomNameSuffix: CustomSuffix));
            Preview = generated;
            RebuildGroupedDeltas(generated.Deltas);
            RecountSafety(generated.Deltas);
            StatusMessage = $"{generated.Deltas.Count} settings ready to apply  •  " +
                $"{SafeCount} safe, {ModerateCount} moderate, {AdvancedCount} expert";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Preview regen failed.");
            StatusMessage = $"Preview failed: {ex.Message}";
        }
    }

    private void RebuildGroupedDeltas(IReadOnlyList<PowerSettingDelta> deltas)
    {
        GroupedDeltas.Clear();
        foreach (var group in deltas
            .GroupBy(d => d.SubgroupGuid)
            .Select(g => new DeltaGroup(SubgroupNames.For(g.Key), g.ToList()))
            .OrderBy(g => SubgroupNames.Order(g.Title)))
        {
            GroupedDeltas.Add(group);
        }
    }

    private void RecountSafety(IReadOnlyList<PowerSettingDelta> deltas)
    {
        SafeCount = deltas.Count(d => d.Safety == SafetyLevel.Safe);
        ModerateCount = deltas.Count(d => d.Safety == SafetyLevel.Moderate);
        AdvancedCount = deltas.Count(d => d.Safety == SafetyLevel.Advanced);
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (SelectedIntent is null || IsBusy) return;
        IsBusy = true;
        StatusMessage = "Snapshotting existing plans, generating, applying…";
        try
        {
            var profile = await _hardware.AnalyzeAsync();
            var result = await _orchestrator.GenerateAndApplyAsync(
                SelectedIntent.Intent,
                profile,
                new GenerationOptions(
                    IncludeAdvancedSafetyLevel: IncludeAdvanced,
                    TargetBatterySide: profile.IsLaptop,
                    CustomNameSuffix: CustomSuffix),
                activate: ActivateAfterApply);

            LastResult = result;
            await _shell.RefreshActivePlanAsync();

            StatusMessage = result.Success
                ? $"Plan created ({result.AppliedCount} applied, {result.SkippedCount} skipped). Backup: {Path.GetFileName(result.BackupFolder)}"
                : $"Plan created with {result.FailedCount} failure(s). See log.";

            if (result.Errors.Count > 0)
            {
                var sample = string.Join("\n• ", result.Errors.Take(8));
                _dialogs.ShowMessage(
                    "Apply — partial failure",
                    $"Plan was created but some settings failed:\n\n• {sample}\n\nBackup folder: {result.BackupFolder}",
                    DialogSeverity.Warning);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Apply failed.");
            StatusMessage = $"Apply failed: {ex.Message}";
            _dialogs.ShowMessage("Apply failed", ex.Message, DialogSeverity.Error);
        }
        finally { IsBusy = false; }
    }
}

public sealed class IntentOption
{
    public ProfileIntent Intent { get; }
    public string Title { get; }
    public string Description { get; }
    public string Glyph { get; }

    public IntentOption(ProfileIntent intent)
    {
        Intent = intent;
        Title = intent.DisplayName();
        Description = intent.Description();
        Glyph = intent switch
        {
            ProfileIntent.Gaming => "🎮",
            ProfileIntent.UltraLowLatency => "⚡",
            ProfileIntent.ExtremePerformance => "🚀",
            ProfileIntent.IntelligentBalanced => "⚖",
            ProfileIntent.WorkstationCreator => "🛠",
            ProfileIntent.BatterySaverAi => "🔋",
            ProfileIntent.SilentEfficiency => "🔇",
            _ => "★",
        };
    }

    public override string ToString() => Title;
}

public sealed class DeltaGroup
{
    public string Title { get; }
    public IReadOnlyList<PowerSettingDelta> Deltas { get; }
    public int Count => Deltas.Count;

    public DeltaGroup(string title, IReadOnlyList<PowerSettingDelta> deltas)
    {
        Title = title;
        Deltas = deltas;
    }
}

/// <summary>Friendly names + display order for subgroup GUIDs.</summary>
internal static class SubgroupNames
{
    public static string For(Guid subgroup) => subgroup switch
    {
        var g when g == PowerSettingGuids.SubProcessor => "Processor",
        var g when g == PowerSettingGuids.SubSleep => "Sleep & wake",
        var g when g == PowerSettingGuids.SubVideo => "Display",
        var g when g == PowerSettingGuids.SubDisk => "Disk",
        var g when g == PowerSettingGuids.SubPcie => "PCI Express",
        var g when g == PowerSettingGuids.SubUsb => "USB",
        var g when g == PowerSettingGuids.SubGraphics => "Graphics",
        var g when g == PowerSettingGuids.SubInterruptSteering => "Interrupt steering",
        var g when g == PowerSettingGuids.SubButtons => "Buttons & lid",
        var g when g == PowerSettingGuids.SubBattery => "Battery",
        _ => "Other",
    };

    public static int Order(string title) => title switch
    {
        "Processor" => 0,
        "Graphics" => 1,
        "PCI Express" => 2,
        "USB" => 3,
        "Interrupt steering" => 4,
        "Disk" => 5,
        "Display" => 6,
        "Sleep & wake" => 7,
        "Battery" => 8,
        "Buttons & lid" => 9,
        _ => 100,
    };
}
