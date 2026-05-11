namespace WinOpt.Core.Models;

/// <summary>The output of <c>IPlanGenerator</c>: a name, an intent, and the concrete deltas to apply.</summary>
public sealed record GeneratedPlan(
    string Name,
    string Description,
    ProfileIntent Intent,
    Guid BasePlanGuid,
    IReadOnlyList<PowerSettingDelta> Deltas,
    HardwareProfile SourceProfile);
