using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;

namespace WinOpt.Infrastructure.Generation;

/// <summary>
/// Orchestrates the end-to-end "create + apply" workflow safely:
/// <list type="number">
///   <item>Snapshots all existing schemes to a timestamped backup folder.</item>
///   <item>Duplicates the chosen base scheme so the new plan is independent.</item>
///   <item>Walks the generator's deltas and writes each AC/DC value.</item>
///   <item>Optionally activates the new plan.</item>
/// </list>
/// On any failure mid-apply, the partially-configured plan is left in place (and reported via <see cref="PlanApplicationResult"/>);
/// the system's current active plan is unchanged because activation is the final step. Roll-back is via the backup folder.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class PlanApplicationService
{
    private readonly IPlanGenerator _generator;
    private readonly IPowerPlanService _plans;
    private readonly IPlanBackupService _backups;
    private readonly ILogger<PlanApplicationService> _logger;

    public PlanApplicationService(
        IPlanGenerator generator,
        IPowerPlanService plans,
        IPlanBackupService backups,
        ILogger<PlanApplicationService> logger)
    {
        _generator = generator;
        _plans = plans;
        _backups = backups;
        _logger = logger;
    }

    public string DefaultBackupRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinOpt", "Backups");

    public async Task<PlanApplicationResult> GenerateAndApplyAsync(
        ProfileIntent intent,
        HardwareProfile profile,
        GenerationOptions? options = null,
        bool activate = true,
        CancellationToken cancellationToken = default)
    {
        var backupFolder = await _backups.BackupAllAsync(DefaultBackupRoot, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Pre-apply backup written to {Folder}", backupFolder);

        var generated = _generator.Generate(intent, profile, options);

        Guid newPlanId;
        try
        {
            newPlanId = await _plans.DuplicateAsync(
                generated.BasePlanGuid,
                generated.Name,
                generated.Description,
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to duplicate base scheme {Base} for intent {Intent}.", generated.BasePlanGuid, intent);
            return new PlanApplicationResult(
                Success: false,
                NewPlanId: Guid.Empty,
                AppliedCount: 0,
                SkippedCount: 0,
                FailedCount: generated.Deltas.Count,
                BackupFolder: backupFolder,
                Generated: generated,
                Errors: new[] { ex.Message });
        }

        int applied = 0, skipped = 0, failed = 0;
        var errors = new List<string>();
        foreach (var delta in generated.Deltas)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var ok = await _plans.ApplySettingAsync(
                    newPlanId,
                    delta.SubgroupGuid,
                    delta.SettingGuid,
                    delta.AcValue,
                    delta.DcValue,
                    cancellationToken).ConfigureAwait(false);
                if (ok) applied++; else skipped++;
            }
            catch (Exception ex)
            {
                failed++;
                var msg = $"{delta.FriendlyName}: {ex.Message}";
                errors.Add(msg);
                _logger.LogWarning("Failed to apply '{Name}' ({Subgroup}/{Setting}): {Message}",
                    delta.FriendlyName, delta.SubgroupGuid, delta.SettingGuid, ex.Message);
            }
        }

        if (activate)
        {
            try { await _plans.SetActiveAsync(newPlanId, cancellationToken).ConfigureAwait(false); }
            catch (Exception ex)
            {
                errors.Add($"Activate plan: {ex.Message}");
                _logger.LogError(ex, "Plan applied but activation failed.");
            }
        }

        var result = new PlanApplicationResult(
            Success: failed == 0,
            NewPlanId: newPlanId,
            AppliedCount: applied,
            SkippedCount: skipped,
            FailedCount: failed,
            BackupFolder: backupFolder,
            Generated: generated,
            Errors: errors);

        _logger.LogInformation("Plan {PlanId} applied: {Applied} settings, {Skipped} skipped, {Failed} failed.",
            newPlanId, applied, skipped, failed);
        return result;
    }
}

public sealed record PlanApplicationResult(
    bool Success,
    Guid NewPlanId,
    int AppliedCount,
    int SkippedCount,
    int FailedCount,
    string BackupFolder,
    GeneratedPlan Generated,
    IReadOnlyList<string> Errors);
