using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks;

/// <summary>
/// <c>HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games</c> —
/// the Multimedia Class Scheduler Service (MMCSS) task profile. Games that call
/// <c>AvSetMmThreadCharacteristics("Games")</c> get scheduled under this profile; tuning the profile
/// affects every modern engine (Unreal, Unity, Source, idTech, Frostbite) and most launchers.
/// </summary>
/// <remarks>
/// We tune four values together:
/// <list type="bullet">
///   <item><c>GPU Priority</c> (DWORD) — already 8 on stock Windows; we just verify.</item>
///   <item><c>Priority</c> (DWORD) — base scheduler priority for threads in this MMCSS class. Stock: 2.
///         Recommended: 6 (high) — gives the game's render thread first dibs.</item>
///   <item><c>Scheduling Category</c> (REG_SZ) — Stock: "Medium". Recommended: "High".</item>
///   <item><c>SFIO Priority</c> (REG_SZ) — disk-IO priority. Stock: "Normal". Recommended: "High".</item>
/// </list>
/// All four are well-documented Microsoft MMCSS knobs.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class GamesTaskProfileTweak : IGamingTweak
{
    public const string SubKey =
        @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";

    public string Id => "games_task_profile";
    public string Title => "MMCSS \"Games\" task profile";
    public string Description => "Boost the scheduler profile applied to AvSetMmThreadCharacteristics(\"Games\").";
    public string Rationale =>
        "Sets the Multimedia Class Scheduler Service profile's GPU priority (8), thread priority (6 = high), " +
        "scheduling category (High), and SFIO priority (High). Every modern game engine registers under this " +
        "profile for its render/audio threads; tuning the profile boosts those specific threads without " +
        "globally raising priorities (which would break Windows fairness).";
    public GamingCategory Category => GamingCategory.Multimedia;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    private static readonly (string Name, RegistryValueKind Kind, object Value)[] Targets = new (string, RegistryValueKind, object)[]
    {
        ("GPU Priority",          RegistryValueKind.DWord,  8),
        ("Priority",              RegistryValueKind.DWord,  6),
        ("Scheduling Category",   RegistryValueKind.String, "High"),
        ("SFIO Priority",         RegistryValueKind.String, "High"),
    };

    public TweakReading Read()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        using var key = root.OpenSubKey(SubKey);
        if (key is null) return new TweakReading("(profile missing)", "missing", false, true);

        bool allOptimal = true;
        var parts = new List<string>(Targets.Length);
        foreach (var (name, kind, expected) in Targets)
        {
            var actual = key.GetValue(name);
            bool match;
            string display;
            if (actual is null) { match = false; display = $"{name}=(missing)"; }
            else if (kind == RegistryValueKind.DWord)
            {
                var i = Convert.ToInt32(actual);
                match = i == (int)expected;
                display = $"{name}={i}";
            }
            else
            {
                var s = actual.ToString() ?? "";
                match = s.Equals((string)expected, StringComparison.OrdinalIgnoreCase);
                display = $"{name}={s}";
            }
            if (!match) allOptimal = false;
            parts.Add(display);
        }
        return new TweakReading(
            CurrentValueDisplay: string.Join(", ", parts),
            CurrentValueTechnical: string.Join("\n", parts),
            IsAtRecommended: allOptimal,
            IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (r.IsAtRecommended && !r.IsAbsent) return null;
        return new TweakAction(
            TargetValueDisplay: "GPU Priority=8, Priority=6, Scheduling Category=High, SFIO Priority=High",
            TargetValueTechnical: "GPU Priority=8 / Priority=6 / Sched=High / SFIO=High",
            Reason: "Raise the MMCSS \"Games\" task profile to High across all four scheduler attributes.");
    }

    public void Apply(TweakAction action)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        using var key = root.CreateSubKey(SubKey, writable: true)
            ?? throw new InvalidOperationException("Unable to open Games task profile.");
        foreach (var (name, kind, value) in Targets)
        {
            key.SetValue(name, value, kind);
        }
    }
}
