using System.Diagnostics;
using Microsoft.Extensions.Logging;
using WinOpt.Core.Models;
using WinOpt.Core.Tuning;

namespace WinOpt.App.Orchestration;

/// <summary>
/// Coordinate-descent auto-tuner. For each <see cref="ITunable"/> in the input list, it sweeps all
/// candidates × N rounds (shuffled per round) under benchmark contention, picks the winner by
/// trimmed-mean throughput, and applies it. Moves to the next tunable holding all previous winners
/// in place — so later tunables are scored on top of the already-tuned settings.
/// </summary>
public sealed class AutoTuneEngine
{
    private readonly IBenchmarkProbe _probe;
    private readonly ILogger<AutoTuneEngine> _logger;

    public AutoTuneEngine(IBenchmarkProbe probe, ILogger<AutoTuneEngine> logger)
    {
        _probe = probe;
        _logger = logger;
    }

    public async Task<IReadOnlyList<TunableSweepResult>> RunAsync(
        IReadOnlyList<ITunable> tunables,
        HardwareProfile hardware,
        AutoTuneOptions options,
        IProgress<AutoTuneProgress>? progress,
        CancellationToken ct)
    {
        var results = new List<TunableSweepResult>(tunables.Count);
        var applicable = tunables.Where(t => t.IsApplicable(hardware)).ToList();

        // Total samples across all tunables — used for accurate overall progress.
        int totalSamples = applicable.Sum(t => options.Rounds * t.Candidates.Count);
        int completedSamples = 0;

        for (int ti = 0; ti < applicable.Count; ti++)
        {
            var tunable = applicable[ti];
            ct.ThrowIfCancellationRequested();
            _logger.LogInformation("AutoTune: starting sweep for {Id} ({Count} candidates × {Rounds} rounds).",
                tunable.Id, tunable.Candidates.Count, options.Rounds);

            var sweepSw = Stopwatch.StartNew();
            await tunable.BeginSweepAsync(ct).ConfigureAwait(false);

            var samples = new List<double>[tunable.Candidates.Count];
            for (int c = 0; c < tunable.Candidates.Count; c++)
                samples[c] = new List<double>(options.Rounds);

            try
            {
                var rng = new Random(unchecked(Environment.TickCount + ti));
                for (int round = 1; round <= options.Rounds; round++)
                {
                    ct.ThrowIfCancellationRequested();
                    // Shuffle candidate order to defeat any time-correlated noise.
                    var order = Enumerable.Range(0, tunable.Candidates.Count)
                        .OrderBy(_ => rng.Next()).ToArray();

                    foreach (var ci in order)
                    {
                        ct.ThrowIfCancellationRequested();

                        progress?.Report(new AutoTuneProgress(
                            TunableId: tunable.Id,
                            TunableTitle: tunable.Title,
                            TunableIndex: ti,
                            TotalTunables: applicable.Count,
                            Round: round,
                            TotalRounds: options.Rounds,
                            CandidateIndex: ci,
                            CandidateLabel: tunable.Candidates[ci].Display,
                            CompletedSamples: completedSamples,
                            TotalSamples: totalSamples,
                            OverallFraction: totalSamples > 0 ? (double)completedSamples / totalSamples : 0));

                        await tunable.ApplyCandidateAsync(ci, ct).ConfigureAwait(false);
                        await Task.Delay(tunable.SettleMs, ct).ConfigureAwait(false);

                        var score = await _probe.MeasureAsync(options.MeasurementMs, ct).ConfigureAwait(false);
                        samples[ci].Add(score);
                        completedSamples++;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                try { await tunable.RestoreOriginalAsync(CancellationToken.None).ConfigureAwait(false); }
                catch (Exception restoreEx) { _logger.LogWarning(restoreEx, "Failed to restore {Id} after cancel.", tunable.Id); }
                throw;
            }

            sweepSw.Stop();

            // Aggregate per-candidate scores.
            var scores = new List<TunableCandidateScore>(tunable.Candidates.Count);
            for (int ci = 0; ci < tunable.Candidates.Count; ci++)
            {
                scores.Add(Aggregate(ci, tunable.Candidates[ci].Display, samples[ci]));
            }

            // Pick winner by trimmed mean.
            int winnerIdx = 0;
            double best = double.MinValue;
            for (int i = 0; i < scores.Count; i++)
            {
                if (scores[i].TrimmedMean > best)
                {
                    best = scores[i].TrimmedMean;
                    winnerIdx = i;
                }
            }

            // Mark winner in the scores list.
            for (int i = 0; i < scores.Count; i++)
                scores[i] = scores[i] with { IsWinner = i == winnerIdx };

            double worst = scores.Where(s => s.SampleCount > 0).Min(s => s.TrimmedMean);
            double gainPct = worst > 0 ? (best - worst) / worst * 100 : 0;

            var sweepResult = new TunableSweepResult(
                TunableId: tunable.Id,
                TunableTitle: tunable.Title,
                WinnerIndex: winnerIdx,
                WinnerDisplay: tunable.Candidates[winnerIdx].Display,
                WinnerTrimmedMean: best,
                WorstTrimmedMean: worst,
                GainPctOverWorst: gainPct,
                Scores: scores,
                Duration: sweepSw.Elapsed);
            results.Add(sweepResult);

            // Finalize: apply the winner permanently (it's now in place for subsequent tunable sweeps).
            await tunable.FinalizeWinnerAsync(winnerIdx, ct).ConfigureAwait(false);

            _logger.LogInformation("AutoTune: {Id} winner = {Display} ({Score:0.##} Mops/s, +{Gain:0.0}% vs worst).",
                tunable.Id, tunable.Candidates[winnerIdx].Display, best, gainPct);
        }

        return results;
    }

    private static TunableCandidateScore Aggregate(int idx, string display, IReadOnlyList<double> rawSamples)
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

        // Trim top/bottom 10% (rounded up) — robust to scheduler outliers.
        int trim = Math.Max(1, n / 10);
        double trimmed = (n > 2 * trim)
            ? sorted.Skip(trim).Take(n - 2 * trim).Average()
            : mean;

        return new TunableCandidateScore(
            CandidateIndex: idx,
            Display: display,
            SampleCount: n,
            TrimmedMean: trimmed,
            Median: median,
            Mean: mean,
            StdDev: stddev,
            Min: n > 0 ? sorted[0] : 0,
            Max: n > 0 ? sorted[n - 1] : 0,
            CoefficientOfVariation: cv,
            IsWinner: false);
    }
}

public sealed record AutoTuneOptions(
    int Rounds,
    int MeasurementMs)
{
    /// <summary>Default for "Maximum" mode — 25 rounds × 500 ms per sample.</summary>
    public static AutoTuneOptions Default => new(Rounds: 25, MeasurementMs: 500);
}

public sealed record AutoTuneProgress(
    string TunableId,
    string TunableTitle,
    int TunableIndex,
    int TotalTunables,
    int Round,
    int TotalRounds,
    int CandidateIndex,
    string CandidateLabel,
    int CompletedSamples,
    int TotalSamples,
    double OverallFraction);
