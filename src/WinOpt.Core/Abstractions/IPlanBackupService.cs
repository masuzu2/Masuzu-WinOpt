using WinOpt.Core.Models;

namespace WinOpt.Core.Abstractions;

/// <summary>Exports every existing scheme to a timestamped folder so changes can be rolled back.</summary>
public interface IPlanBackupService
{
    /// <summary>Snapshots every scheme on the system to a new backup folder under <paramref name="rootDirectory"/>. Returns the folder path.</summary>
    Task<string> BackupAllAsync(string rootDirectory, CancellationToken cancellationToken = default);

    /// <summary>Restores all <c>.pow</c> files found under <paramref name="backupDirectory"/>. Existing schemes are NOT touched — only the backed-up GUIDs are re-imported.</summary>
    Task<IReadOnlyList<Guid>> RestoreAsync(string backupDirectory, CancellationToken cancellationToken = default);

    /// <summary>Lists existing backups under <paramref name="rootDirectory"/>, newest first.</summary>
    IReadOnlyList<BackupInfo> List(string rootDirectory);
}

public sealed record BackupInfo(string Directory, DateTimeOffset CreatedAt, int PlanCount);
