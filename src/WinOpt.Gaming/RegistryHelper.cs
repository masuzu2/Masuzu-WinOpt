using System.Runtime.Versioning;
using Microsoft.Win32;

namespace WinOpt.Gaming;

/// <summary>
/// Thin, defensive registry helpers used by every tweak. All read methods return null for missing
/// keys/values so tweaks can render "absent" without try/catching everywhere.
/// </summary>
[SupportedOSPlatform("windows")]
public static class Reg
{
    public static int? ReadDword(RegistryKey root, string subkey, string name)
    {
        using var key = root.OpenSubKey(subkey, writable: false);
        var v = key?.GetValue(name);
        return v switch
        {
            int i => i,
            uint u => unchecked((int)u),
            long l => unchecked((int)l),
            _ => null,
        };
    }

    public static string? ReadString(RegistryKey root, string subkey, string name)
    {
        using var key = root.OpenSubKey(subkey, writable: false);
        return key?.GetValue(name) as string;
    }

    public static void WriteDword(RegistryKey root, string subkey, string name, int value)
    {
        using var key = root.CreateSubKey(subkey, writable: true)
            ?? throw new InvalidOperationException($"Unable to open {root.Name}\\{subkey} for write.");
        key.SetValue(name, value, RegistryValueKind.DWord);
    }

    public static void WriteString(RegistryKey root, string subkey, string name, string value)
    {
        using var key = root.CreateSubKey(subkey, writable: true)
            ?? throw new InvalidOperationException($"Unable to open {root.Name}\\{subkey} for write.");
        key.SetValue(name, value, RegistryValueKind.String);
    }

    /// <summary>Convenience: format an int as the .reg file dword literal (8 hex digits).</summary>
    public static string FormatDword(int v) => $"dword:{unchecked((uint)v):x8}";
}

/// <summary>
/// Backup helpers — exports a single registry value to a .reg file fragment line.
/// </summary>
[SupportedOSPlatform("windows")]
public static class RegBackup
{
    public static string ExportValue(RegistryHive hive, string subkey, string valueName)
    {
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
        using var key = root.OpenSubKey(subkey, writable: false);
        var raw = key?.GetValue(valueName);
        var hivePrefix = hive switch
        {
            RegistryHive.LocalMachine => "HKEY_LOCAL_MACHINE",
            RegistryHive.CurrentUser  => "HKEY_CURRENT_USER",
            RegistryHive.Users        => "HKEY_USERS",
            _ => hive.ToString(),
        };

        var header = $"[{hivePrefix}\\{subkey}]";
        if (raw is null) return header + Environment.NewLine + $";  \"{valueName}\" was not present" + Environment.NewLine;

        var line = raw switch
        {
            int i  => $"\"{valueName}\"={Reg.FormatDword(i)}",
            uint u => $"\"{valueName}\"={Reg.FormatDword(unchecked((int)u))}",
            string s => $"\"{valueName}\"=\"{Escape(s)}\"",
            _ => $";  \"{valueName}\"=(unsupported type {raw.GetType().Name})",
        };
        return header + Environment.NewLine + line + Environment.NewLine;
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
