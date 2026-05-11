using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace WinOpt.Gaming;

/// <summary>
/// Exports the registry locations that gaming tweaks touch to a timestamped .reg file. Restoring is
/// done by running <c>regedit /s file.reg</c> — the standard Windows tool — rather than re-implementing
/// the .reg parser. Keeps WinOpt's restore path bug-compatible with everything users already know.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class GamingBackupService
{
    private readonly ILogger<GamingBackupService> _logger;

    public GamingBackupService(ILogger<GamingBackupService> logger) => _logger = logger;

    public string Directory
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinOpt", "GamingBackups");
            System.IO.Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>Exports every registry value targeted by <paramref name="targets"/> to a fresh .reg file.</summary>
    public string Snapshot(IEnumerable<RegistryTarget> targets)
    {
        var stamp = DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss");
        var path = Path.Combine(Directory, $"gaming-backup-{stamp}.reg");

        var sb = new StringBuilder();
        sb.AppendLine("Windows Registry Editor Version 5.00");
        sb.AppendLine();
        sb.AppendLine($"; WinOpt gaming-tweak backup taken {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"; Restore by double-clicking this file (Windows will prompt before applying).");
        sb.AppendLine();

        // Group by (hive, subkey) so we only write each [section] header once.
        var grouped = targets.GroupBy(t => (t.Hive, t.SubKey));
        foreach (var group in grouped)
        {
            var (hive, subkey) = group.Key;
            sb.AppendLine($"[{HivePrefix(hive)}\\{subkey}]");
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var key = root.OpenSubKey(subkey, writable: false);
            foreach (var target in group)
            {
                var v = key?.GetValue(target.ValueName);
                sb.AppendLine(FormatValueLine(target.ValueName, v));
            }
            sb.AppendLine();
        }

        File.WriteAllText(path, sb.ToString(), Encoding.Unicode);
        _logger.LogInformation("Gaming backup written to {Path}.", path);
        return path;
    }

    public IReadOnlyList<string> List()
    {
        if (!System.IO.Directory.Exists(Directory)) return Array.Empty<string>();
        return System.IO.Directory.EnumerateFiles(Directory, "gaming-backup-*.reg")
            .OrderByDescending(f => f)
            .ToList();
    }

    /// <summary>Runs <c>regedit /s</c> on the given .reg file. Caller must be elevated.</summary>
    public void Restore(string regFilePath)
    {
        if (!File.Exists(regFilePath)) throw new FileNotFoundException(regFilePath);
        var psi = new System.Diagnostics.ProcessStartInfo("regedit.exe", $"/s \"{regFilePath}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        var p = System.Diagnostics.Process.Start(psi);
        p?.WaitForExit(TimeSpan.FromSeconds(30));
        _logger.LogInformation("Restored gaming backup from {Path} (exit={Exit}).", regFilePath, p?.ExitCode);
    }

    private static string HivePrefix(RegistryHive hive) => hive switch
    {
        RegistryHive.LocalMachine => "HKEY_LOCAL_MACHINE",
        RegistryHive.CurrentUser  => "HKEY_CURRENT_USER",
        _ => hive.ToString(),
    };

    private static string FormatValueLine(string name, object? value)
    {
        if (value is null) return $";  \"{name}\" was not present (will be left absent on restore)";
        return value switch
        {
            int i  => $"\"{name}\"=dword:{unchecked((uint)i):x8}",
            uint u => $"\"{name}\"=dword:{u:x8}",
            string s => $"\"{name}\"=\"{Escape(s)}\"",
            _ => $";  \"{name}\" has unsupported type {value.GetType().Name}",
        };
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
}

/// <summary>Pointer to one registry value — used by the backup service to know what to snapshot.</summary>
public sealed record RegistryTarget(RegistryHive Hive, string SubKey, string ValueName);
