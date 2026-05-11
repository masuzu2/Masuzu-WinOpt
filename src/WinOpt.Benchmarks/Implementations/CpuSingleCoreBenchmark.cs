using System.Diagnostics;

namespace WinOpt.Benchmarks.Implementations;

/// <summary>
/// Single-thread integer mix benchmark — a tight 64-bit hash + multiplication loop. We don't pin to a specific
/// core; the OS scheduler will keep this on one core anyway, and the score is "what a typical single-threaded
/// app sees" which is exactly what power-plan tuning affects.
/// </summary>
public sealed class CpuSingleCoreBenchmark : IBenchmark
{
    public string Id => "cpu_single";
    public string Name => "CPU single-core";
    public string Description => "Tight 64-bit hash + integer-multiply loop on one thread. Higher = better single-thread throughput.";
    public string Unit => "Mops/s";
    public bool HigherIsBetter => true;
    public TimeSpan ExpectedDuration => TimeSpan.FromSeconds(3.5);

    public Task<BenchmarkResult> RunAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            // Warmup so JIT compiles the inner loop and CPU clocks ramp up.
            Kernel(20_000_000, out _);

            var sw = Stopwatch.StartNew();
            long ops = 0;
            ulong checksum = 0;
            var deadline = TimeSpan.FromSeconds(3);
            const int BatchSize = 2_000_000;
            while (sw.Elapsed < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Kernel(BatchSize, out var partial);
                checksum ^= partial;
                ops += BatchSize;
            }
            sw.Stop();

            var mops = ops / sw.Elapsed.TotalSeconds / 1e6;
            return new BenchmarkResult(Id, Name, mops, Unit, HigherIsBetter,
                sw.Elapsed, DateTimeOffset.Now, $"checksum=0x{checksum:X16}");
        }, cancellationToken);
    }

    // Inlining hint isn't strictly necessary; the JIT inlines this in Tier1.
    private static void Kernel(int iterations, out ulong checksum)
    {
        ulong x = 0xCBF29CE484222325UL; // FNV offset basis
        for (int i = 0; i < iterations; i++)
        {
            x ^= (ulong)i;
            x *= 0x100000001B3UL;        // FNV prime
            x = (x >> 13) ^ (x << 17);
            x += 0x9E3779B97F4A7C15UL;   // golden-ratio mix
        }
        checksum = x;
    }
}
