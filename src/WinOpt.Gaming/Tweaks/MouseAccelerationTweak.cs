using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks;

/// <summary>
/// <c>HKCU\Control Panel\Mouse</c>. Windows mouse acceleration ("Enhance pointer precision") nonlinearly
/// scales mouse delta — death in competitive shooters where consistent muscle memory matters. Disabled by
/// setting <c>MouseSpeed=0</c> and both threshold values to <c>0</c>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MouseAccelerationTweak : IGamingTweak
{
    public const string SubKey = @"Control Panel\Mouse";
    private static readonly (string Name, string Value)[] Targets = new (string, string)[]
    {
        ("MouseSpeed",      "0"),
        ("MouseThreshold1", "0"),
        ("MouseThreshold2", "0"),
    };

    public string Id => "mouse_acceleration";
    public string Title => "Disable mouse acceleration";
    public string Description => "Linear 1:1 mouse input — required for consistent aim in competitive games.";
    public string Rationale =>
        "Windows \"Enhance pointer precision\" applies a non-linear curve to mouse motion. Identical hand " +
        "movements produce different cursor distances based on velocity, so muscle memory built in one " +
        "session doesn't carry to the next. Setting these three HKCU values disables the acceleration " +
        "engine without changing reported DPI.";
    public GamingCategory Category => GamingCategory.Input;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        using var key = root.OpenSubKey(SubKey);
        if (key is null) return new TweakReading("(missing)", "missing", false, true);

        var parts = new List<string>(Targets.Length);
        bool allZero = true;
        foreach (var (name, _) in Targets)
        {
            var v = key.GetValue(name)?.ToString() ?? "(missing)";
            if (v != "0") allZero = false;
            parts.Add($"{name}={v}");
        }
        return new TweakReading(string.Join(", ", parts), string.Join("\n", parts), allZero, false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (r.IsAtRecommended && !r.IsAbsent) return null;
        return new TweakAction(
            TargetValueDisplay: "MouseSpeed=0, both thresholds=0",
            TargetValueTechnical: "MouseSpeed=0\nMouseThreshold1=0\nMouseThreshold2=0",
            Reason: "Disable nonlinear acceleration for consistent aim.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        using var key = root.CreateSubKey(SubKey, writable: true)
            ?? throw new InvalidOperationException("Unable to open HKCU\\Control Panel\\Mouse.");
        foreach (var (name, value) in Targets)
        {
            key.SetValue(name, value, RegistryValueKind.String);
        }
    }
}
