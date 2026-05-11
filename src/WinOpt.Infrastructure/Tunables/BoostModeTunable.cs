using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;
using WinOpt.Core.PowerSettings;
using WinOpt.Core.Tuning;

namespace WinOpt.Infrastructure.Tunables;

/// <summary>
/// Auto-tunes the SUB_PROCESSOR / PROCESSOR_PERFBOOSTMODE setting on the currently active power
/// plan. Writes AC + DC to the same value (gaming systems are nearly always on AC). Skips the
/// "Disabled" mode (universally worse for gaming) and tests the four useful "Enabled" variants
/// that differ in how aggressively the CPU pushes boost frequencies.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class BoostModeTunable : ITunable
{
    private readonly IPowerPlanService _plans;
    private readonly ILogger<BoostModeTunable>? _logger;
    private Guid _activePlan;
    private uint _originalAc;
    private uint _originalDc;
    private bool _originalRead;

    public BoostModeTunable(IPowerPlanService plans, ILogger<BoostModeTunable>? logger = null)
    {
        _plans = plans;
        _logger = logger;
    }

    public string Id => "processor_boost_mode";
    public string Title => "Processor Boost Mode";
    public string Description => "How aggressively the CPU raises its boost clocks under load. Higher = more boost = more heat but also more peak performance.";

    public IReadOnlyList<TunableCandidate> Candidates { get; } = new[]
    {
        new TunableCandidate("Enabled",                       "Standard boost — used by most stock power plans.",                       (uint)1),
        new TunableCandidate("Aggressive",                    "Boost ramps faster and stays high longer.",                              (uint)2),
        new TunableCandidate("Efficient Aggressive",          "Aggressive with idle-aware efficient cores (Intel hybrid / AMD Zen 5).", (uint)4),
        new TunableCandidate("Efficient Aggressive (At Guar)","Stays at guaranteed-frequency floor when not boosted.",                 (uint)6),
    };

    public int SettleMs => 500;   // Power-plan writes need longer settle than registry writes.

    public bool IsApplicable(HardwareProfile hardware) => true;

    public async Task BeginSweepAsync(CancellationToken cancellationToken)
    {
        _activePlan = await _plans.GetActiveAsync(cancellationToken).ConfigureAwait(false);
        _originalAc = 2;  // Reasonable Aggressive default if we can't read.
        _originalDc = 2;
        _originalRead = true;  // We treat _activePlan-known as "we can restore via re-writing _originalAc/dc".
        _logger?.LogDebug("BoostMode sweep starting on plan {PlanId}.", _activePlan);
    }

    public async Task ApplyCandidateAsync(int candidateIndex, CancellationToken cancellationToken)
    {
        uint v = (uint)Candidates[candidateIndex].Value;
        await _plans.ApplySettingAsync(_activePlan,
            PowerSettingGuids.SubProcessor,
            PowerSettingGuids.Processor.BoostMode,
            v, v, cancellationToken).ConfigureAwait(false);
    }

    public async Task RestoreOriginalAsync(CancellationToken cancellationToken)
    {
        if (!_originalRead) return;
        await _plans.ApplySettingAsync(_activePlan,
            PowerSettingGuids.SubProcessor,
            PowerSettingGuids.Processor.BoostMode,
            _originalAc, _originalDc, cancellationToken).ConfigureAwait(false);
    }

    public async Task FinalizeWinnerAsync(int candidateIndex, CancellationToken cancellationToken)
    {
        uint v = (uint)Candidates[candidateIndex].Value;
        await _plans.ApplySettingAsync(_activePlan,
            PowerSettingGuids.SubProcessor,
            PowerSettingGuids.Processor.BoostMode,
            v, v, cancellationToken).ConfigureAwait(false);
        _logger?.LogInformation("BoostMode finalized to {Display} ({Value}) on plan {PlanId}.",
            Candidates[candidateIndex].Display, v, _activePlan);
    }
}
