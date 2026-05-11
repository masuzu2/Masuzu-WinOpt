using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.PerGame;

/// <summary>
/// Per-game optimizer. For every detected exe of the wrapped <see cref="KnownGameProfile"/>, writes
/// two anti-cheat-safe registry hints to <c>HKCU</c>:
/// <list type="bullet">
///   <item><c>AppCompatFlags\Layers</c> → <c>~ DISABLEDXMAXIMIZEDWINDOWEDMODE HIGHDPIAWARE</c> — forces real
///         exclusive full-screen and prevents per-monitor-DPI scaling stretching the game's framebuffer.</item>
///   <item><c>DirectX\UserGpuPreferences</c> → <c>GpuPreference=2;</c> — pins the game to the discrete GPU
///         on dual-GPU systems (laptops with iGPU + dGPU).</item>
/// </list>
/// Both writes are HKCU and don't manipulate the running process — anti-cheat (Vanguard / BattlEye /
/// EAC) tolerates them. Tweaks that actually modify priority class via IFEO would risk a ban.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class PerGameTweak : IGamingTweak, IExtensibleTargetTweak
{
    public const string LayersSubKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
    public const string GpuPrefsSubKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

    private const string LayerValue = "~ DISABLEDXMAXIMIZEDWINDOWEDMODE HIGHDPIAWARE";
    private const string GpuPrefValue = "GpuPreference=2;";

    private readonly KnownGameProfile _game;
    private readonly ILogger<PerGameTweak>? _logger;

    public PerGameTweak(KnownGameProfile game, ILogger<PerGameTweak>? logger = null)
    {
        _game = game;
        _logger = logger;
    }

    public KnownGameProfile Game => _game;

    public string Id => $"pergame_{_game.Id}";
    public string Title => $"{_game.Glyph}  {_game.DisplayName}";
    public string Description => $"Disable Fullscreen Optimizations + pin to high-performance GPU for every detected {_game.DisplayName} exe.";
    public string Rationale =>
        $"Searches {_game.CandidateExePaths.Count} known install paths for {_game.DisplayName}. For every " +
        $"binary found on disk, writes the FSO-off compatibility-layer hint and the dGPU preference. " +
        $"Anti-cheat-safe (HKCU, no IFEO, no process tampering).";
    public GamingCategory Category => GamingCategory.PerGame;
    public SafetyLevel Safety => SafetyLevel.Safe;
    public bool RequiresReboot => false;

    /// <summary>Real on-disk paths from the profile's candidate list.</summary>
    public IReadOnlyList<string> DetectedPaths
    {
        get
        {
            var list = new List<string>();
            foreach (var p in _game.CandidateExePaths)
            {
                try { if (File.Exists(p)) list.Add(p); }
                catch { /* path access denied is fine — skip */ }
            }
            return list;
        }
    }

    public TweakReading Read()
    {
        var paths = DetectedPaths;
        if (paths.Count == 0)
        {
            return new TweakReading("(not installed in any known path)", "no paths matched",
                IsAtRecommended: true, IsAbsent: true);
        }

        using var hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        using var layers = hkcu.OpenSubKey(LayersSubKey);
        using var gpu = hkcu.OpenSubKey(GpuPrefsSubKey);

        int applied = 0;
        foreach (var p in paths)
        {
            var l = layers?.GetValue(p) as string;
            var g = gpu?.GetValue(p) as string;
            bool lyrOk = !string.IsNullOrEmpty(l) && l.Contains("DISABLEDXMAXIMIZEDWINDOWEDMODE");
            bool gpuOk = !string.IsNullOrEmpty(g) && g.Contains("GpuPreference=2");
            if (lyrOk && gpuOk) applied++;
        }

        bool full = applied == paths.Count && paths.Count > 0;
        return new TweakReading(
            $"{applied}/{paths.Count} exe(s) optimized",
            string.Join("; ", paths),
            IsAtRecommended: full,
            IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (r.IsAbsent || r.IsAtRecommended) return null;
        return new TweakAction(
            TargetValueDisplay: $"Apply to {DetectedPaths.Count} exe(s)",
            TargetValueTechnical: $"FSO=off, GpuPreference=2 × {DetectedPaths.Count}",
            Reason: $"Force real fullscreen + dGPU pin for {_game.DisplayName}.");
    }

    public void Apply(TweakAction action)
    {
        var paths = DetectedPaths;
        if (paths.Count == 0)
        {
            _logger?.LogInformation("PerGameTweak {Id}: no installed exe paths found — skipping.", Id);
            return;
        }

        using var hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        using var layers = hkcu.CreateSubKey(LayersSubKey, writable: true);
        using var gpu = hkcu.CreateSubKey(GpuPrefsSubKey, writable: true);

        foreach (var p in paths)
        {
            layers!.SetValue(p, LayerValue, RegistryValueKind.String);
            gpu!.SetValue(p, GpuPrefValue, RegistryValueKind.String);
            _logger?.LogInformation("PerGameTweak {Id}: applied to {Path}", Id, p);
        }
    }

    public IEnumerable<RegistryTarget> GetTargets()
    {
        foreach (var p in DetectedPaths)
        {
            yield return new RegistryTarget(RegistryHive.CurrentUser, LayersSubKey, p);
            yield return new RegistryTarget(RegistryHive.CurrentUser, GpuPrefsSubKey, p);
        }
    }
}
