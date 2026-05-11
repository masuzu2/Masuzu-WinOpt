using System.Diagnostics;

namespace WinOpt.Benchmarks.Implementations;

/// <summary>
/// Measures how much longer a <c>Thread.Sleep(1)</c> actually takes than 1 ms — a proxy for OS timer resolution
/// and scheduler responsiveness. The reported score is the p99 jitter (overshoot above 1 ms) in microseconds.
/// Smaller = better.
/// </summary>
/// <remarks>
/// This is NOT a kernel DPC-latency measurement (that requires ETW tracing). It is an end-to-end proxy that
/// captures the combined effect of: system timer resolution, scheduler quantum, and contention from kernel
/// timer DPCs. Plans that disable C-states / increase boost willingness / set <c>LatencyHintPerf=99</c>
/// reliably push this number down by ~30–80%.
/// </remarks>
public sealed class SchedulerJitterBenchmark : IBenchmark
{
    public string Id => "scheduler_jitter";
    public string Name => "Scheduler jitter (1 ms)";
    public string Description => "p99 overshoot of Thread.Sleep(1) vs the requested 1 ms. Lower = better latency profile.";
    public string Unit => "µs (p99 overshoot)";
    public bool HigherIsBetter => false;
    public TimeSpan ExpectedDuration => TimeSpan.FromSeconds(6.0);

    private const int Samples = 5_000;

    public Task<BenchmarkResult> RunAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var samples = new double[Samples];

            // Warmup so the timer interrupt has settled.
            for (int i = 0; i < 100; i++) Thread.Sleep(1);

            for (int i = 0; i < Samples; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var t0 = Stopwatch.GetTimestamp();
                Thread.Sleep(1);
                var t1 = Stopwatch.GetTimestamp();
                samples[i] = (t1 - t0) * 1_000_000.0 / Stopwatch.Frequency; // microseconds
            }

            Array.Sort(samples);
            double Pct(double[] s, double p) => s[Math.Min(s.Length - 1, (int)(s.Length * p))];
            double p50 = Pct(samples, 0.50);
            double p95 = Pct(samples, 0.95);
            double p99 = Pct(samples, 0.99);

            // Score = p99 overshoot above the requested 1ms. Clamp at 0 in the rare case the system delivered
            // the wakeup faster than 1 ms (high-resolution timer + tickless idle).
            double score = Math.Max(0, p99 - 1000.0);
            return new BenchmarkResult(Id, Name, score, Unit, HigherIsBetter,
                TimeSpan.FromMilliseconds(samples.Sum() / 1000.0),
                DateTimeOffset.Now,
                $"p50={p50:0.0}µs  p95={p95:0.0}µs  p99={p99:0.0}µs");
        }, cancellationToken);
    }
}
