namespace WinOpt.Core.Models;

/// <summary>CPU facts that drive processor-subgroup tuning decisions.</summary>
public sealed record CpuInfo(
    string Name,
    string Manufacturer,
    string Architecture,
    int PhysicalCores,
    int LogicalProcessors,
    int PerformanceCoreCount,
    int EfficiencyCoreCount,
    int NumaNodeCount,
    int L2CacheKB,
    int L3CacheKB,
    uint MaxClockMHz,
    bool HasSmt,
    bool HasAvx2,
    bool HasAvx512,
    string? SocketDesignation)
{
    public bool IsHybrid => PerformanceCoreCount > 0 && EfficiencyCoreCount > 0;

    /// <summary>Vendor tag used to pick vendor-specific defaults (Intel, AMD, ARM, etc.).</summary>
    public CpuVendor Vendor => Manufacturer switch
    {
        var m when m.Contains("Intel", StringComparison.OrdinalIgnoreCase) => CpuVendor.Intel,
        var m when m.Contains("AMD", StringComparison.OrdinalIgnoreCase) => CpuVendor.Amd,
        var m when m.Contains("Qualcomm", StringComparison.OrdinalIgnoreCase) => CpuVendor.Qualcomm,
        _ => CpuVendor.Unknown,
    };
}

public enum CpuVendor { Unknown, Intel, Amd, Qualcomm }
