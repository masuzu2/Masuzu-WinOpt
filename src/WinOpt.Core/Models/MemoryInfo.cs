namespace WinOpt.Core.Models;

public sealed record MemoryInfo(
    ulong TotalBytes,
    int ModuleCount,
    int ConfiguredClockMHz,
    int MaxClockMHz,
    string? FormFactor,
    IReadOnlyList<MemoryModule> Modules);

public sealed record MemoryModule(
    string Manufacturer,
    string PartNumber,
    ulong CapacityBytes,
    int ConfiguredClockMHz,
    int SpeedMHz,
    string? FormFactor,
    string? BankLabel);
