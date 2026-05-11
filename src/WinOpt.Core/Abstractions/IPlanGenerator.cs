using WinOpt.Core.Models;

namespace WinOpt.Core.Abstractions;

/// <summary>Translates an optimization intent + hardware profile into a concrete set of power deltas.</summary>
public interface IPlanGenerator
{
    /// <summary>Produces the deltas for <paramref name="intent"/> tuned to <paramref name="profile"/>.</summary>
    GeneratedPlan Generate(ProfileIntent intent, HardwareProfile profile, GenerationOptions? options = null);
}

public sealed record GenerationOptions(
    bool IncludeAdvancedSafetyLevel = false,
    bool TargetBatterySide = true,
    string? CustomNameSuffix = null);
