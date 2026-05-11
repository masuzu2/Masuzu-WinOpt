namespace WinOpt.Monitoring;

/// <summary>
/// Mutable accumulator that the various sources write into during a single tick. Converted to an
/// immutable <see cref="MonitoringSnapshot"/> at the end of the tick.
/// </summary>
internal sealed class HardwareReadings
{
    public double CpuPercent;
    public double[]? PerCorePercent;
    public double? CpuTempC;
    public double? CpuPackagePowerW;
    public double? CpuClockMHz;

    public double? GpuPercent;
    public double? GpuTempC;
    public double? GpuPowerW;
    public double? GpuClockMHz;
    public double? GpuMemoryUsedMB;

    public ulong RamUsedBytes;
    public ulong RamTotalBytes;

    public double? DiskActivePercent;

    public double SchedulerJitterUs;

    public MonitoringSnapshot ToSnapshot() => new(
        DateTimeOffset.UtcNow,
        CpuPercent,
        PerCorePercent ?? Array.Empty<double>(),
        CpuTempC, CpuPackagePowerW, CpuClockMHz,
        GpuPercent, GpuTempC, GpuPowerW, GpuClockMHz, GpuMemoryUsedMB,
        RamUsedBytes, RamTotalBytes,
        DiskActivePercent,
        SchedulerJitterUs);
}
