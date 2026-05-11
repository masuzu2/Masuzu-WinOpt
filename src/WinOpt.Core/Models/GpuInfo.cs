namespace WinOpt.Core.Models;

public sealed record GpuInfo(
    string Name,
    string Vendor,
    GpuKind Kind,
    ulong AdapterRamBytes,
    string? DriverVersion,
    DateTimeOffset? DriverDate,
    string? VideoProcessor);

public enum GpuKind { Unknown, Integrated, Discrete, Virtual }
