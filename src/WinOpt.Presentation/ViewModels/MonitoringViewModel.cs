using System.Collections.ObjectModel;
using System.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using WinOpt.Monitoring;

namespace WinOpt.App.ViewModels;

/// <summary>
/// Subscribes to <see cref="IMonitoringService.SnapshotReady"/> and maintains ring-buffer histories per metric
/// for sparkline binding. All updates marshalled to the UI thread via the captured <see cref="SynchronizationContext"/>.
/// </summary>
public partial class MonitoringViewModel : ObservableObject, IDisposable
{
    private const int HistoryLength = 120;        // ~60 s at 500 ms per tick
    private readonly IMonitoringService _service;
    private readonly ILogger<MonitoringViewModel> _logger;
    private readonly SynchronizationContext _ui;

    [ObservableProperty] private MonitoringSnapshot? _latest;
    [ObservableProperty] private bool _isSensorsAvailable;
    [ObservableProperty] private int _coreCount;

    // Sparkline arrays — re-assigned every tick to trigger property-changed binding.
    [ObservableProperty] private double[] _cpuHistory   = new double[HistoryLength];
    [ObservableProperty] private double[] _cpuTempHistory  = new double[HistoryLength];
    [ObservableProperty] private double[] _gpuHistory   = new double[HistoryLength];
    [ObservableProperty] private double[] _gpuTempHistory  = new double[HistoryLength];
    [ObservableProperty] private double[] _ramHistory   = new double[HistoryLength];
    [ObservableProperty] private double[] _jitterHistory= new double[HistoryLength];

    public ObservableCollection<CoreLoad> PerCoreLoads { get; } = new();

    // Internal ring buffers
    private readonly double[] _cpuBuf    = new double[HistoryLength];
    private readonly double[] _cpuTempBuf = new double[HistoryLength];
    private readonly double[] _gpuBuf    = new double[HistoryLength];
    private readonly double[] _gpuTempBuf = new double[HistoryLength];
    private readonly double[] _ramBuf    = new double[HistoryLength];
    private readonly double[] _jitterBuf = new double[HistoryLength];
    private int _pos;

    public MonitoringViewModel(IMonitoringService service, ILogger<MonitoringViewModel> logger)
    {
        _service = service;
        _logger = logger;
        _ui = SynchronizationContext.Current ?? new SynchronizationContext();
        CoreCount = Environment.ProcessorCount;
        for (int i = 0; i < CoreCount; i++) PerCoreLoads.Add(new CoreLoad(i));

        _service.SnapshotReady += OnSnapshot;
        if (!_service.IsRunning) _service.Start();
        IsSensorsAvailable = _service.SensorsAvailable;
    }

    private void OnSnapshot(object? sender, MonitoringSnapshot snap)
    {
        // Buffer updates happen on the monitoring worker thread; array swap + observable notify must happen on UI thread.
        _ui.Post(_ => Apply(snap), null);
    }

    private void Apply(MonitoringSnapshot snap)
    {
        Latest = snap;
        IsSensorsAvailable = _service.SensorsAvailable;

        // Ring-buffer push: write at _pos, increment, wrap.
        _cpuBuf[_pos]     = snap.CpuPercent;
        _cpuTempBuf[_pos] = snap.CpuTempC ?? 0;
        _gpuBuf[_pos]     = snap.GpuPercent ?? 0;
        _gpuTempBuf[_pos] = snap.GpuTempC ?? 0;
        _ramBuf[_pos]     = snap.RamPercent;
        _jitterBuf[_pos]  = Math.Min(5000, snap.SchedulerJitterUs);  // clip to 5 ms for stable chart range
        _pos = (_pos + 1) % HistoryLength;

        CpuHistory     = Rotate(_cpuBuf, _pos);
        CpuTempHistory = Rotate(_cpuTempBuf, _pos);
        GpuHistory     = Rotate(_gpuBuf, _pos);
        GpuTempHistory = Rotate(_gpuTempBuf, _pos);
        RamHistory     = Rotate(_ramBuf, _pos);
        JitterHistory  = Rotate(_jitterBuf, _pos);

        // Per-core bars
        for (int i = 0; i < PerCoreLoads.Count && i < snap.PerCorePercent.Count; i++)
        {
            PerCoreLoads[i].Load = snap.PerCorePercent[i];
        }
    }

    private static double[] Rotate(double[] buf, int start)
    {
        var arr = new double[buf.Length];
        for (int i = 0; i < buf.Length; i++)
            arr[i] = buf[(start + i) % buf.Length];
        return arr;
    }

    public void Dispose()
    {
        _service.SnapshotReady -= OnSnapshot;
    }
}

public partial class CoreLoad : ObservableObject
{
    public int Index { get; }
    [ObservableProperty] private double _load;
    public CoreLoad(int index) => Index = index;
}
