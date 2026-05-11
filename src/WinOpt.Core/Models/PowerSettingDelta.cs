namespace WinOpt.Core.Models;

/// <summary>One concrete change the generator wants to apply to a plan, with the reasoning attached.</summary>
public sealed record PowerSettingDelta(
    Guid SubgroupGuid,
    Guid SettingGuid,
    string FriendlyName,
    uint AcValue,
    uint DcValue,
    string Rationale,
    SafetyLevel Safety);

public enum SafetyLevel
{
    /// <summary>Documented Microsoft setting, reversible, no stability impact.</summary>
    Safe,

    /// <summary>Reversible but may impact power draw, fan noise, or battery life.</summary>
    Moderate,

    /// <summary>Reversible but may affect stability on edge hardware — requires expert mode.</summary>
    Advanced,
}
