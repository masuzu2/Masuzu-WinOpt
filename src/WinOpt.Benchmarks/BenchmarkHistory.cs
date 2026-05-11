using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace WinOpt.Benchmarks;

/// <summary>
/// Persists benchmark runs as JSON under <c>%LocalAppData%\WinOpt\Benchmarks\runs.json</c>. The baseline run
/// (the one used for delta display) is identified by id, stored separately in <c>baseline.json</c>.
/// </summary>
public sealed class BenchmarkHistory
{
    private readonly string _runsFile;
    private readonly string _baselineFile;
    private readonly ILogger<BenchmarkHistory> _logger;
    private readonly JsonSerializerOptions _json;

    public BenchmarkHistory(ILogger<BenchmarkHistory> logger)
    {
        _logger = logger;
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinOpt", "Benchmarks");
        System.IO.Directory.CreateDirectory(dir);
        _runsFile     = Path.Combine(dir, "runs.json");
        _baselineFile = Path.Combine(dir, "baseline.json");
        _json = new JsonSerializerOptions { WriteIndented = true };
    }

    public string Directory => Path.GetDirectoryName(_runsFile)!;

    public async Task<IReadOnlyList<BenchmarkRun>> LoadAllAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_runsFile)) return Array.Empty<BenchmarkRun>();
        try
        {
            await using var fs = File.OpenRead(_runsFile);
            var runs = await JsonSerializer.DeserializeAsync<List<BenchmarkRun>>(fs, _json, ct).ConfigureAwait(false);
            return runs?.OrderByDescending(r => r.CompletedAt).ToList() ?? new();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load benchmark runs.");
            return Array.Empty<BenchmarkRun>();
        }
    }

    public async Task SaveAsync(BenchmarkRun run, CancellationToken ct = default)
    {
        var all = (await LoadAllAsync(ct).ConfigureAwait(false)).ToList();
        all.Add(run);

        // Keep at most 50 runs to avoid unbounded growth.
        const int Max = 50;
        if (all.Count > Max)
            all = all.OrderByDescending(r => r.CompletedAt).Take(Max).ToList();

        await using var fs = File.Create(_runsFile);
        await JsonSerializer.SerializeAsync(fs, all, _json, ct).ConfigureAwait(false);
        _logger.LogInformation("Saved benchmark run {Id} -> {File}", run.Id, _runsFile);
    }

    public async Task<BenchmarkRun?> LoadBaselineAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_baselineFile)) return null;
        try
        {
            await using var fs = File.OpenRead(_baselineFile);
            return await JsonSerializer.DeserializeAsync<BenchmarkRun>(fs, _json, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load baseline.");
            return null;
        }
    }

    public async Task SetBaselineAsync(BenchmarkRun run, CancellationToken ct = default)
    {
        await using var fs = File.Create(_baselineFile);
        await JsonSerializer.SerializeAsync(fs, run, _json, ct).ConfigureAwait(false);
        _logger.LogInformation("Baseline set to run {Id} ({Plan}).", run.Id, run.PowerPlanName);
    }

    public void ClearBaseline()
    {
        if (File.Exists(_baselineFile)) File.Delete(_baselineFile);
    }
}
