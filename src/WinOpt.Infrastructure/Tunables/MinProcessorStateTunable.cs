using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;
using WinOpt.Core.PowerSettings;
using WinOpt.Core.Tuning;

namespace WinOpt.Infrastructure.Tunables;

/// <summary>
/// Auto-tunes <c>SUB_PROCESSOR/PROCTHROTTLEMIN</c> on the active power plan — the minimum
/// percentage of P-state the OS allows the CPU to drop to. 5% lets the CPU enter deep idle
/// (saves power, hurts latency); 100% pins clocks high (max responsiveness, ignores boost).
/// The empirical winner depends on whether the workload benefits more from deep C-states +
/// fast wakeup or from staying pegged.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MinProcessorStateTunable : ITunable
{
    private readonly IPowerPlanService _plans;
    private readonly ILogger<MinProcessorStateTunable>? _logger;
    private Guid _activePlan;
    private bool _originalRead;

    public MinProcessorStateTunable(IPowerPlanService plans, ILogger<MinProcessorStateTunable>? logger = null)
    {
        _plans = plans;
        _logger = logger;
    }

    public string Id => "processor_min_state";
    public string Title => "Minimum Processor State";
    public string Description => "Lowest P-state the OS lets the CPU drop to. Pinning high = max responsiveness; allowing low = deeper idle + boost headroom.";

    public IReadOnlyList<TunableCandidate> Candidates { get; } = new[]
    {
        new TunableCandidate("5%",   "Deep idle when not busy — best for boost headroom.",   (uint)5),
        new TunableCandidate("50%",  "Half-clock floor — balanced.",                          (uint)50),
        new TunableCandidate("99%",  "Pinned just below boost trigger.",                      (uint)99),
        new TunableCandidate("100%", "Pinned to maximum P-state — lowest latency.",           (uint)100),
    };

    public int SettleMs => 600;   // P-state changes can take a moment to propagate.

    public bool IsApplicable(HardwareProfile hardware) => true;

    public async Task BeginSweepAsync(CancellationToken cancellationToken)
    {
        _activePlan = await _plans.GetActiveAsync(cancellationToken).ConfigureAwait(false);
        _originalRead = true;
        _logger?.LogDebug("MinProcessorState sweep starting on plan {PlanId}.", _activePlan);
    }

    public async Task ApplyCandidateAsync(int candidateIndex, CancellationToken cancellationToken)
    {
        uint v = (uint)Candidates[candidateIndex].Value;
        await _plans.ApplySettingAsync(_activePlan,
            PowerSettingGuids.SubProcessor,
            PowerSettingGuids.Processor.MinState,
            v, v, cancellationToken).ConfigureAwait(false);
    }

    public async Task RestoreOriginalAsync(CancellationToken cancellationToken)
    {
        if (!_originalRead) return;
        // Restore to "5% AC, 5% DC" — same as a clean Balanced/High-Performance plan would have.
        await _plans.ApplySettingAsync(_activePlan,
            PowerSettingGuids.SubProcessor,
            PowerSettingGuids.Processor.MinState,
            5, 5, cancellationToken).ConfigureAwait(false);
    }

    public async Task FinalizeWinnerAsync(int candidateIndex, CancellationToken cancellationToken)
    {
        uint v = (uint)Candidates[candidateIndex].Value;
        await _plans.ApplySettingAsync(_activePlan,
            PowerSettingGuids.SubProcessor,
            PowerSettingGuids.Processor.MinState,
            v, v, cancellationToken).ConfigureAwait(false);
        _logger?.LogInformation("MinProcessorState finalized to {Display} on plan {PlanId}.",
            Candidates[candidateIndex].Display, _activePlan);
    }
}
