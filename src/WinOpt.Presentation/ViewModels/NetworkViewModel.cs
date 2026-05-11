using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WinOpt.App.Services;
using WinOpt.Infrastructure.Network;

namespace WinOpt.App.ViewModels;

public partial class NetworkViewModel : ObservableObject
{
    private readonly NetworkAdapterService _net;
    private readonly IDialogService _dialogs;
    private readonly ILogger<NetworkViewModel> _logger;

    public ObservableCollection<NetworkAdapterInfo> Adapters { get; } = new();
    public ObservableCollection<NetworkProfile> Profiles { get; }

    /// <summary>Adapter-Advanced tweaks bucketed by subsection (Offloads / Power &amp; Wake / RSS / Buffers / Misc).</summary>
    public ObservableCollection<TweakSubsectionGroup> AdapterGroups { get; } = new();
    /// <summary>Per-interface TCP tweaks bucketed by subsection (ACK Behavior, etc.).</summary>
    public ObservableCollection<TweakSubsectionGroup> InterfaceGroups { get; } = new();
    /// <summary>Global-stack tweaks bucketed by subsection (Throttling &amp; Latency / TCP/IP Core / DNS Cache / Global Offloads).</summary>
    public ObservableCollection<TweakSubsectionGroup> GlobalGroups { get; } = new();

    [ObservableProperty] private NetworkAdapterInfo? _selectedAdapter;
    [ObservableProperty] private string? _statusMessage;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _lastBackupPath;
    [ObservableProperty] private int _adapterCount;

    public NetworkViewModel(
        NetworkAdapterService net,
        IDialogService dialogs,
        ILogger<NetworkViewModel> logger)
    {
        _net = net;
        _dialogs = dialogs;
        _logger = logger;

        Profiles = new ObservableCollection<NetworkProfile>(NetworkProfiles.All);
        _ = ReloadAsync();
    }

    partial void OnSelectedAdapterChanged(NetworkAdapterInfo? value)
    {
        RefreshRowsForSelectedAdapter();
    }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var list = await Task.Run(() => _net.EnumerateActiveAdapters());

            Adapters.Clear();
            foreach (var a in list) Adapters.Add(a);
            AdapterCount = Adapters.Count;

            // Auto-select first connected adapter (or first if none connected).
            SelectedAdapter = Adapters.FirstOrDefault(a => a.IsConnected) ?? Adapters.FirstOrDefault();

            StatusMessage = list.Count == 0
                ? "No physical adapters found."
                : $"Found {list.Count} adapter(s). Selected: {SelectedAdapter?.ConnectionName ?? "—"}.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Network enumeration failed.");
            StatusMessage = $"Reload failed: {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    private void RefreshRowsForSelectedAdapter()
    {
        AdapterGroups.Clear();
        InterfaceGroups.Clear();
        GlobalGroups.Clear();
        if (SelectedAdapter is null) return;

        var states = _net.ReadAllTweakStates(SelectedAdapter);

        // Bucket by (Section, Subsection), preserving catalog order so the UI renders subsections
        // in the order their first member appears in NetworkTweakCatalog.All.
        var bySection = new Dictionary<NetworkTweakSection, Dictionary<string, List<NetworkTweakRow>>>();
        var subsectionOrder = new Dictionary<NetworkTweakSection, List<string>>();

        foreach (var s in states)
        {
            var row = new NetworkTweakRow(s.Def, s);
            if (!bySection.TryGetValue(s.Def.Section, out var bucket))
            {
                bucket = new Dictionary<string, List<NetworkTweakRow>>();
                bySection[s.Def.Section] = bucket;
                subsectionOrder[s.Def.Section] = new List<string>();
            }
            if (!bucket.TryGetValue(s.Def.Subsection, out var list))
            {
                list = new List<NetworkTweakRow>();
                bucket[s.Def.Subsection] = list;
                subsectionOrder[s.Def.Section].Add(s.Def.Subsection);
            }
            list.Add(row);
        }

        void Fill(NetworkTweakSection section, ObservableCollection<TweakSubsectionGroup> target)
        {
            if (!bySection.TryGetValue(section, out var bucket)) return;
            foreach (var name in subsectionOrder[section])
            {
                target.Add(new TweakSubsectionGroup(name, bucket[name]));
            }
        }

        Fill(NetworkTweakSection.AdapterAdvanced, AdapterGroups);
        Fill(NetworkTweakSection.PerInterfaceTcp, InterfaceGroups);
        Fill(NetworkTweakSection.GlobalStack,     GlobalGroups);
    }

    [RelayCommand]
    private void ApplyRow(NetworkTweakRow? row)
    {
        if (row is null || SelectedAdapter is null) return;
        var result = _net.ApplyTweak(SelectedAdapter, row.Def, row.SelectedOptionIndex);
        if (result.Success)
        {
            var fresh = _net.ReadTweakState(SelectedAdapter, row.Def);
            row.Update(fresh);
            StatusMessage = $"Applied {row.Def.Title} = {row.Def.Options[row.SelectedOptionIndex].Display}";
        }
        else
        {
            StatusMessage = $"Failed: {row.Def.Title} — {result.Error}";
        }
    }

    [RelayCommand]
    private void ApplyProfile(NetworkProfile? profile)
    {
        if (profile is null || SelectedAdapter is null) return;

        if (!_dialogs.ConfirmYesNo(
            $"Apply profile '{profile.Title}'?",
            $"{profile.Description}\n\nWinOpt will snapshot {SelectedAdapter.ConnectionName}'s registry first.\n\nApply now?",
            DialogSeverity.Question)) return;

        IsBusy = true;
        try
        {
            LastBackupPath = _net.Snapshot(SelectedAdapter);
            var outcome = _net.ApplyProfile(SelectedAdapter, profile);
            RefreshRowsForSelectedAdapter();
            StatusMessage = $"{profile.Title}: {outcome.SucceededCount} succeeded, {outcome.FailedCount} failed.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Apply profile failed.");
            StatusMessage = $"Apply profile failed: {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void ApplyAllRecommended()
    {
        if (SelectedAdapter is null) return;
        if (!_dialogs.ConfirmYesNo(
            "Apply every Recommended value?",
            $"For {SelectedAdapter.ConnectionName}: writes the catalog's Recommended option for every supported tweak. Backed up first.",
            DialogSeverity.Question)) return;

        IsBusy = true;
        try
        {
            LastBackupPath = _net.Snapshot(SelectedAdapter);
            var outcome = _net.ApplyAllRecommended(SelectedAdapter);
            RefreshRowsForSelectedAdapter();
            StatusMessage = $"Applied all recommended: {outcome.SucceededCount} succeeded, {outcome.FailedCount} failed.";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void Snapshot()
    {
        if (SelectedAdapter is null) return;
        try
        {
            LastBackupPath = _net.Snapshot(SelectedAdapter);
            StatusMessage = $"Backup written: {Path.GetFileName(LastBackupPath)}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Backup failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void RestoreBackup()
    {
        if (LastBackupPath is null) return;
        if (!_dialogs.ConfirmYesNo(
            "Restore last backup?",
            $"Re-import {Path.GetFileName(LastBackupPath)} via regedit /s? Adapter restart may be required for some properties to take effect.",
            DialogSeverity.Question)) return;
        try
        {
            _net.Restore(LastBackupPath);
            RefreshRowsForSelectedAdapter();
            StatusMessage = "Backup re-imported. Restart the adapter (or reboot) for some properties to take effect.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Restore failed: {ex.Message}";
        }
    }
}

/// <summary>One subsection within a section — used by the UI to render subsection-grouped tweak lists.</summary>
public sealed record TweakSubsectionGroup(string Header, IReadOnlyList<NetworkTweakRow> Rows);

/// <summary>UI wrapper around one tweak — exposes Current state + ComboBox-bindable SelectedOptionIndex.</summary>
public partial class NetworkTweakRow : ObservableObject
{
    public NetworkTweakDef Def { get; }

    [ObservableProperty] private int _selectedOptionIndex;
    [ObservableProperty] private int _currentOptionIndex;
    [ObservableProperty] private string? _currentRaw;
    [ObservableProperty] private bool _supported;

    public string CurrentDisplay
    {
        get
        {
            if (!Supported) return "(not supported on this adapter)";
            if (CurrentOptionIndex < 0) return $"(unknown: {CurrentRaw ?? "—"})";
            return Def.Options[CurrentOptionIndex].Display;
        }
    }
    public bool IsAtRecommended => Supported && CurrentOptionIndex == Def.RecommendedIndex;
    public string RecommendedDisplay => Def.Options[Def.RecommendedIndex].Display;

    public NetworkTweakRow(NetworkTweakDef def, NetworkTweakState state)
    {
        Def = def;
        Update(state);
    }

    public void Update(NetworkTweakState state)
    {
        Supported = state.Supported;
        CurrentOptionIndex = state.CurrentOptionIndex;
        CurrentRaw = state.CurrentRaw;
        SelectedOptionIndex = state.CurrentOptionIndex >= 0 ? state.CurrentOptionIndex : Def.RecommendedIndex;
        OnPropertyChanged(nameof(CurrentDisplay));
        OnPropertyChanged(nameof(IsAtRecommended));
    }
}
