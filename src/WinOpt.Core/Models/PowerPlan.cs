namespace WinOpt.Core.Models;

/// <summary>A Windows power scheme (corresponds to one GUID under HKLM\...\Power\User\PowerSchemes).</summary>
public sealed class PowerPlan
{
    public required Guid Id { get; init; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; }

    /// <summary>Subgroup -> setting -> values. Populated on demand by <c>IPowerPlanService.LoadSettingsAsync</c>.</summary>
    public Dictionary<Guid, Dictionary<Guid, PowerSettingValues>> Settings { get; }
        = new();

    public override string ToString() => $"{Name} ({Id:D}{(IsActive ? ", active" : "")})";
}

/// <summary>AC + DC index values for a single setting (powercfg uses 32-bit unsigned indices).</summary>
public readonly record struct PowerSettingValues(uint AcIndex, uint DcIndex);
