namespace WinOpt.Gaming;

/// <summary>Bucket used to group tweaks in the UI.</summary>
public enum GamingCategory
{
    Scheduling,
    Multimedia,
    Network,
    Power,
    Graphics,
    Memory,
    Input,
    Cleanup,
    PerGame,
}

public static class GamingCategoryNames
{
    public static string Title(this GamingCategory c) => c switch
    {
        GamingCategory.Scheduling => "CPU scheduling",
        GamingCategory.Multimedia => "Multimedia",
        GamingCategory.Network => "Network",
        GamingCategory.Power => "Power",
        GamingCategory.Graphics => "Graphics",
        GamingCategory.Memory => "Memory",
        GamingCategory.Input => "Input",
        GamingCategory.Cleanup => "Windows Debloat",
        GamingCategory.PerGame => "Per-game profiles",
        _ => c.ToString(),
    };

    public static int Order(this GamingCategory c) => c switch
    {
        GamingCategory.Scheduling => 0,
        GamingCategory.Multimedia => 1,
        GamingCategory.Graphics => 2,
        GamingCategory.Network => 3,
        GamingCategory.Power => 4,
        GamingCategory.Memory => 5,
        GamingCategory.Input => 6,
        GamingCategory.Cleanup => 7,
        GamingCategory.PerGame => 8,
        _ => 100,
    };
}

/// <summary>Current state of a tweak as read from the system.</summary>
public sealed record TweakReading(
    string CurrentValueDisplay,
    string CurrentValueTechnical,
    bool IsAtRecommended,
    bool IsAbsent);

/// <summary>A concrete change the tweak wants to perform.</summary>
public sealed record TweakAction(
    string TargetValueDisplay,
    string TargetValueTechnical,
    string Reason);

/// <summary>Result of running a tweak's on-machine test.</summary>
public sealed record TweakTestResult(
    string BestValueDisplay,
    string BestValueTechnical,
    object BestRawValue,
    object OriginalRawValue,
    int RoundsPerCandidate,
    TimeSpan TotalDuration,
    IReadOnlyList<TestCandidate> Candidates);

/// <summary>
/// One candidate's aggregated test result. We track several statistics so the UI can show variance —
/// gaming-relevant scheduler tests are noisy enough that a single sample is misleading.
/// </summary>
public sealed record TestCandidate(
    string ValueDisplay,
    string Description,
    int SampleCount,
    double Median,
    double Mean,
    double TrimmedMean,    // mean after dropping top/bottom 10% — robust to outlier samples
    double StdDev,
    double CoefficientOfVariation, // StdDev / Mean — relative noise level
    double Min,
    double Max,
    string ScoreUnit,
    bool IsCurrentSystem,
    bool IsRecommended);

public sealed record TweakTestProgress(
    int Round,
    int TotalRounds,
    int CompletedSamples,
    int TotalSamples,
    string CurrentLabel)
{
    public double Fraction => TotalSamples == 0 ? 0 : (double)CompletedSamples / TotalSamples;
}

/// <summary>Knobs for how rigorous the tester should be. <see cref="Heavy"/> is the default.</summary>
public sealed record TestOptions(int Rounds, int MeasurementMs, int SettleMs)
{
    /// <summary>50 rounds × 500 ms measurement × 150 ms settle = ~4 minutes total. Statistically robust.</summary>
    public static TestOptions Heavy => new(Rounds: 50, MeasurementMs: 500, SettleMs: 150);

    /// <summary>Light single-pass test, ~13 s total. Useful for quick sanity checks.</summary>
    public static TestOptions Quick => new(Rounds: 1, MeasurementMs: 1500, SettleMs: 500);
}
