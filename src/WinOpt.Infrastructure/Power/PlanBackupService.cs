using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;

namespace WinOpt.Infrastructure.Power;

/// <summary>
/// Backs every existing scheme up to a timestamped folder so that the user can roll back any optimization.
/// Restore is non-destructive: it imports the backed-up <c>.pow</c> files (Windows assigns the original GUIDs)
/// without touching schemes that already exist on the system.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class PlanBackupService : IPlanBackupService
{
    private readonly IPowerPlanService _plans;
    private readonly ILogger<PlanBackupService> _logger;
    private static readonly char[] InvalidNameChars = Path.GetInvalidFileNameChars();

    public PlanBackupService(IPowerPlanService plans, ILogger<PlanBackupService> logger)
    {
        _plans = plans;
        _logger = logger;
    }

    public async Task<string> BackupAllAsync(string rootDirectory, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory)) throw new ArgumentException("Root directory required.", nameof(rootDirectory));
        Directory.CreateDirectory(rootDirectory);

        var stamp = DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss");
        var folder = Path.Combine(rootDirectory, $"backup-{stamp}");
        Directory.CreateDirectory(folder);

        var plans = await _plans.ListAsync(cancellationToken).ConfigureAwait(false);
        var manifest = new List<string>(plans.Count + 2)
        {
            $"# WinOpt power-scheme backup {stamp}",
            $"# {plans.Count} schemes",
        };

        foreach (var plan in plans)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var safe = SanitizeFileName(plan.Name);
            var file = Path.Combine(folder, $"{safe}_{plan.Id:D}.pow");
            await _plans.ExportAsync(plan.Id, file, cancellationToken).ConfigureAwait(false);
            manifest.Add($"{plan.Id:D}\t{plan.Name}\t{Path.GetFileName(file)}{(plan.IsActive ? "\tACTIVE" : "")}");
        }

        await File.WriteAllLinesAsync(Path.Combine(folder, "manifest.txt"), manifest, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Backed up {Count} schemes to {Folder}.", plans.Count, folder);
        return folder;
    }

    public async Task<IReadOnlyList<Guid>> RestoreAsync(string backupDirectory, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(backupDirectory))
            throw new DirectoryNotFoundException($"Backup folder not found: {backupDirectory}");

        var restored = new List<Guid>();
        foreach (var file in Directory.EnumerateFiles(backupDirectory, "*.pow"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var guid = await _plans.ImportAsync(file, cancellationToken).ConfigureAwait(false);
                restored.Add(guid);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to restore {File}; continuing with remaining files.", file);
            }
        }
        _logger.LogInformation("Restored {Count} scheme(s) from {Folder}.", restored.Count, backupDirectory);
        return restored;
    }

    public IReadOnlyList<BackupInfo> List(string rootDirectory)
    {
        if (!Directory.Exists(rootDirectory)) return Array.Empty<BackupInfo>();

        var list = new List<BackupInfo>();
        foreach (var dir in Directory.EnumerateDirectories(rootDirectory, "backup-*"))
        {
            var info = new DirectoryInfo(dir);
            int powCount = info.EnumerateFiles("*.pow").Count();
            list.Add(new BackupInfo(dir, new DateTimeOffset(info.CreationTime), powCount));
        }
        return list.OrderByDescending(b => b.CreatedAt).ToList();
    }

    private static string SanitizeFileName(string name)
    {
        Span<char> buf = stackalloc char[name.Length];
        for (int i = 0; i < name.Length; i++)
        {
            buf[i] = Array.IndexOf(InvalidNameChars, name[i]) >= 0 ? '_' : name[i];
        }
        return new string(buf).Trim().Replace(' ', '_');
    }
}
