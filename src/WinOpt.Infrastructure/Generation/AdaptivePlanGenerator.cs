using Microsoft.Extensions.Logging;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;
using WinOpt.Core.PowerSettings;

namespace WinOpt.Infrastructure.Generation;

/// <summary>
/// Translates a <see cref="ProfileIntent"/> + the local <see cref="HardwareProfile"/> into a concrete list of
/// <see cref="PowerSettingDelta"/>s. Each delta carries an AC value, a DC value, a human-readable rationale,
/// and a <see cref="SafetyLevel"/> so the UI can present (and gate) advanced settings.
/// </summary>
/// <remarks>
/// Design notes:
/// <list type="bullet">
///   <item>The generator never writes to the registry — that's <see cref="IPowerPlanService"/>'s job. It just produces deltas.</item>
///   <item>All <see cref="SafetyLevel.Advanced"/> deltas are skipped unless the caller opts in via <see cref="GenerationOptions.IncludeAdvancedSafetyLevel"/>.</item>
///   <item>If <see cref="GenerationOptions.TargetBatterySide"/> is false (desktops), DC indices still get sane values but the generator may collapse them to the AC value to avoid surprising behavior when the system flips to UPS DC mode.</item>
/// </list>
/// </remarks>
public sealed class AdaptivePlanGenerator : IPlanGenerator
{
    private readonly ILogger<AdaptivePlanGenerator> _logger;

    public AdaptivePlanGenerator(ILogger<AdaptivePlanGenerator> logger) => _logger = logger;

    public GeneratedPlan Generate(ProfileIntent intent, HardwareProfile profile, GenerationOptions? options = null)
    {
        options ??= new GenerationOptions();
        var deltas = new List<PowerSettingDelta>();
        var ctx = new GenCtx(profile, options, deltas);

        switch (intent)
        {
            case ProfileIntent.Gaming:               BuildGaming(ctx); break;
            case ProfileIntent.UltraLowLatency:      BuildUltraLowLatency(ctx); break;
            case ProfileIntent.ExtremePerformance:   BuildExtremePerformance(ctx); break;
            case ProfileIntent.IntelligentBalanced:  BuildIntelligentBalanced(ctx); break;
            case ProfileIntent.WorkstationCreator:   BuildWorkstation(ctx); break;
            case ProfileIntent.BatterySaverAi:       BuildBatterySaverAi(ctx); break;
            case ProfileIntent.SilentEfficiency:     BuildSilentEfficiency(ctx); break;
            default: throw new ArgumentOutOfRangeException(nameof(intent));
        }

        // Strip Advanced-tier deltas unless caller opted in.
        if (!options.IncludeAdvancedSafetyLevel)
        {
            deltas.RemoveAll(d => d.Safety == SafetyLevel.Advanced);
        }

        // Pick the right base scheme. UltimatePerformance only exists on Pro Workstation / Server, fall back to High.
        var baseGuid = intent switch
        {
            ProfileIntent.UltraLowLatency or ProfileIntent.ExtremePerformance => PowerSettingGuids.Schemes.HighPerformance,
            ProfileIntent.Gaming or ProfileIntent.WorkstationCreator => PowerSettingGuids.Schemes.HighPerformance,
            ProfileIntent.BatterySaverAi => PowerSettingGuids.Schemes.PowerSaver,
            _ => PowerSettingGuids.Schemes.Balanced,
        };

        var name = BuildName(intent, profile, options);
        var description = BuildDescription(intent, profile);

        _logger.LogInformation(
            "Generated plan '{Name}' from intent {Intent}: {DeltaCount} deltas (advanced included: {IncAdv}).",
            name, intent, deltas.Count, options.IncludeAdvancedSafetyLevel);

        return new GeneratedPlan(name, description, intent, baseGuid, deltas, profile);
    }

    // ============================================================
    // Intent: AI Gaming
    // Goal: max FPS stability, minimal frame pacing variance, removed latency sinks. Still respect DC battery
    // life on laptops.
    // ============================================================
    private static void BuildGaming(GenCtx c)
    {
        var dcMax = c.IsLaptop ? 99u : 100u;     // 99 forces processor off the boost ceiling on DC, saving heat
        var dcMin = c.IsLaptop ? 30u : 100u;

        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MinState,
            "Minimum processor state", 100, dcMin, SafetyLevel.Safe,
            "Pinning min clock on AC eliminates ramp-up stutter during 1% lows; on DC we relax to preserve battery.");

        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MaxState,
            "Maximum processor state", 100, dcMax, SafetyLevel.Safe,
            "Leaves full turbo headroom on AC; capping at 99% on DC disables the highest unstable boost bin.");

        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostMode,
            "Processor boost mode", 2, c.IsLaptop ? 1u : 2u, SafetyLevel.Safe,
            "Aggressive boost (2) maximizes burst clocks for shader compilation and physics ticks; Efficient-Aggressive on DC reduces fan ramp.");

        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostPolicy,
            "Processor boost policy", 100, c.IsLaptop ? 60u : 100u, SafetyLevel.Safe,
            "Drives the boost-mode aggressiveness; full on AC for stable frame pacing under load spikes.");

        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.CoreParkingMin,
            "Core parking — minimum cores", 100, c.IsLaptop ? 50u : 100u, SafetyLevel.Safe,
            "Disables core parking on AC. Parked cores cause measurable input-to-photon latency when a thread wakes them.");

        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.LatencyHintPerf,
            "Latency-sensitive performance hint", 99, 50, SafetyLevel.Safe,
            "Tells the scheduler to bias toward minimum DPC/ISR latency when latency-sensitive code is detected.");

        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.PerfIncTime,
            "Processor performance increase time", 1, 1, SafetyLevel.Moderate,
            "Reduces the time the CPU waits before ramping up. Faster ramp = less micro-stutter on thread migration.");

        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.SystemCoolingPolicy,
            "System cooling policy", 1, c.IsLaptop ? 0u : 1u, SafetyLevel.Safe,
            "Active cooling on AC lets the CPU dissipate heat instead of throttling clocks.");

        // USB / PCIe / Disk — common DPC-latency sources during gaming.
        c.Add(PowerSettingGuids.SubUsb, PowerSettingGuids.Usb.SelectiveSuspend,
            "USB selective suspend", 0, c.IsLaptop ? 1u : 0u, SafetyLevel.Safe,
            "Disabling USB suspend on AC keeps mice/HOTAS/wheels at full polling rate; resume from suspend is a known 1–8 ms input-latency source.");

        c.Add(PowerSettingGuids.SubPcie, PowerSettingGuids.Pcie.AspmLinkState,
            "PCI Express ASPM", 0, c.IsLaptop ? 1u : 0u, SafetyLevel.Safe,
            "Off on AC: GPU/NVMe link transitions add hundreds of microseconds to interrupt delivery during scene transitions.");

        c.Add(PowerSettingGuids.SubDisk, PowerSettingGuids.Disk.IdleTimeout,
            "Hard disk idle timeout", 0, 600, SafetyLevel.Safe,
            "Never spin down on AC. Asset-streaming engines (Unreal/Unity) hate disk wake latency.");

        c.Add(PowerSettingGuids.SubVideo, PowerSettingGuids.Video.IdleTimeout,
            "Display idle timeout", 0, 600, SafetyLevel.Safe,
            "Display blanking is harmless but its transition is visible mid-game; never on AC.");

        c.Add(PowerSettingGuids.SubSleep, PowerSettingGuids.Sleep.StandbyIdleTimeout,
            "Sleep after", 0, 1800, SafetyLevel.Safe,
            "Forced sleep mid-cutscene is the worst possible outcome.");

        if (c.IsHybrid)
        {
            c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.HeteroPolicy,
                "Heterogeneous policy", 4, 4, SafetyLevel.Moderate,
                "Bias scheduling toward performance cores. Modern games still struggle with E-core assignment under default Windows scheduling.");
            c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.HeteroThreadScheduling,
                "Heterogeneous thread scheduling", 1, 1, SafetyLevel.Moderate,
                "1 = prefer performance cores. Matches Intel APO / Xbox Game Bar gaming-mode behavior.");
            c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.HeteroShortThreadScheduling,
                "Short-running thread scheduling", 1, 1, SafetyLevel.Moderate,
                "Keeps short threads on P-cores too — relevant for audio mixer / netcode threads.");
        }
    }

    // ============================================================
    // Intent: Ultra Low Latency
    // Goal: lowest possible DPC/ISR latency, audio latency, input latency.
    // ============================================================
    private static void BuildUltraLowLatency(GenCtx c)
    {
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MinState,
            "Minimum processor state", 100, 100, SafetyLevel.Safe,
            "Pins CPU at top P-state. Eliminates the 10–50 µs frequency-transition stalls C-states introduce.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MaxState,
            "Maximum processor state", 100, 100, SafetyLevel.Safe,
            "Removes throttling headroom. Pair with active cooling.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostMode,
            "Processor boost mode", 2, 2, SafetyLevel.Safe, "Aggressive boost.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostPolicy,
            "Processor boost policy", 100, 100, SafetyLevel.Safe, "Always boost.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.LatencyHintPerf,
            "Latency-sensitive performance hint", 99, 99, SafetyLevel.Safe,
            "Maximum latency-sensitive bias.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.CoreParkingMin,
            "Core parking — minimum cores", 100, 100, SafetyLevel.Safe,
            "All cores online — every core-wake event is an ISR latency spike.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.IdleDisable,
            "Processor idle disable", 1, 0, SafetyLevel.Advanced,
            "Disables C-states on AC. Lowest possible DPC latency, but ~10–30 W extra power draw at idle.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.IdlePromoteThreshold,
            "Idle promote threshold", 100, 100, SafetyLevel.Moderate,
            "Don't promote to deeper C-states — stays at C1/C1E.");
        c.Add(PowerSettingGuids.SubUsb, PowerSettingGuids.Usb.SelectiveSuspend,
            "USB selective suspend", 0, 0, SafetyLevel.Safe,
            "USB suspend transitions are a primary DPC latency source.");
        c.Add(PowerSettingGuids.SubPcie, PowerSettingGuids.Pcie.AspmLinkState,
            "PCI Express ASPM", 0, 0, SafetyLevel.Safe,
            "ASPM L0s/L1 transitions add hundreds of microseconds to PCIe device interrupts.");
        c.Add(PowerSettingGuids.SubDisk, PowerSettingGuids.Disk.IdleTimeout,
            "Hard disk idle timeout", 0, 0, SafetyLevel.Safe, "Never spin down.");
        c.Add(PowerSettingGuids.SubSleep, PowerSettingGuids.Sleep.StandbyIdleTimeout,
            "Sleep after", 0, 0, SafetyLevel.Safe, "Never sleep.");
        c.Add(PowerSettingGuids.SubVideo, PowerSettingGuids.Video.IdleTimeout,
            "Display idle timeout", 0, 0, SafetyLevel.Safe, "Never blank display.");
    }

    // ============================================================
    // Intent: Extreme Performance
    // ============================================================
    private static void BuildExtremePerformance(GenCtx c)
    {
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MinState, "Minimum processor state", 100, 100, SafetyLevel.Safe, "Pin clocks at the top P-state.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MaxState, "Maximum processor state", 100, 100, SafetyLevel.Safe, "No throttling.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostMode, "Processor boost mode", 2, 2, SafetyLevel.Safe, "Aggressive boost.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostPolicy, "Processor boost policy", 100, 100, SafetyLevel.Safe, "Always boost.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.CoreParkingMin, "Core parking — minimum cores", 100, 100, SafetyLevel.Safe, "No parking.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.CoreParkingMax, "Core parking — maximum cores", 100, 100, SafetyLevel.Safe, "No parking.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.DistributeUtilization, "Distribute utilization", 0, 0, SafetyLevel.Moderate,
            "Disabling distribution keeps work on already-active cores instead of waking parked ones — measurable benchmark uplift on Zen.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.PerfIncTime, "Performance increase time", 0, 0, SafetyLevel.Moderate, "Instant P-state ramp.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.PerfDecTime, "Performance decrease time", 100, 100, SafetyLevel.Moderate, "Slow demote — stay at high clocks under bursty workloads.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.SystemCoolingPolicy, "System cooling policy", 1, 1, SafetyLevel.Safe, "Active cooling.");
        c.Add(PowerSettingGuids.SubUsb, PowerSettingGuids.Usb.SelectiveSuspend, "USB selective suspend", 0, 0, SafetyLevel.Safe, "Off.");
        c.Add(PowerSettingGuids.SubPcie, PowerSettingGuids.Pcie.AspmLinkState, "PCIe ASPM", 0, 0, SafetyLevel.Safe, "Off.");
        c.Add(PowerSettingGuids.SubDisk, PowerSettingGuids.Disk.IdleTimeout, "Disk idle timeout", 0, 0, SafetyLevel.Safe, "Never.");
        c.Add(PowerSettingGuids.SubSleep, PowerSettingGuids.Sleep.StandbyIdleTimeout, "Sleep after", 0, 0, SafetyLevel.Safe, "Never.");
        if (c.HasIntegratedGpu || c.Profile.HasDiscreteGpu)
        {
            c.Add(PowerSettingGuids.SubGraphics, PowerSettingGuids.Graphics.PreferencePolicy, "GPU preference policy", 2, 2, SafetyLevel.Safe,
                "Prefer the high-performance GPU for foreground apps.");
        }
    }

    // ============================================================
    // Intent: Intelligent Balanced
    // ============================================================
    private static void BuildIntelligentBalanced(GenCtx c)
    {
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MinState, "Minimum processor state", 10, 5, SafetyLevel.Safe,
            "Allows the CPU to drop to a low P-state at idle for thermal headroom but doesn't let it fall to the slowest bin.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MaxState, "Maximum processor state", 100, 100, SafetyLevel.Safe, "Full boost when needed.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostMode, "Processor boost mode", 1, 1, SafetyLevel.Safe, "Standard boost.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostPolicy, "Processor boost policy", 60, 30, SafetyLevel.Safe, "Moderate boost willingness.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.LatencyHintPerf, "Latency-sensitive performance hint", 80, 40, SafetyLevel.Safe,
            "Bias toward low latency on AC while still preserving idle savings.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.CoreParkingMin, "Core parking — minimum cores", 25, 0, SafetyLevel.Safe,
            "Keep a quarter of cores online so workload bursts don't pay the wake-up tax, but still allow parking under sustained idle.");
        c.Add(PowerSettingGuids.SubUsb, PowerSettingGuids.Usb.SelectiveSuspend, "USB selective suspend", 1, 1, SafetyLevel.Safe,
            "Allowed — typical office workloads don't suffer from suspend wake.");
        c.Add(PowerSettingGuids.SubPcie, PowerSettingGuids.Pcie.AspmLinkState, "PCIe ASPM", 1, 2, SafetyLevel.Safe, "Moderate / max savings.");
        c.Add(PowerSettingGuids.SubDisk, PowerSettingGuids.Disk.IdleTimeout, "Disk idle timeout", 1200, 600, SafetyLevel.Safe, "Spin down spinning rust after idle; NVMe ignores this.");
        c.Add(PowerSettingGuids.SubVideo, PowerSettingGuids.Video.IdleTimeout, "Display idle timeout", 900, 300, SafetyLevel.Safe, "Reasonable display blanking.");
        c.Add(PowerSettingGuids.SubSleep, PowerSettingGuids.Sleep.StandbyIdleTimeout, "Sleep after", 1800, 900, SafetyLevel.Safe, "Modern Standby kicks in within 30 min on AC.");
    }

    // ============================================================
    // Intent: Workstation / Creator
    // ============================================================
    private static void BuildWorkstation(GenCtx c)
    {
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MinState, "Minimum processor state", 50, 30, SafetyLevel.Safe,
            "Keeps clocks mid-range so the first ramp-up of a compile/render isn't penalized by P-state transition lag.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MaxState, "Maximum processor state", 100, 100, SafetyLevel.Safe, "Full power.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostMode, "Processor boost mode", 3, 3, SafetyLevel.Safe,
            "Mode 3 = Efficient Enabled. Sustained boost beats peak boost for long renders / compiles because it doesn't whiplash the package thermals.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostPolicy, "Processor boost policy", 70, 40, SafetyLevel.Safe, "Aggressive but not max.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.LatencyHintPerf, "Latency-sensitive performance hint", 40, 20, SafetyLevel.Safe,
            "Workstation jobs are throughput-bound — lower latency bias frees the scheduler to use E-cores too.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.DistributeUtilization, "Distribute utilization", 1, 1, SafetyLevel.Safe,
            "Spread load across all cores for predictable thermals and sustained MT throughput.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.CoreParkingMin, "Core parking — minimum cores", 100, 100, SafetyLevel.Safe, "No parking — all cores busy by design.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.SystemCoolingPolicy, "System cooling policy", 1, 1, SafetyLevel.Safe, "Active cooling.");
        c.Add(PowerSettingGuids.SubDisk, PowerSettingGuids.Disk.IdleTimeout, "Disk idle timeout", 0, 0, SafetyLevel.Safe, "Render output streams want disks awake.");
        c.Add(PowerSettingGuids.SubSleep, PowerSettingGuids.Sleep.StandbyIdleTimeout, "Sleep after", 0, 0, SafetyLevel.Safe, "Long renders need to run unattended.");
        if (c.IsHybrid)
        {
            c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.HeteroThreadScheduling, "Heterogeneous thread scheduling", 0, 0, SafetyLevel.Moderate,
                "0 = use all processors. Renderers and compilers are embarrassingly parallel — E-cores contribute meaningfully.");
        }
    }

    // ============================================================
    // Intent: AI Battery Saver — adapts to battery health.
    // ============================================================
    private static void BuildBatterySaverAi(GenCtx c)
    {
        if (!c.IsLaptop)
        {
            // Still allowed; AC values keep the system usable, DC values are largely moot.
        }

        double health = c.Profile.Battery?.HealthRatio ?? 1.0;
        // Worn battery (<70% health) gets even more aggressive throttling on DC.
        uint dcMax = health < 0.7 ? 40u : 60u;
        uint dcMin = health < 0.7 ? 5u : 10u;

        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MinState, "Minimum processor state", 10, dcMin, SafetyLevel.Safe,
            $"Battery health is {health:P0}. Allow the CPU to drop to its lowest P-state on DC.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MaxState, "Maximum processor state", 90, dcMax, SafetyLevel.Safe,
            $"Cap maximum P-state on DC. Sub-{dcMax}% caps avoid the highest-voltage boost bins which dominate power draw.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostMode, "Processor boost mode", 1, 0, SafetyLevel.Safe, "Boost off on DC.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostPolicy, "Processor boost policy", 30, 0, SafetyLevel.Safe, "Don't boost on DC.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.CoreParkingMin, "Core parking — minimum cores", 25, 0, SafetyLevel.Safe, "Park aggressively on DC.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.SystemCoolingPolicy, "System cooling policy", 0, 0, SafetyLevel.Safe, "Passive cooling — fans are a meaningful power sink.");
        c.Add(PowerSettingGuids.SubUsb, PowerSettingGuids.Usb.SelectiveSuspend, "USB selective suspend", 1, 1, SafetyLevel.Safe, "Always allow.");
        c.Add(PowerSettingGuids.SubPcie, PowerSettingGuids.Pcie.AspmLinkState, "PCIe ASPM", 2, 2, SafetyLevel.Safe, "Maximum power savings.");
        c.Add(PowerSettingGuids.SubDisk, PowerSettingGuids.Disk.IdleTimeout, "Disk idle timeout", 600, 60, SafetyLevel.Safe, "Spin down quickly on DC.");
        c.Add(PowerSettingGuids.SubVideo, PowerSettingGuids.Video.IdleTimeout, "Display idle timeout", 300, 60, SafetyLevel.Safe, "Display dominates DC power — blank fast.");
        c.Add(PowerSettingGuids.SubVideo, PowerSettingGuids.Video.AdaptiveBrightness, "Adaptive brightness", 1, 1, SafetyLevel.Safe, "Lets the OS dim under ambient light.");
        c.Add(PowerSettingGuids.SubSleep, PowerSettingGuids.Sleep.StandbyIdleTimeout, "Sleep after", 600, 180, SafetyLevel.Safe, "Modern Standby kicks in early on DC.");
        if (c.IsHybrid)
        {
            c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.HeteroThreadScheduling, "Heterogeneous thread scheduling", 2, 2, SafetyLevel.Moderate,
                "2 = prefer efficient cores. Drains less per task on big.LITTLE.");
        }
    }

    // ============================================================
    // Intent: Silent Efficiency — fan-noise minimization for office/media use.
    // ============================================================
    private static void BuildSilentEfficiency(GenCtx c)
    {
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MinState, "Minimum processor state", 5, 5, SafetyLevel.Safe, "Allow lowest P-state.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.MaxState, "Maximum processor state", 80, 70, SafetyLevel.Safe,
            "Cap below the boost-voltage spike that triggers fan ramp. Most knowledge work doesn't notice the cap.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostMode, "Processor boost mode", 0, 0, SafetyLevel.Safe, "Boost disabled.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.BoostPolicy, "Processor boost policy", 0, 0, SafetyLevel.Safe, "Boost disabled.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.CoreParkingMin, "Core parking — minimum cores", 0, 0, SafetyLevel.Safe, "Allow full parking.");
        c.Add(PowerSettingGuids.SubProcessor, PowerSettingGuids.Processor.SystemCoolingPolicy, "System cooling policy", 0, 0, SafetyLevel.Safe, "Passive cooling — throttle clocks before spinning fan up.");
        c.Add(PowerSettingGuids.SubUsb, PowerSettingGuids.Usb.SelectiveSuspend, "USB selective suspend", 1, 1, SafetyLevel.Safe, "Allowed.");
        c.Add(PowerSettingGuids.SubPcie, PowerSettingGuids.Pcie.AspmLinkState, "PCIe ASPM", 2, 2, SafetyLevel.Safe, "Maximum savings.");
    }

    // ============================================================
    // Name + description
    // ============================================================
    private static string BuildName(ProfileIntent intent, HardwareProfile profile, GenerationOptions options)
    {
        var baseName = intent.DisplayName();
        var suffix = options.CustomNameSuffix is { Length: > 0 } cs ? $" — {cs}" : "";
        return $"WinOpt: {baseName}{suffix}";
    }

    private static string BuildDescription(ProfileIntent intent, HardwareProfile profile)
    {
        var hardware = $"{profile.Cpu.Name.Trim()} ({profile.Cpu.PhysicalCores}c/{profile.Cpu.LogicalProcessors}t)";
        return $"{intent.Description()} Auto-generated for {hardware}.";
    }

    // ============================================================
    // Generation context — small helper struct for ergonomics.
    // ============================================================
    private readonly struct GenCtx
    {
        public readonly HardwareProfile Profile;
        public readonly GenerationOptions Options;
        public readonly List<PowerSettingDelta> Deltas;

        public GenCtx(HardwareProfile profile, GenerationOptions options, List<PowerSettingDelta> deltas)
        {
            Profile = profile; Options = options; Deltas = deltas;
        }

        public bool IsLaptop => Profile.IsLaptop;
        public bool IsHybrid => Profile.HasHybridCpu;
        public bool HasIntegratedGpu => Profile.Gpus.Any(g => g.Kind == GpuKind.Integrated);

        public void Add(Guid subgroup, Guid setting, string name, uint ac, uint dc, SafetyLevel safety, string rationale)
        {
            if (!Options.TargetBatterySide && !Profile.IsLaptop)
            {
                // Desktops: collapse DC to match AC, since DC only matters under UPS-DC mode and confusing values
                // there breaks user expectations.
                dc = ac;
            }
            Deltas.Add(new PowerSettingDelta(subgroup, setting, name, ac, dc, rationale, safety));
        }
    }
}
