using System.Diagnostics;
using System.Numerics;

namespace WinOpt.Benchmarks.Implementations;

/// <summary>
/// STREAM-style triad benchmark: <c>a[i] = b[i] + scalar * c[i]</c> over arrays larger than L3 cache, vectorized
/// via <see cref="Vector{T}"/> (SIMD). Reports sustained memory bandwidth in GB/s — sensitive to memory controller
/// frequency, channel configuration, and PCIe/memory power states.
/// </summary>
public sealed class MemoryBandwidthBenchmark : IBenchmark
{
    public string Id => "mem_triad";
    public string Name => "Memory bandwidth (triad)";
    public string Description => "STREAM-style SIMD triad over 384 MB working set. Higher = better sustained memory throughput.";
    public string Unit => "GB/s";
    public bool HigherIsBetter => true;
    public TimeSpan ExpectedDuration => TimeSpan.FromSeconds(3.0);

    private const int ArrayLength = 16 * 1024 * 1024; // 16M doubles = 128 MB per array, 384 MB total

    public Task<BenchmarkResult> RunAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            // Big arrays — well past any L3 cache.
            var a = new double[ArrayLength];
            var b = new double[ArrayLength];
            var c = new double[ArrayLength];

            // Pre-fill so OS commits pages and we measure the steady state, not first-touch.
            Parallel.For(0, ArrayLength, i => { a[i] = 0.0; b[i] = 1.0 + i % 7; c[i] = 2.0 + i % 11; });

            const double Scalar = 3.0;
            const int Iterations = 8;
            int simdLen = Vector<double>.Count;
            int simdEnd = (ArrayLength / simdLen) * simdLen;

            // Warmup
            Triad(a, b, c, Scalar, simdLen, simdEnd, 1, cancellationToken);

            var sw = Stopwatch.StartNew();
            Triad(a, b, c, Scalar, simdLen, simdEnd, Iterations, cancellationToken);
            sw.Stop();

            // Bytes touched per pass: read b + read c + write a = 3 * N * sizeof(double)
            double bytes = 3.0 * ArrayLength * sizeof(double) * Iterations;
            double gbps = bytes / sw.Elapsed.TotalSeconds / 1e9;

            return new BenchmarkResult(Id, Name, gbps, Unit, HigherIsBetter,
                sw.Elapsed, DateTimeOffset.Now,
                $"N={ArrayLength} SIMD={simdLen} iter={Iterations} checksum={a[0]:0.000}");
        }, cancellationToken);
    }

    private static void Triad(double[] a, double[] b, double[] c, double scalar, int simdLen, int simdEnd, int iter, CancellationToken ct)
    {
        var sVec = new Vector<double>(scalar);
        for (int it = 0; it < iter; it++)
        {
            ct.ThrowIfCancellationRequested();
            Parallel.For(0, simdEnd / simdLen, idx =>
            {
                int off = idx * simdLen;
                var bVec = new Vector<double>(b, off);
                var cVec = new Vector<double>(c, off);
                (bVec + sVec * cVec).CopyTo(a, off);
            });
            // Tail (rarely hit since N is a power of 2)
            for (int i = simdEnd; i < a.Length; i++) a[i] = b[i] + scalar * c[i];
        }
    }
}
