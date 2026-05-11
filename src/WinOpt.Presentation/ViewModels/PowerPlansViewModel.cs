using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WinOpt.App.Services;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;

namespace WinOpt.App.ViewModels;

public partial class PowerPlansViewModel : ObservableObject
{
    private readonly IPowerPlanService _plans;
    private readonly ILogger<PowerPlansViewModel> _logger;
    private readonly MainWindowViewModel _shell;
    private readonly IDialogService _dialogs;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _status;
    [ObservableProperty] private PowerPlan? _selectedPlan;

    public ObservableCollection<PowerPlan> Plans { get; } = new();

    public PowerPlansViewModel(
        IPowerPlanService plans,
        ILogger<PowerPlansViewModel> logger,
        MainWindowViewModel shell,
        IDialogService dialogs)
    {
        _plans = plans;
        _logger = logger;
        _shell = shell;
        _dialogs = dialogs;
        _ = RefreshAsync();
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var fresh = await _plans.ListAsync();
            Plans.Clear();
            foreach (var p in fresh) Plans.Add(p);
            Status = $"{fresh.Count} schemes registered.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "List failed.");
            Status = $"Error: {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ActivateAsync(PowerPlan? plan)
    {
        if (plan is null) return;
        try
        {
            await _plans.SetActiveAsync(plan.Id);
            await RefreshAsync();
            await _shell.RefreshActivePlanAsync();
            Status = $"Activated {plan.Name}.";
        }
        catch (Exception ex) { Status = $"Activate failed: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task DeleteAsync(PowerPlan? plan)
    {
        if (plan is null) return;
        if (plan.IsActive)
        {
            Status = "Cannot delete the active plan — activate a different one first.";
            return;
        }

        if (!_dialogs.ConfirmYesNo(
            "Confirm delete",
            $"Delete power scheme \"{plan.Name}\"?\n\nThis cannot be undone from inside Windows, but if it was previously backed up by WinOpt you can restore it from the Backups page.",
            DialogSeverity.Warning))
        {
            return;
        }

        try
        {
            await _plans.DeleteAsync(plan.Id);
            await RefreshAsync();
            Status = $"Deleted {plan.Name}.";
        }
        catch (Exception ex) { Status = $"Delete failed: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task ExportAsync(PowerPlan? plan)
    {
        if (plan is null) return;
        var file = _dialogs.PickFileToSave(
            "Windows Power Plan (*.pow)|*.pow",
            $"{Sanitize(plan.Name)}_{plan.Id:D}.pow",
            $"Export {plan.Name}");
        if (file is null) return;

        try
        {
            await _plans.ExportAsync(plan.Id, file);
            Status = $"Exported to {file}";
        }
        catch (Exception ex) { Status = $"Export failed: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        var file = _dialogs.PickFileToOpen(
            "Windows Power Plan (*.pow)|*.pow|All files|*.*",
            "Import a power plan");
        if (file is null) return;

        try
        {
            var id = await _plans.ImportAsync(file);
            await RefreshAsync();
            Status = $"Imported as {id:D}.";
        }
        catch (Exception ex) { Status = $"Import failed: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task DuplicateAsync(PowerPlan? plan)
    {
        if (plan is null) return;
        try
        {
            var id = await _plans.DuplicateAsync(plan.Id, $"{plan.Name} (copy)", plan.Description);
            await RefreshAsync();
            Status = $"Duplicated to {id:D}.";
        }
        catch (Exception ex) { Status = $"Duplicate failed: {ex.Message}"; }
    }

    private static string Sanitize(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Replace(' ', '_');
    }
}
