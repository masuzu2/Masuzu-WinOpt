namespace WinOpt.Core.Models;

public sealed record StorageInfo(
    string Model,
    string? SerialNumber,
    ulong SizeBytes,
    string InterfaceType,
    StorageMedia Media,
    int? Partitions,
    string? FirmwareRevision);

public enum StorageMedia { Unknown, Hdd, Ssd, Nvme }
