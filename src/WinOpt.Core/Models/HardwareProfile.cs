namespace WinOpt.Core.Models;

/// <summary>Top-level snapshot of all detected hardware and OS facts that drive plan generation.</summary>
public sealed record HardwareProfile(
    CpuInfo Cpu,
    IReadOnlyList<GpuInfo> Gpus,
    MemoryInfo Memory,
    IReadOnlyList<StorageInfo> Storage,
    BatteryInfo? Battery,
    OsInfo Os,
    DateTimeOffset CapturedAt)
{
    public bool IsLaptop => Battery is not null;

    public bool HasDiscreteGpu => Gpus.Any(g => g.Kind == GpuKind.Discrete);

    public bool HasHybridCpu => Cpu.PerformanceCoreCount > 0 && Cpu.EfficiencyCoreCount > 0;
}
