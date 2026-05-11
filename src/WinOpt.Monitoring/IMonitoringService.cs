namespace WinOpt.Monitoring;

/// <summary>
/// Background service that samples system metrics at a fixed cadence (default 2 Hz) and raises
/// <see cref="SnapshotReady"/> on a worker thread. Consumers must marshal back to the UI thread themselves.
/// </summary>
public interface IMonitoringService
{
    /// <summary>True once Start() has run and the worker thread is alive.</summary>
    bool IsRunning { get; }

    /// <summary>True if LibreHardwareMonitor opened successfully (temp/power/clock data available).</summary>
    bool SensorsAvailable { get; }

    /// <summary>Most recent snapshot. Null until first tick completes.</summary>
    MonitoringSnapshot? Latest { get; }

    /// <summary>Raised on the worker thread for each successful tick.</summary>
    event EventHandler<MonitoringSnapshot> SnapshotReady;

    void Start();
    void Stop();
}
