using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using WinOpt.Core.Models;
using WinOpt.Core.Tuning;

namespace WinOpt.Gaming.Tunables;

/// <summary>
/// Auto-tunes <c>HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\SystemResponsiveness</c>.
/// Controls the percentage of CPU that Windows reserves for non-MMCSS background work. Lower = more
/// for the foreground game; too low risks audio glitches (which is why we benchmark to find the
/// machine-specific sweet spot instead of blindly applying 10).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemResponsivenessTunable : ITunable
{
    public const string SubKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    public const string ValueName = "SystemResponsiveness";

    private readonly ILogger<SystemResponsivenessTunable>? _logger;
    private int _originalValue = 20;
    private bool _originalRead;

    public SystemResponsivenessTunable(ILogger<SystemResponsivenessTunable>? logger = null)
    {
        _logger = logger;
    }

    public string Id => "system_responsiveness";
    public string Title => "System Responsiveness";
    public string Description => "Percentage of CPU reserved for non-MMCSS background work. Lower = more for the foreground game.";

    public IReadOnlyList<TunableCandidate> Candidates { get; } = new[]
    {
        new TunableCandidate("0",  "Maximum foreground bias (risk: audio glitches on some systems).",                 0),
        new TunableCandidate("5",  "Aggressive — small reserve for background work.",                                 5),
        new TunableCandidate("10", "Microsoft's official low-latency value (recommended baseline).",                  10),
        new TunableCandidate("14", "Hybrid — used by some game-mode profiles.",                                       14),
        new TunableCandidate("20", "Windows default — conservative.",                                                 20),
    };

    public int SettleMs => 150;

    public bool IsApplicable(HardwareProfile hardware) => true;

    public Task BeginSweepAsync(CancellationToken cancellationToken)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        _originalValue = Reg.ReadDword(root, SubKey, ValueName) ?? 20;
        _originalRead = true;
        _logger?.LogDebug("SystemResponsiveness sweep starting (original: {Value}).", _originalValue);
        return Task.CompletedTask;
    }

    public Task ApplyCandidateAsync(int candidateIndex, CancellationToken cancellationToken)
    {
        int v = (int)Candidates[candidateIndex].Value;
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, v);
        return Task.CompletedTask;
    }

    public Task RestoreOriginalAsync(CancellationToken cancellationToken)
    {
        if (!_originalRead) return Task.CompletedTask;
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, _originalValue);
        return Task.CompletedTask;
    }

    public Task FinalizeWinnerAsync(int candidateIndex, CancellationToken cancellationToken)
    {
        int v = (int)Candidates[candidateIndex].Value;
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        Reg.WriteDword(root, SubKey, ValueName, v);
        _logger?.LogInformation("SystemResponsiveness finalized at {Value} (was {Original}).", v, _originalValue);
        return Task.CompletedTask;
    }
}
