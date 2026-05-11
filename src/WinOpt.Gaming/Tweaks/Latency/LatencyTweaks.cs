using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks.Latency;

/// <summary>
/// <c>HKLM\SYSTEM\CurrentControlSet\Services\mouclass\Parameters\MouseDataQueueSize</c>. Number of
/// HID-report slots kept in kernel buffer before being delivered to the user-mode mouse stack.
/// Higher = handles bigger bursts; lower = lower latency when the queue is full briefly.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MouseDataQueueSizeTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Services\mouclass\Parameters";
    public const string ValueName = "MouseDataQueueSize";
    public const int RecommendedValue = 16;

    public string Id => "mouse_queue_size";
    public string Title => "Mouse Data Queue Size";
    public string Description => "Kernel HID-report queue depth. Smaller = lower worst-case input latency.";
    public string Rationale =>
        "The class driver holds at most this many HID reports before user-mode reads. Windows default is 100 " +
        "which is enormous on modern high-poll-rate mice (8 kHz mice generate reports every 125 µs). " +
        "Shrinking to 16 trims theoretical worst-case kernel buffering — improves the long tail of input " +
        "latency without dropping packets in any realistic scenario.";
    public GamingCategory Category => GamingCategory.Input;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => true;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(default — 100)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading($"{v}", $"{v}", IsAtRecommended: v == RecommendedValue, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction($"{RecommendedValue}", $"{RecommendedValue}",
            "Tighter kernel buffer = lower worst-case mouse latency.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, RecommendedValue);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, ValueName);
    }
}

/// <summary><c>...\Services\kbdclass\Parameters\KeyboardDataQueueSize</c>. Same idea, keyboard side.</summary>
[SupportedOSPlatform("windows")]
public sealed class KeyboardDataQueueSizeTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Services\kbdclass\Parameters";
    public const string ValueName = "KeyboardDataQueueSize";
    public const int RecommendedValue = 16;

    public string Id => "keyboard_queue_size";
    public string Title => "Keyboard Data Queue Size";
    public string Description => "Kernel keyboard HID queue depth. Smaller = lower worst-case key-event latency.";
    public string Rationale =>
        "Keyboard-class driver mirror of MouseDataQueueSize. Default 100 is enormous for a device that emits at " +
        "most a few hundred reports per second. Shrink to 16 for a tiny but real reduction in worst-case key " +
        "delivery latency.";
    public GamingCategory Category => GamingCategory.Input;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => true;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(default — 100)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading($"{v}", $"{v}", IsAtRecommended: v == RecommendedValue, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction($"{RecommendedValue}", $"{RecommendedValue}",
            "Tighter kernel buffer = lower worst-case keyboard latency.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, RecommendedValue);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, ValueName);
    }
}

/// <summary>
/// <c>HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\NoLazyMode</c> = 1
/// removes the multimedia scheduler's "lazy mode" — the kernel won't downshift CPU/timer resolution
/// when no MMCSS task is registered. Means game-launch-to-active-MMCSS transitions skip the warmup.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class NoLazyModeTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    public const string ValueName = "NoLazyMode";

    public string Id => "no_lazy_mode";
    public string Title => "MMCSS Lazy-Mode Disable";
    public string Description => "Keep the multimedia scheduler 'active' all the time so games never hit warm-up latency.";
    public string Rationale =>
        "Without an active MMCSS task the kernel relaxes timer resolution and scheduler hot-path. When a game " +
        "starts and registers an MMCSS Games task, there's a brief warm-up while the kernel re-tightens. " +
        "NoLazyMode=1 keeps the scheduler hot continuously.";
    public GamingCategory Category => GamingCategory.Scheduling;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(default — lazy mode on)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading(v == 1 ? "Disabled (kernel stays hot)" : "Enabled", $"{v}",
                               IsAtRecommended: v == 1, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction("Disabled (kernel stays hot)", "1", "Skip MMCSS warm-up on game launch.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, 1);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, ValueName);
    }
}

/// <summary>Forces USB Selective Suspend OFF system-wide. Stops USB HIDs from being parked into low-power between events.</summary>
[SupportedOSPlatform("windows")]
public sealed class UsbSelectiveSuspendOffTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string SubKey = @"SYSTEM\CurrentControlSet\Services\USB";
    public const string ValueName = "DisableSelectiveSuspend";

    public string Id => "usb_selective_suspend_off";
    public string Title => "USB Selective Suspend Off (global)";
    public string Description => "Prevents Windows from putting individual USB ports into D3 low-power.";
    public string Rationale =>
        "Selective Suspend saves a few mW per port but introduces ~1 ms wake-up latency the next time the device " +
        "transmits. For high-poll-rate gaming mice and audio, this is felt as a stutter on the first event after " +
        "idle. Disabling globally pairs with the matching power-plan tweak we apply via the Generator.";
    public GamingCategory Category => GamingCategory.Power;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        var v = Reg.ReadDword(root, SubKey, ValueName);
        return v is null
            ? new TweakReading("(default — selective suspend on)", "missing", IsAtRecommended: false, IsAbsent: true)
            : new TweakReading(v == 1 ? "Disabled" : "Enabled", $"{v}", IsAtRecommended: v == 1, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (!r.IsAbsent && r.IsAtRecommended) return null;
        return new TweakAction("Disabled", "1", "Keep USB ports awake — eliminate wake-up latency.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, 1);
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine, SubKey, ValueName);
    }
}
