using System.Diagnostics;

namespace WinOpt.Core.Tuning;

/// <summary>
/// Reusable mixed-workload benchmark probe. Runs <c>(cores-2)</c> CPU-bound workers at
/// <see cref="System.Threading.ThreadPriority.BelowNormal"/> + one memory-bandwidth saturator
/// at <see cref="System.Threading.ThreadPriority.Normal"/> while the calling thread (raised to
/// <see cref="System.Threading.ThreadPriority.AboveNormal"/>) runs a mixed integer-hash + L1-array
/// access + branch kernel and counts operations.
/// </summary>
/// <remarks>
/// This is the exact workload used by the heavy 50-round Win32PrioritySeparation test —
/// it stresses scheduler bias, foreground/background quantum, memory bandwidth, and branch
/// prediction simultaneously, which makes it sensitive to nearly every CPU power-management
/// setting AND scheduler tuning knob. Score is in Mops/s (higher = better foreground throughput).
/// </remarks>
public sealed class ContentionProbe : IBenchmarkProbe
{
    public async Task<double> MeasureAsync(int measurementMs, CancellationToken ct)
    {
        int bgCpuCount = Math.Max(2, Environment.ProcessorCount - 2);
        using var bgCancel = new CancellationTokenSource();

        // -- Background contention #1: CPU-bound workers (BelowNormal priority).
        var bgTasks = new Task[bgCpuCount + 1];
        for (int i = 0; i < bgCpuCount; i++)
        {
            bgTasks[i] = Task.Factory.StartNew(() =>
            {
                Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
                unchecked
                {
                    ulong x = 0xCBF29CE484222325UL;
                    while (!bgCancel.IsCancellationRequested)
                    {
                        x = x * 0x100000001B3UL + 1;
                        x = (x >> 13) ^ (x << 17);
                    }
                    GC.KeepAlive(x);
                }
            }, TaskCreationOptions.LongRunning);
        }

        // -- Background contention #2: memory-bandwidth saturator. Memory bandwidth is
        // process-wide and doesn't respect thread priority — this creates real bus pressure.
        bgTasks[bgCpuCount] = Task.Factory.StartNew(() =>
        {
            const int Size = 16 * 1024 * 1024; // 16 MB — blows L3 on consumer CPUs.
            var a = new byte[Size];
            var b = new byte[Size];
            new Random(1).NextBytes(a);
            while (!bgCancel.IsCancellationRequested)
            {
                Buffer.BlockCopy(a, 0, b, 0, Size);
            }
            GC.KeepAlive(b);
        }, TaskCreationOptions.LongRunning);

        // Background ramp-up.
        try { await Task.Delay(80, ct).ConfigureAwait(false); }
        catch { bgCancel.Cancel(); throw; }

        // -- Foreground: mixed integer-hash + L1-array + branch kernel.
        var prevPriority = Thread.CurrentThread.Priority;
        Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;

        var data = new int[16 * 1024];      // 64 KB — fits in L1d.
        for (int i = 0; i < data.Length; i++) data[i] = unchecked(i * (int)0x9E3779B9);

        long ops = 0;
        var sw = Stopwatch.StartNew();
        var deadline = TimeSpan.FromMilliseconds(measurementMs);
        try
        {
            unchecked
            {
                ulong hash = 0xCBF29CE484222325UL;
                int idx = 0;
                int mask = data.Length - 1;
                while (sw.Elapsed < deadline)
                {
                    ct.ThrowIfCancellationRequested();
                    for (int j = 0; j < 50_000; j++)
                    {
                        int v = data[idx & mask];
                        hash ^= (ulong)v;
                        hash = hash * 0x100000001B3UL + 1;
                        // Occasional branch (~1/256) — realistic mispredict rate.
                        if ((hash & 0xFF) == 0) idx += 7919;
                        else idx += 1;
                    }
                    ops += 50_000;
                }
                GC.KeepAlive(hash);
            }
        }
        finally
        {
            sw.Stop();
            Thread.CurrentThread.Priority = prevPriority;
            bgCancel.Cancel();
            try { await Task.WhenAll(bgTasks).ConfigureAwait(false); }
            catch { /* worker exceptions are uninteresting */ }
        }

        return ops / sw.Elapsed.TotalSeconds / 1e6;
    }
}

/// <summary>One-shot CPU-contention probe. Returns score in Mops/s (higher = better).</summary>
public interface IBenchmarkProbe
{
    Task<double> MeasureAsync(int measurementMs, CancellationToken cancellationToken);
}
