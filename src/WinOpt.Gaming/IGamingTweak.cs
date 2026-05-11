using WinOpt.Core.Models;

namespace WinOpt.Gaming;

/// <summary>
/// One tunable on the system that affects gaming responsiveness. Each tweak owns its registry/file
/// surface — it knows how to read its current state, what value it would recommend, and how to apply
/// that recommendation. Tweaks must NEVER throw on read; they should report missing values as "absent"
/// and let the orchestrator decide whether to apply or skip.
/// </summary>
public interface IGamingTweak
{
    string Id { get; }
    string Title { get; }
    string Description { get; }
    string Rationale { get; }
    GamingCategory Category { get; }
    SafetyLevel Safety { get; }
    bool RequiresReboot { get; }

    TweakReading Read();
    TweakAction? Recommend(HardwareProfile hardware);
    void Apply(TweakAction action);
}

/// <summary>Implemented by tweaks that can measure the optimal value on this specific machine.</summary>
public interface ITestableTweak
{
    Task<TweakTestResult> TestAsync(
        TestOptions options,
        IProgress<TweakTestProgress>? progress,
        CancellationToken cancellationToken);
}
