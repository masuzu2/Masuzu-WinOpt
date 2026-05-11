using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks;

/// <summary>
/// Tunes <c>HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl\Win32PrioritySeparation</c> — the kernel
/// scheduler's foreground/background quantum bias. Most-quoted "gaming registry tweak" on the internet,
/// also the one that's most-often misconfigured because the optimal value is hardware-dependent.
/// </summary>
/// <remarks>
/// The 6-bit value decomposes as:
/// <code>
///   bits 5..4 = foreground priority bump factor    (0 = none, 1 = small, 2 = large)
///   bits 3..2 = variable vs. fixed quantum         (0 = SKU default, 1 = variable, 2 = fixed)
///   bits 1..0 = short vs. long quantum             (0 = SKU default, 1 = long, 2 = short)
/// </code>
///
/// Test strategy (heavy mode, 50 rounds per candidate):
/// <list type="number">
///   <item>For each round (50 total) we shuffle the candidate order — eliminates systematic bias from
///         time-correlated background load (Defender scans, Windows Update polls, etc.).</item>
///   <item>For each candidate: write registry, wait 150 ms for kernel settle, run a mixed workload
///         (integer hash + L1-cache-resident memory access + occasional branch) for 500 ms, record
///         throughput in Mops/s.</item>
///   <item>Background contention is two-pronged: <c>(cores-2)</c> CPU-bound workers at BelowNormal priority
///         + 1 memory-bandwidth-saturating worker streaming 16 MB arrays at Normal priority (memory bandwidth
///         is process-wide, doesn't respect thread priority — creates real pressure).</item>
///   <item>After all rounds: per-candidate aggregate produces median, mean, trimmed-mean (drop top/bottom
///         10% of samples), stddev, and coefficient of variation. Winner is selected by trimmed-mean —
///         robust to scheduler-induced outliers, statistically meaningful at N=50.</item>
///   <item>Original registry value is always restored at the end of the test, even on cancellation.</item>
/// </list>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class Win32PrioritySeparationTweak : IGamingTweak, ITestableTweak
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Control\PriorityControl";
    public const string ValueName = "Win32PrioritySeparation";

    /// <summary>The candidates we test. Curated to cover all useful corners of the 6-bit space.</summary>
    public static readonly int[] Candidates = new[]
    {
        0x02,  // SKU-default-len, SKU-default-type, no boost — "vanilla server-ish"
        0x14,  // SKU-default-len, variable, small boost   — gentle gaming
        0x18,  // SKU-default-len, fixed, small boost      — Windows "Background services"
        0x26,  // short, variable, large boost             — Windows "Programs" (client default)
        0x28,  // SKU-default-len, fixed, large boost      — competitive variant
        0x29,  // long, fixed, large boost                 — alternative competitive
        0x2A,  // short, fixed, large boost                — aggressive responsiveness
    };

    private readonly ILogger<Win32PrioritySeparationTweak>? _logger;

    public Win32PrioritySeparationTweak(ILogger<Win32PrioritySeparationTweak>? logger = null)
    {
        _logger = logger;
    }

    public string Id => "win32_priority_separation";
    public string Title => "Win32 Priority Separation";
    public string Description => "Kernel scheduler foreground-vs-background quantum bias.";
    public string Rationale =>
        "Controls how much extra CPU time the foreground process (your game) gets over background services. " +
        "The optimal value is hardware-dependent — the heavy test runs 50 rounds per candidate with mixed " +
        "CPU + memory + branch workloads under both CPU and memory-bandwidth contention, then picks the value " +
        "with the highest trimmed-mean throughput across all rounds.";
    public GamingCategory Category => GamingCategory.Scheduling;
    public SafetyLevel Safety => SafetyLevel.Moderate;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var current = Reg.ReadDword(root, SubKey, ValueName);
        if (current is null)
        {
            return new TweakReading(
                CurrentValueDisplay: "(absent — kernel uses SKU default)",
                CurrentValueTechnical: "missing",
                IsAtRecommended: false,
                IsAbsent: true);
        }
        return new TweakReading(
            CurrentValueDisplay: Describe(current.Value),
            CurrentValueTechnical: $"0x{current.Value:X2} ({current.Value})",
            IsAtRecommended: current.Value == 0x26,
            IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var current = ReadRaw();
        if (current == 0x26) return null;
        return new TweakAction(
            TargetValueDisplay: Describe(0x26) + "  ← Windows \"Programs\" default",
            TargetValueTechnical: "0x26 (38)",
            Reason: "0x26 is the Windows client default for foreground-app scheduling. Run the 50-round " +
                    "heavy test to find the empirically-best value for this CPU.");
    }

    public void Apply(TweakAction action)
    {
        if (!int.TryParse(action.TargetValueTechnical.Split(' ')[0].Replace("0x", ""),
                System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture,
                out var raw))
        {
            throw new InvalidOperationException($"Cannot parse target value from '{action.TargetValueTechnical}'.");
        }
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, raw);
        _logger?.LogInformation("Win32PrioritySeparation set to 0x{Value:X2}.", raw);
    }

    // ============================================================
    // ITestableTweak — 50-round heavy benchmark with shuffled order
    // ============================================================

    public async Task<TweakTestResult> TestAsync(
        TestOptions options,
        IProgress<TweakTestProgress>? progress,
        CancellationToken ct)
    {
        var original = ReadRaw();
        var samples = new Dictionary<int, List<double>>();
        foreach (var c in Candidates) samples[c] = new List<double>(options.Rounds);

        var rng = new Random(unchecked(Environment.TickCount));
        int totalSamples = options.Rounds * Candidates.Length;
        int completed = 0;
        var overallSw = Stopwatch.StartNew();

        try
        {
            for (int round = 1; round <= options.Rounds; round++)
            {
                // Randomize candidate order per round — defeats any time-correlated noise (Defender,
                // Windows Update, background indexers) from systematically biasing one specific value.
                var order = Candidates.OrderBy(_ => rng.Next()).ToArray();

                foreach (var c in order)
                {
                    ct.ThrowIfCancellationRequested();
                    progress?.Report(new TweakTestProgress(
                        Round: round,
                        TotalRounds: options.Rounds,
                        CompletedSamples: completed,
                        TotalSamples: totalSamples,
                        CurrentLabel: $"Round {round}/{options.Rounds} — testing 0x{c:X2}"));

                    WriteRaw(c);
                    await Task.Delay(options.SettleMs, ct).ConfigureAwait(false);

                    var score = await MeasureHeavyAsync(options.MeasurementMs, ct).ConfigureAwait(false);
                    samples[c].Add(score);
                    completed++;

                    _logger?.LogDebug("R{Round} 0x{Value:X2} -> {Score:0.##} Mops/s", round, c, score);
                }
            }
        }
        finally
        {
            try { WriteRaw(original); }
            catch (Exception ex) { _logger?.LogError(ex, "Failed to restore Win32PrioritySeparation."); }
        }

        overallSw.Stop();

        // Aggregate per candidate.
        var aggregated = samples
            .Select(kv => Aggregate(kv.Key, kv.Value, original))
            .ToList();

        // Pick winner by trimmed mean — robust to scheduler outliers, stable at N≥30.
        var best = aggregated.OrderByDescending(c => c.TrimmedMean).First();

        // Mark winner + return sorted by trimmed mean desc.
        aggregated = aggregated
            .Select(c => c.ValueDisplay == best.ValueDisplay
                ? c with { IsRecommended = true }
                : c)
            .OrderByDescending(c => c.TrimmedMean)
            .ToList();

        int bestRaw = ParseHex(best.ValueDisplay);
        _logger?.LogInformation(
            "Heavy test complete in {Seconds:0.0}s — winner 0x{Value:X2} (trimmed mean {Score:0.##} Mops/s, CV {Cv:P1})",
            overallSw.Elapsed.TotalSeconds, bestRaw, best.TrimmedMean, best.CoefficientOfVariation);

        return new TweakTestResult(
            BestValueDisplay: Describe(bestRaw),
            BestValueTechnical: $"0x{bestRaw:X2} ({bestRaw})",
            BestRawValue: bestRaw,
            OriginalRawValue: original,
            RoundsPerCandidate: options.Rounds,
            TotalDuration: overallSw.Elapsed,
            Candidates: aggregated);
    }

    private static TestCandidate Aggregate(int value, IReadOnlyList<double> rawSamples, int original)
    {
        var sorted = rawSamples.OrderBy(x => x).ToArray();
        int n = sorted.Length;

        double median = n == 0 ? 0
            : n % 2 == 1 ? sorted[n / 2]
            : (sorted[n / 2 - 1] + sorted[n / 2]) / 2.0;

        double mean = n == 0 ? 0 : sorted.Average();

        double variance = n <= 1 ? 0 : sorted.Sum(v => (v - mean) * (v - mean)) / (n - 1);
        double stddev = Math.Sqrt(variance);
        double cv = mean > 0 ? stddev / mean : 0;

        // Trimmed mean: drop top/bottom 10%. With N=50, that drops 5+5, averages the middle 40.
        int trim = Math.Max(1, n / 10);
        double trimmed;
        if (n > 2 * trim)
        {
            trimmed = sorted.Skip(trim).Take(n - 2 * trim).Average();
        }
        else
        {
            trimmed = mean;
        }

        return new TestCandidate(
            ValueDisplay: $"0x{value:X2}",
            Description: Describe(value),
            SampleCount: n,
            Median: median,
            Mean: mean,
            TrimmedMean: trimmed,
            StdDev: stddev,
            CoefficientOfVariation: cv,
            Min: n > 0 ? sorted[0] : 0,
            Max: n > 0 ? sorted[n - 1] : 0,
            ScoreUnit: "Mops/s",
            IsCurrentSystem: value == original,
            IsRecommended: false);
    }

    // ============================================================
    // Heavy workload — mixed CPU/memory/branch foreground under multi-pronged contention.
    // ============================================================

    private static async Task<double> MeasureHeavyAsync(int measurementMs, CancellationToken ct)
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

        // -- Background contention #2: memory-bandwidth saturator (Normal priority — memory bandwidth
        // is process-wide and doesn't respect thread priority, so this creates real bus pressure that
        // affects the foreground thread's cache hit rates).
        bgTasks[bgCpuCount] = Task.Factory.StartNew(() =>
        {
            const int Size = 16 * 1024 * 1024; // 16 MB — easily blows L3 on consumer CPUs
            var a = new byte[Size];
            var b = new byte[Size];
            new Random(1).NextBytes(a);
            while (!bgCancel.IsCancellationRequested)
            {
                Buffer.BlockCopy(a, 0, b, 0, Size);
            }
            GC.KeepAlive(b);
        }, TaskCreationOptions.LongRunning);

        // Let background ramp up + saturate before we start measuring.
        try { await Task.Delay(80, ct).ConfigureAwait(false); }
        catch { bgCancel.Cancel(); throw; }

        // -- Foreground: mixed workload (integer hash + L1-resident array access + occasional branch).
        var prevPriority = Thread.CurrentThread.Priority;
        Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;

        // 64 KB working set — fits in L1d on most modern CPUs, but bg memory pressure makes the read
        // costly anyway because of MSHR/bus contention.
        var data = new int[16 * 1024];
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
                        // Occasional branch (~1/256) — creates realistic mispredict rate.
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

    // ============================================================
    // Helpers
    // ============================================================

    private static int ReadRaw()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        return Reg.ReadDword(root, SubKey, ValueName) ?? 0x02;
    }

    private static void WriteRaw(int value)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, value);
    }

    private static int ParseHex(string s)
    {
        var clean = s.Replace("0x", "", StringComparison.OrdinalIgnoreCase).Trim();
        return int.Parse(clean, System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string Describe(int value)
    {
        int len   = value & 0x03;
        int type  = (value >> 2) & 0x03;
        int boost = (value >> 4) & 0x03;

        string lenStr = len switch
        {
            0 => "default-length",
            1 => "long",
            2 => "short",
            _ => "reserved",
        };
        string typeStr = type switch
        {
            0 => "default type",
            1 => "variable",
            2 => "fixed",
            _ => "reserved",
        };
        string boostStr = boost switch
        {
            0 => "no boost",
            1 => "small boost",
            2 => "large boost",
            _ => "reserved",
        };

        return $"{lenStr}, {typeStr} quanta, {boostStr}";
    }
}
