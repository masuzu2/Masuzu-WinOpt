namespace WinOpt.Benchmarks;

/// <summary>One benchmark's outcome.</summary>
public sealed record BenchmarkResult(
    string BenchmarkId,
    string Name,
    double Score,
    string Unit,
    bool HigherIsBetter,
    TimeSpan Duration,
    DateTimeOffset CompletedAt,
    string? Notes = null);

/// <summary>A full suite run, captured along with the system context (so the delta against another run is meaningful).</summary>
public sealed record BenchmarkRun(
    string Id,
    DateTimeOffset CompletedAt,
    string PowerPlanName,
    Guid PowerPlanId,
    string Cpu,
    string Os,
    bool RanAsAdmin,
    IReadOnlyList<BenchmarkResult> Results)
{
    /// <summary>Returns the result for a given benchmark id, or null if it wasn't in this run.</summary>
    public BenchmarkResult? FindResult(string benchmarkId)
        => Results.FirstOrDefault(r => r.BenchmarkId == benchmarkId);
}

/// <summary>Comparison between two benchmark results for the same benchmark id.</summary>
public sealed record BenchmarkDelta(BenchmarkResult Current, BenchmarkResult Baseline)
{
    /// <summary>Percentage change current vs baseline. Positive means "improved" — accounting for higher-is-better vs lower-is-better.</summary>
    public double ImprovementPct
    {
        get
        {
            if (Baseline.Score <= 0) return 0;
            var raw = (Current.Score - Baseline.Score) / Baseline.Score * 100.0;
            return Current.HigherIsBetter ? raw : -raw;
        }
    }

    public bool IsImproved => ImprovementPct > 0.5;
    public bool IsRegressed => ImprovementPct < -0.5;
}
