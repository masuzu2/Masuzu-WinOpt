namespace WinOpt.Benchmarks;

/// <summary>
/// One isolated workload that produces a numeric score. Implementations should be deterministic enough
/// to be useful for before/after comparison but realistic enough to reflect actual system behavior — that
/// means using SIMD where the JIT would (memory bandwidth), file-system level I/O (storage), and so on,
/// not synthetic toy loops.
/// </summary>
public interface IBenchmark
{
    /// <summary>Stable identifier — used as the key when looking up previous results.</summary>
    string Id { get; }

    /// <summary>Display name for the UI.</summary>
    string Name { get; }

    /// <summary>One-sentence description shown under the name.</summary>
    string Description { get; }

    /// <summary>Unit for the score (e.g. "Mops/s", "GB/s", "IOPS", "µs").</summary>
    string Unit { get; }

    /// <summary>If true, larger scores are better (throughput). If false, smaller is better (latency).</summary>
    bool HigherIsBetter { get; }

    /// <summary>Approximate runtime — used for the per-benchmark progress hint, not for timing.</summary>
    TimeSpan ExpectedDuration { get; }

    Task<BenchmarkResult> RunAsync(CancellationToken cancellationToken = default);
}
