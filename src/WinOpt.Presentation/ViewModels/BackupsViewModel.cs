using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WinOpt.App.Services;
using WinOpt.Core.Abstractions;
using WinOpt.Infrastructure.Generation;

namespace WinOpt.App.ViewModels;

public partial class BackupsViewModel : ObservableObject
{
    private readonly IPlanBackupService _backups;
    private readonly MainWindowViewModel _shell;
    private readonly IDialogService _dialogs;
    private readonly ILogger<BackupsViewModel> _logger;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _status;
    [ObservableProperty] private BackupRow? _selected;

    public ObservableCollection<BackupRow> Backups { get; } = new();

    public string BackupRoot { get; }

    public BackupsViewModel(
        IPlanBackupService backups,
        PlanApplicationService appService,
        MainWindowViewModel shell,
        IDialogService dialogs,
        ILogger<BackupsViewModel> logger)
    {
        _backups = backups;
        _shell = shell;
        _dialogs = dialogs;
        _logger = logger;
        BackupRoot = appService.DefaultBackupRoot;
        Refresh();
    }

    [RelayCommand]
    public void Refresh()
    {
        Backups.Clear();
        try
        {
            foreach (var b in _backups.List(BackupRoot))
            {
                Backups.Add(new BackupRow(b.Directory, b.CreatedAt, b.PlanCount));
            }
            Status = Backups.Count == 0 ? "No backups yet." : $"{Backups.Count} backup(s).";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Backup list failed.");
            Status = $"List failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task SnapshotAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var folder = await _backups.BackupAllAsync(BackupRoot);
            Status = $"Snapshot saved to {folder}";
            Refresh();
        }
        catch (Exception ex) { Status = $"Snapshot failed: {ex.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task RestoreAsync(BackupRow? row)
    {
        if (row is null) return;

        if (!_dialogs.ConfirmYesNo(
            "Confirm restore",
            $"Re-import all {row.PlanCount} plan(s) from\n\n{row.Directory}\n\ninto Windows? Existing schemes with the same GUID are overwritten.",
            DialogSeverity.Question))
        {
            return;
        }

        IsBusy = true;
        try
        {
            var restored = await _backups.RestoreAsync(row.Directory);
            Status = $"Restored {restored.Count} plan(s).";
            await _shell.RefreshActivePlanAsync();
        }
        catch (Exception ex) { Status = $"Restore failed: {ex.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void OpenFolder(BackupRow? row)
    {
        var path = row?.Directory ?? BackupRoot;
        if (!Directory.Exists(path)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }
}

public sealed record BackupRow(string Directory, DateTimeOffset CreatedAt, int PlanCount);
