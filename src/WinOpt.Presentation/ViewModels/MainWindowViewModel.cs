using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using WinOpt.Core.Abstractions;

namespace WinOpt.App.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly IPowerPlanService _plans;
    private readonly IHardwareAnalyzer _hardware;
    private readonly ILogger<MainWindowViewModel> _logger;

    [ObservableProperty] private string _activePlanName = "loading…";
    [ObservableProperty] private string _elevationStatus = "";

    public MainWindowViewModel(
        IPowerPlanService plans,
        IHardwareAnalyzer hardware,
        ILogger<MainWindowViewModel> logger)
    {
        _plans = plans;
        _hardware = hardware;
        _logger = logger;
    }

    public async Task InitializeAsync()
    {
        try
        {
            var profile = await _hardware.AnalyzeAsync();
            ElevationStatus = profile.Os.RunningAsAdministrator
                ? $"{profile.Os.Caption} (admin) • build {profile.Os.BuildNumber}"
                : $"{profile.Os.Caption} (NOT elevated — plan writes will fail)";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to read OS info for status bar.");
        }

        await RefreshActivePlanAsync();
    }

    public async Task RefreshActivePlanAsync()
    {
        try
        {
            var active = await _plans.GetActiveAsync();
            var list = await _plans.ListAsync();
            var match = list.FirstOrDefault(p => p.Id == active);
            ActivePlanName = match?.Name ?? active.ToString("D");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to refresh active plan.");
            ActivePlanName = "unavailable";
        }
    }
}
