using System.Diagnostics;

namespace WinOpt.Benchmarks.Implementations;

/// <summary>
/// Embarrassingly-parallel version of <see cref="CpuSingleCoreBenchmark"/>. Spawns one tight loop per logical
/// processor and sums the total operations. Result is total Mops/s across all cores — the metric that scales
/// with core parking, P-state min/max, and the scheduler's hybrid CPU placement decisions.
/// </summary>
public sealed class CpuMultiCoreBenchmark : IBenchmark
{
    public string Id => "cpu_multi";
    public string Name => "CPU multi-core";
    public string Description => "Same 64-bit hash loop spread across every logical processor. Higher = better all-core throughput.";
    public string Unit => "Mops/s";
    public bool HigherIsBetter => true;
    public TimeSpan ExpectedDuration => TimeSpan.FromSeconds(3.5);

    public Task<BenchmarkResult> RunAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            int workers = Environment.ProcessorCount;

            // Warmup
            Parallel.For(0, workers, i => Kernel(5_000_000, out ulong _));

            long totalOps = 0;
            ulong combinedChecksum = 0;
            var deadline = TimeSpan.FromSeconds(3);
            var sw = Stopwatch.StartNew();

            Parallel.For(0, workers, _ =>
            {
                long localOps = 0;
                ulong localChecksum = 0;
                while (sw.Elapsed < deadline)
                {
                    if (cancellationToken.IsCancellationRequested) break;
                    const int BatchSize = 1_000_000;
                    Kernel(BatchSize, out var partial);
                    localChecksum ^= partial;
                    localOps += BatchSize;
                }
                Interlocked.Add(ref totalOps, localOps);
                lock (sw) combinedChecksum ^= localChecksum;
            });

            sw.Stop();
            var mops = totalOps / sw.Elapsed.TotalSeconds / 1e6;
            return new BenchmarkResult(Id, Name, mops, Unit, HigherIsBetter,
                sw.Elapsed, DateTimeOffset.Now,
                $"workers={workers} checksum=0x{combinedChecksum:X16}");
        }, cancellationToken);
    }

    private static void Kernel(int iterations, out ulong checksum)
    {
        ulong x = 0xCBF29CE484222325UL;
        for (int i = 0; i < iterations; i++)
        {
            x ^= (ulong)i;
            x *= 0x100000001B3UL;
            x = (x >> 13) ^ (x << 17);
            x += 0x9E3779B97F4A7C15UL;
        }
        checksum = x;
    }
}
