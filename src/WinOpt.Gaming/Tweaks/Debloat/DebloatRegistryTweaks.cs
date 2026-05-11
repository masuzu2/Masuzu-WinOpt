using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks.Debloat;

/// <summary>
/// <c>HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\AllowTelemetry</c> = 0 forces telemetry
/// to "Security" level (the minimum permitted on consumer Windows). Combined with DiagTrack disable
/// this fully gags the diagnostic-data pipeline.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class TelemetryRegTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SOFTWARE\Policies\Microsoft\Windows\DataCollection";
    public const string ValueName = "AllowTelemetry";

    public string Id => "telemetry_off";
    public string Title => "Set telemetry to Security only";
    public string Description => "Forces the lowest permitted Windows telemetry level via Group Policy.";
    public string Rationale =>
        "AllowTelemetry=0 instructs the OS to gather only the minimum security-relevant telemetry. Combined " +
        "with the DiagTrack service disable, this eliminates almost all background telemetry network activity.";
    public GamingCategory Category => GamingCategory.Cleanup;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(absent — full telemetry)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading(v == 0 ? "Security only" : $"Level {v}", $"{v}", IsAtRecommended: v == 0, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction("Security only", "0", "Force minimum telemetry level.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, 0);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, ValueName);
    }
}

/// <summary><c>HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Search\AllowCortana</c> = 0 disables Cortana globally.</summary>
[SupportedOSPlatform("windows")]
public sealed class CortanaRegTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SOFTWARE\Policies\Microsoft\Windows\Windows Search";
    public const string ValueName = "AllowCortana";

    public string Id => "cortana_off";
    public string Title => "Disable Cortana";
    public string Description => "Group-policy switch that fully disables Cortana.";
    public string Rationale =>
        "Cortana runs background processes for voice activation, web suggestions, and reminders. Disabling " +
        "frees the SearchHost / Cortana processes and stops their disk / network activity.";
    public GamingCategory Category => GamingCategory.Cleanup;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(absent — Cortana enabled)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading(v == 0 ? "Disabled" : "Enabled", $"{v}", IsAtRecommended: v == 0, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction("Disabled", "0", "Disable Cortana globally.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, 0);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, ValueName);
    }
}

/// <summary>
/// Sets <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects\VisualFXSetting=2</c>
/// (Adjust for best performance) — disables most of the eye-candy that costs frame time on
/// integrated GPUs and during heavy GPU contention.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class VisualEffectsPerfTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects";
    public const string ValueName = "VisualFXSetting";

    public string Id => "visual_effects_perf";
    public string Title => "Visual Effects → Best Performance";
    public string Description => "Disables Windows animations, shadow effects, fade transitions, etc.";
    public string Rationale =>
        "Equivalent to System Properties → Advanced → Performance Settings → \"Adjust for best performance\". " +
        "Removes desktop compositor overhead (animations, peek, smooth-scroll, shadows). Most visible win is " +
        "on integrated GPUs and during Alt+Tab in/out of full-screen games.";
    public GamingCategory Category => GamingCategory.Graphics;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(default — let Windows choose)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading(v switch { 1 => "Best appearance", 2 => "Best performance", 3 => "Custom", _ => v.ToString()! }, $"{v}",
                               IsAtRecommended: v == 2, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction("Best performance", "2", "Disable visual effects for max FPS.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, 2);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.CurrentUser, SubKey, ValueName);
    }
}

/// <summary>
/// <c>HKCU\System\GameConfigStore\GameDVR_FSEBehavior</c> = 2 and <c>GameDVR_FSEBehaviorMode</c> = 2 tells
/// the kernel to actually use exclusive full-screen mode for DXGI apps — bypassing the desktop compositor
/// and giving the lowest possible display latency for full-screen games.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class FullscreenOptimizationsGlobalTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"System\GameConfigStore";

    public string Id => "fso_global";
    public string Title => "Allow True Exclusive Fullscreen (FSE)";
    public string Description => "Lets games use true exclusive full-screen mode instead of borderless-windowed.";
    public string Rationale =>
        "Windows defaults to running every game through DWM (the desktop compositor) as borderless windowed. " +
        "That adds one frame of latency and prevents driver-side optimizations. Setting GameDVR_FSEBehavior=2 + " +
        "GameDVR_FSEBehaviorMode=2 makes the DXGI runtime honor true exclusive full-screen requests.";
    public GamingCategory Category => GamingCategory.Graphics;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        var b = Reg.ReadDword(root, SubKey, "GameDVR_FSEBehavior");
        var m = Reg.ReadDword(root, SubKey, "GameDVR_FSEBehaviorMode");
        bool ok = b == 2 && m == 2;
        return new TweakReading(
            ok ? "Exclusive FSE allowed" : "Borderless / DWM-compositor",
            $"behavior={b?.ToString() ?? "—"} mode={m?.ToString() ?? "—"}",
            IsAtRecommended: ok,
            IsAbsent: b is null && m is null);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (r.IsAtRecommended) return null;
        return new TweakAction("Exclusive FSE allowed", "behavior=2 mode=2", "Let games bypass DWM.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        Reg.WriteDword(root, SubKey, "GameDVR_FSEBehavior", 2);
        Reg.WriteDword(root, SubKey, "GameDVR_FSEBehaviorMode", 2);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.CurrentUser, SubKey, "GameDVR_FSEBehavior");
        yield return new RegistryTarget(RegistryHive.CurrentUser, SubKey, "GameDVR_FSEBehaviorMode");
    }
}

/// <summary>
/// Force <c>HKCU\Software\Microsoft\GameBar\AutoGameModeEnabled</c> = 1 + AllowAutoGameMode = 1.
/// Lets Windows automatically activate the high-performance MMCSS Games profile when a known game starts.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class GameModeAutoTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"Software\Microsoft\GameBar";

    public string Id => "game_mode_auto";
    public string Title => "Enable Auto Game Mode";
    public string Description => "Lets Windows auto-activate Game Mode (MMCSS Games + priority boost) when a known game starts.";
    public string Rationale =>
        "Game Mode tells the OS to suppress non-critical background work and elevate the foreground game's " +
        "scheduling priority. Auto Game Mode triggers it without you having to flip the switch in Settings.";
    public GamingCategory Category => GamingCategory.Scheduling;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        var a = Reg.ReadDword(root, SubKey, "AutoGameModeEnabled");
        var b = Reg.ReadDword(root, SubKey, "AllowAutoGameMode");
        bool ok = a == 1 && b == 1;
        return new TweakReading(
            ok ? "Auto Game Mode on" : "Off / partial",
            $"auto={a?.ToString() ?? "—"} allow={b?.ToString() ?? "—"}",
            IsAtRecommended: ok,
            IsAbsent: a is null && b is null);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (r.IsAtRecommended) return null;
        return new TweakAction("Auto Game Mode on", "auto=1 allow=1", "Enable automatic Game Mode.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        Reg.WriteDword(root, SubKey, "AutoGameModeEnabled", 1);
        Reg.WriteDword(root, SubKey, "AllowAutoGameMode", 1);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.CurrentUser, SubKey, "AutoGameModeEnabled");
        yield return new RegistryTarget(RegistryHive.CurrentUser, SubKey, "AllowAutoGameMode");
    }
}

/// <summary>
/// Disables Background Apps via <c>HKCU\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications\GlobalUserDisabled</c> = 1.
/// Stops the laundry list of UWP apps from running silently — saves CPU + memory.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class BackgroundAppsOffTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications";

    public string Id => "background_apps_off";
    public string Title => "Disable Background UWP Apps";
    public string Description => "Globally stops Microsoft Store apps from running in the background.";
    public string Rationale =>
        "Even when you're not using them, Mail / Calendar / Skype / News / etc. tick in the background for " +
        "live tile updates. Disabling globally frees scheduler quantum + memory and stops their disk + network activity.";
    public GamingCategory Category => GamingCategory.Cleanup;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, "GlobalUserDisabled");
        return v is null
            ? new TweakReading("(default — background apps enabled)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading(v == 1 ? "Disabled" : "Enabled", $"{v}", IsAtRecommended: v == 1, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction("Disabled", "1", "Globally disable UWP background apps.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        Reg.WriteDword(root, SubKey, "GlobalUserDisabled", 1);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.CurrentUser, SubKey, "GlobalUserDisabled");
    }
}
