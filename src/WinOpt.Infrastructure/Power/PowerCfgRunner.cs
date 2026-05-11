using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using WinOpt.Core.Abstractions;

namespace WinOpt.Infrastructure.Power;

/// <summary>
/// Thin wrapper around <c>powercfg.exe</c>. Only used for operations that aren't worth re-implementing
/// against PowrProf (export/import <c>.pow</c> files). The structural ops (list/duplicate/delete/get/set value)
/// live in <see cref="PowerPlanService"/> via PowrProf.dll to avoid breaking on localized Windows.
/// </summary>
public sealed class PowerCfgRunner : IPowerCfg
{
    private readonly ILogger<PowerCfgRunner> _logger;
    private readonly string _executablePath;

    public PowerCfgRunner(ILogger<PowerCfgRunner> logger)
    {
        _logger = logger;
        // Resolve via System32 explicitly — defends against a malicious powercfg.exe earlier in PATH.
        var system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        _executablePath = Path.Combine(system32, "powercfg.exe");
    }

    public async Task<string> RunAsync(string arguments, CancellationToken cancellationToken = default)
    {
        var result = await TryRunAsync(arguments, cancellationToken).ConfigureAwait(false);
        if (!result.Success)
        {
            throw new PowerCfgException(result.ExitCode, result.StdErr,
                $"powercfg {arguments} failed with exit code {result.ExitCode}: {result.StdErr.Trim()}");
        }
        return result.StdOut;
    }

    public async Task<PowerCfgResult> TryRunAsync(string arguments, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("powercfg {Args}", arguments);

        var psi = new ProcessStartInfo
        {
            FileName = _executablePath,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        using var process = new Process { StartInfo = psi };
        var stdOut = new StringBuilder();
        var stdErr = new StringBuilder();
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) stdOut.AppendLine(e.Data); };
        process.ErrorDataReceived  += (_, e) => { if (e.Data is not null) stdErr.AppendLine(e.Data); };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        return new PowerCfgResult(process.ExitCode, stdOut.ToString(), stdErr.ToString());
    }
}
