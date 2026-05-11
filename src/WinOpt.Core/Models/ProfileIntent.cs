namespace WinOpt.Core.Models;

/// <summary>The high-level optimization goal. The generator translates this + hardware facts into concrete deltas.</summary>
public enum ProfileIntent
{
    /// <summary>Maximum performance, headroom for FPS stability, minimal sleep transitions.</summary>
    Gaming,

    /// <summary>Lowest possible DPC/input/audio latency. Disables ASPM, USB suspend, deep C-states.</summary>
    UltraLowLatency,

    /// <summary>All-out performance for benchmarks/competitive use. No throttling, no parking.</summary>
    ExtremePerformance,

    /// <summary>Smarter-than-default Windows balanced. Keeps efficiency but removes lag-inducing defaults.</summary>
    IntelligentBalanced,

    /// <summary>Sustained multi-threaded workloads (compile, render, simulate). Favors thermals + sustained clocks.</summary>
    WorkstationCreator,

    /// <summary>Battery-first laptop mode with learned aggressive throttling on DC.</summary>
    BatterySaverAi,

    /// <summary>Aggressive efficiency + fan-noise reduction for media/office work.</summary>
    SilentEfficiency,
}

public static class ProfileIntentExtensions
{
    public static string DisplayName(this ProfileIntent intent) => intent switch
    {
        ProfileIntent.Gaming => "AI Gaming",
        ProfileIntent.UltraLowLatency => "Ultra Low Latency",
        ProfileIntent.ExtremePerformance => "Extreme Performance",
        ProfileIntent.IntelligentBalanced => "Intelligent Balanced",
        ProfileIntent.WorkstationCreator => "Workstation / Creator",
        ProfileIntent.BatterySaverAi => "AI Battery Saver",
        ProfileIntent.SilentEfficiency => "Silent Efficiency",
        _ => intent.ToString(),
    };

    public static string Description(this ProfileIntent intent) => intent switch
    {
        ProfileIntent.Gaming
            => "Headroom for stable frame pacing; trims USB/PCIe latency sources without going to extremes.",
        ProfileIntent.UltraLowLatency
            => "Pins clocks high and disables every Windows power-saving knob that causes DPC spikes.",
        ProfileIntent.ExtremePerformance
            => "Maximum sustained boost. No parking, no throttling — hottest and loudest profile.",
        ProfileIntent.IntelligentBalanced
            => "Removes the worst defaults from Windows Balanced while keeping idle savings.",
        ProfileIntent.WorkstationCreator
            => "Favors sustained multi-core clocks and predictable thermals over peak boost.",
        ProfileIntent.BatterySaverAi
            => "Aggressive DC-side throttling that adapts to detected battery wear and workload.",
        ProfileIntent.SilentEfficiency
            => "Caps boost and prefers parked cores to minimize fan noise during light work.",
        _ => string.Empty,
    };
}
