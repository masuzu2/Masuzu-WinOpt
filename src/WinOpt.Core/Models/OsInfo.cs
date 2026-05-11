namespace WinOpt.Core.Models;

public sealed record OsInfo(
    string Caption,
    string Version,
    string BuildNumber,
    string Architecture,
    ulong TotalVisibleMemoryBytes,
    bool IsServer,
    string ComputerName,
    bool RunningAsAdministrator);
