using WinOpt.Core.Models;

namespace WinOpt.Core.Tuning;

/// <summary>
/// A single setting whose value is candidate-driven: it has a fixed list of possible values and a
/// way to write/read each one. The <see cref="AutoTuneEngine"/> sweeps the candidates under benchmark
/// load to find the empirically-best value for THIS machine.
/// </summary>
public interface ITunable
{
    /// <summary>Stable identifier (used for logging + result keying).</summary>
    string Id { get; }

    /// <summary>Short human title (e.g. "System Responsiveness").</summary>
    string Title { get; }

    /// <summary>Short description shown in the progress UI.</summary>
    string Description { get; }

    /// <summary>Candidates the engine will sweep through. Order matters only for display — the
    /// engine shuffles internally per round.</summary>
    IReadOnlyList<TunableCandidate> Candidates { get; }

    /// <summary>Settle delay between writing the candidate and starting the benchmark probe.
    /// Power-plan settings need longer settle (~500 ms) than registry writes (~150 ms).</summary>
    int SettleMs { get; }

    /// <summary>Does this tunable make sense on this hardware? Hybrid-only tunables return false on non-hybrid CPUs.</summary>
    bool IsApplicable(HardwareProfile hardware);

    /// <summary>Called once before any candidate writes — gives the tunable a chance to cache state
    /// (e.g. active power plan GUID) and remember the original value for restore on cancellation.</summary>
    Task BeginSweepAsync(CancellationToken cancellationToken);

    /// <summary>Writes the value at the given candidate index. The engine will wait <see cref="SettleMs"/> ms
    /// after this returns before running the probe.</summary>
    Task ApplyCandidateAsync(int candidateIndex, CancellationToken cancellationToken);

    /// <summary>Restores the value that was in place when <see cref="BeginSweepAsync"/> was called.
    /// Called on cancellation or if the engine wants a clean baseline before applying the winner.</summary>
    Task RestoreOriginalAsync(CancellationToken cancellationToken);

    /// <summary>Final write — applies the candidate at the given index permanently and ends the sweep.</summary>
    Task FinalizeWinnerAsync(int candidateIndex, CancellationToken cancellationToken);
}

/// <summary>One option that the engine will try and score.</summary>
public sealed record TunableCandidate(
    string Display,
    string Description,
    object Value);

/// <summary>Aggregated benchmark results for one candidate after all rounds.</summary>
public sealed record TunableCandidateScore(
    int CandidateIndex,
    string Display,
    int SampleCount,
    double TrimmedMean,
    double Median,
    double Mean,
    double StdDev,
    double Min,
    double Max,
    double CoefficientOfVariation,
    bool IsWinner);

/// <summary>End-of-sweep summary for one tunable.</summary>
public sealed record TunableSweepResult(
    string TunableId,
    string TunableTitle,
    int WinnerIndex,
    string WinnerDisplay,
    double WinnerTrimmedMean,
    double WorstTrimmedMean,
    double GainPctOverWorst,
    IReadOnlyList<TunableCandidateScore> Scores,
    TimeSpan Duration);
