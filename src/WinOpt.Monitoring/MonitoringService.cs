using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using WinOpt.Monitoring.Sources;

namespace WinOpt.Monitoring;

/// <summary>
/// Combines all data sources and ticks at ~2 Hz on a dedicated background thread. Raises
/// <see cref="SnapshotReady"/> with the assembled <see cref="MonitoringSnapshot"/> after each successful tick.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MonitoringService : IMonitoringService, IDisposable
{
    private readonly ILogger<MonitoringService> _logger;
    private readonly PerfCounterSource _perf;
    private readonly HardwareSensorSource _sensors;
    private readonly JitterProbe _jitter;

    private Thread? _worker;
    private CancellationTokenSource? _cts;
    private MonitoringSnapshot? _latest;
    private readonly object _startLock = new();

    public bool IsRunning => _worker is { IsAlive: true };
    public bool SensorsAvailable { get; private set; }
    public MonitoringSnapshot? Latest => _latest;
    public event EventHandler<MonitoringSnapshot>? SnapshotReady;

    public TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(500);

    public MonitoringService(ILogger<MonitoringService> logger)
    {
        _logger = logger;
        _perf = new PerfCounterSource(logger);
        _sensors = new HardwareSensorSource(logger);
        _jitter = new JitterProbe();
    }

    public void Start()
    {
        lock (_startLock)
        {
            if (IsRunning) return;
            SensorsAvailable = _sensors.TryOpen();
            _cts = new CancellationTokenSource();
            _worker = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "WinOpt.Monitoring",
                Priority = ThreadPriority.BelowNormal,
            };
            _worker.Start();
            _logger.LogInformation("MonitoringService started (interval={Ms} ms, sensors={Sensors}).",
                Interval.TotalMilliseconds, SensorsAvailable);
        }
    }

    private void WorkerLoop()
    {
        var ct = _cts!.Token;
        while (!ct.IsCancellationRequested)
        {
            var tickWatch = Stopwatch.StartNew();
            try
            {
                var readings = new HardwareReadings();
                _perf.Sample(readings);
                _sensors.Sample(readings);
                readings.SchedulerJitterUs = _jitter.SampleMicros();

                var snap = readings.ToSnapshot();
                _latest = snap;

                // Invoke subscribers — exceptions in one subscriber must not break the tick.
                var handler = SnapshotReady;
                if (handler is not null)
                {
                    foreach (var d in handler.GetInvocationList())
                    {
                        try { ((EventHandler<MonitoringSnapshot>)d).Invoke(this, snap); }
                        catch (Exception ex) { _logger.LogWarning(ex, "Subscriber threw."); }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Monitoring tick failed.");
            }
            tickWatch.Stop();

            int wait = (int)Math.Max(0, Interval.TotalMilliseconds - tickWatch.ElapsedMilliseconds);
            if (wait > 0)
            {
                try { Task.Delay(wait, ct).Wait(ct); }
                catch (OperationCanceledException) { break; }
            }
        }
        _logger.LogInformation("MonitoringService worker thread exiting.");
    }

    public void Stop()
    {
        lock (_startLock)
        {
            _cts?.Cancel();
            _worker?.Join(TimeSpan.FromSeconds(2));
            _worker = null;
        }
    }

    public void Dispose()
    {
        Stop();
        _perf.Dispose();
        _sensors.Dispose();
        _cts?.Dispose();
    }
}
