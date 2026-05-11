using WinOpt.Core.Models;

namespace WinOpt.Core.Abstractions;

/// <summary>High-level operations on the system's Windows power schemes.</summary>
public interface IPowerPlanService
{
    /// <summary>All schemes registered in HKLM\...\PowerSchemes. Cheap; doesn't load per-setting values.</summary>
    Task<IReadOnlyList<PowerPlan>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>GUID of the currently active scheme (matches <c>powercfg /getactivescheme</c>).</summary>
    Task<Guid> GetActiveAsync(CancellationToken cancellationToken = default);

    /// <summary>Sets the active scheme.</summary>
    Task SetActiveAsync(Guid planId, CancellationToken cancellationToken = default);

    /// <summary>Duplicates an existing scheme. Returns the new plan's GUID. Renames it to <paramref name="newName"/> if provided.</summary>
    Task<Guid> DuplicateAsync(Guid sourcePlanId, string? newName = null, string? newDescription = null, CancellationToken cancellationToken = default);

    /// <summary>Deletes a scheme. Refuses to delete the active scheme.</summary>
    Task DeleteAsync(Guid planId, CancellationToken cancellationToken = default);

    /// <summary>Renames a scheme (Windows name + optional description).</summary>
    Task RenameAsync(Guid planId, string newName, string? newDescription = null, CancellationToken cancellationToken = default);

    /// <summary>Loads the full set of subgroup/setting values for <paramref name="planId"/> by parsing <c>powercfg /query</c>.</summary>
    Task LoadSettingsAsync(PowerPlan plan, CancellationToken cancellationToken = default);

    /// <summary>Writes an AC + DC value pair for one setting. Skipped settings (returns false) typically indicate the setting isn't surfaced on this build.</summary>
    Task<bool> ApplySettingAsync(Guid planId, Guid subgroupGuid, Guid settingGuid, uint acValue, uint dcValue, CancellationToken cancellationToken = default);

    /// <summary>Exports a scheme to a <c>.pow</c> file at <paramref name="filePath"/>.</summary>
    Task ExportAsync(Guid planId, string filePath, CancellationToken cancellationToken = default);

    /// <summary>Imports a <c>.pow</c> file. Returns the GUID assigned to the imported scheme.</summary>
    Task<Guid> ImportAsync(string filePath, CancellationToken cancellationToken = default);
}
