using WinOpt.Core.Models;

namespace WinOpt.Core.Abstractions;

/// <summary>Detects the local machine's hardware + OS facts.</summary>
public interface IHardwareAnalyzer
{
    /// <summary>Builds a fresh <see cref="HardwareProfile"/>. Safe to call repeatedly; no caching done here.</summary>
    Task<HardwareProfile> AnalyzeAsync(CancellationToken cancellationToken = default);
}
