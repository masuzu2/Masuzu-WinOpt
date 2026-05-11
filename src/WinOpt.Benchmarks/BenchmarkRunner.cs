using Microsoft.Extensions.Logging;

namespace WinOpt.Benchmarks;

/// <summary>
/// Runs a sequence of <see cref="IBenchmark"/>s and reports each result via <see cref="IProgress{T}"/> so the UI
/// can populate cards as they complete. Each benchmark gets its own try/catch so a single failing benchmark
/// doesn't break the whole suite.
/// </summary>
public sealed class BenchmarkRunner
{
    private readonly ILogger<BenchmarkRunner> _logger;
    public BenchmarkRunner(ILogger<BenchmarkRunner> logger) => _logger = logger;

    public async Task<IReadOnlyList<BenchmarkResult>> RunAsync(
        IReadOnlyList<IBenchmark> benchmarks,
        IProgress<BenchmarkProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<BenchmarkResult>(benchmarks.Count);
        for (int i = 0; i < benchmarks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bench = benchmarks[i];
            progress?.Report(new BenchmarkProgress(i, benchmarks.Count, bench.Id, bench.Name, null));

            try
            {
                _logger.LogInformation("Running benchmark {Id}…", bench.Id);
                var result = await bench.RunAsync(cancellationToken).ConfigureAwait(false);
                results.Add(result);
                progress?.Report(new BenchmarkProgress(i + 1, benchmarks.Count, bench.Id, bench.Name, result));
                _logger.LogInformation("Benchmark {Id} -> {Score:0.##} {Unit}", bench.Id, result.Score, result.Unit);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Benchmark {Id} failed; skipping.", bench.Id);
                progress?.Report(new BenchmarkProgress(i + 1, benchmarks.Count, bench.Id, bench.Name, null, ex.Message));
            }
        }
        return results;
    }
}

public sealed record BenchmarkProgress(
    int Completed,
    int Total,
    string CurrentId,
    string CurrentName,
    BenchmarkResult? LastResult,
    string? Error = null)
{
    public double Fraction => Total == 0 ? 0 : (double)Completed / Total;
}
