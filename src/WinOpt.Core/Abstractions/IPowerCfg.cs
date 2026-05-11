namespace WinOpt.Core.Abstractions;

/// <summary>Low-level wrapper around the <c>powercfg.exe</c> command-line. Returns raw stdout, doesn't parse.</summary>
public interface IPowerCfg
{
    /// <summary>Runs <c>powercfg</c> with the given arguments. Throws <see cref="PowerCfgException"/> on non-zero exit.</summary>
    Task<string> RunAsync(string arguments, CancellationToken cancellationToken = default);

    /// <summary>Runs <c>powercfg</c> tolerantly — captures stderr + exit code instead of throwing, so callers can react to "setting not present" cases.</summary>
    Task<PowerCfgResult> TryRunAsync(string arguments, CancellationToken cancellationToken = default);
}

public readonly record struct PowerCfgResult(int ExitCode, string StdOut, string StdErr)
{
    public bool Success => ExitCode == 0;
}

public sealed class PowerCfgException : Exception
{
    public int ExitCode { get; }
    public string StdErr { get; }
    public PowerCfgException(int exitCode, string stdErr, string message) : base(message)
    {
        ExitCode = exitCode;
        StdErr = stdErr;
    }
}
