namespace WinOpt.Monitoring;

/// <summary>
/// One sample of the system's runtime state. Nullable fields indicate the sensor wasn't available
/// (e.g. CPU package temperature on a VM, or GPU sensors before LibreHardwareMonitor's driver loads).
/// </summary>
public sealed record MonitoringSnapshot(
    DateTimeOffset Timestamp,

    // CPU
    double CpuPercent,
    IReadOnlyList<double> PerCorePercent,
    double? CpuTempC,
    double? CpuPackagePowerW,
    double? CpuClockMHz,

    // GPU (first GPU only for now)
    double? GpuPercent,
    double? GpuTempC,
    double? GpuPowerW,
    double? GpuClockMHz,
    double? GpuMemoryUsedMB,

    // Memory
    ulong RamUsedBytes,
    ulong RamTotalBytes,

    // Disk
    double? DiskActivePercent,

    // Scheduler latency proxy — overshoot of Thread.Sleep(1) over 1 ms, in microseconds
    double SchedulerJitterUs)
{
    public double RamPercent => RamTotalBytes == 0 ? 0 : 100.0 * RamUsedBytes / RamTotalBytes;
}
