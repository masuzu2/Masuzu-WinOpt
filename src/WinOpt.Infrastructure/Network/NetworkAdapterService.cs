using System.Management;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace WinOpt.Infrastructure.Network;

/// <summary>
/// One-stop service for: enumerating physical NICs, reading their per-NIC + per-interface +
/// global TCP-stack tweak state, writing individual values or full profiles, and snapshotting
/// the touched registry locations to a .reg backup before any change.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class NetworkAdapterService
{
    private const string NetworkAdapterClassGuid = "{4d36e972-e325-11ce-bfc1-08002be10318}";
    private const string ClassKeyRoot = @"SYSTEM\CurrentControlSet\Control\Class\" + NetworkAdapterClassGuid;
    private const string TcpipInterfacesRoot = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";

    private readonly ILogger<NetworkAdapterService> _logger;

    public NetworkAdapterService(ILogger<NetworkAdapterService> logger)
    {
        _logger = logger;
    }

    // ============================================================
    // ENUMERATION
    // ============================================================

    public IReadOnlyList<NetworkAdapterInfo> EnumerateActiveAdapters()
    {
        var adapters = new List<NetworkAdapterInfo>();
        var pnpToReg = BuildPnpInstanceToClassSubkeyIndex();

        // WMI: physical adapters only.
        using var searcher = new ManagementObjectSearcher(
            "SELECT Name, NetConnectionID, GUID, PNPDeviceID, MACAddress, Speed, NetConnectionStatus, AdapterType " +
            "FROM Win32_NetworkAdapter " +
            "WHERE PhysicalAdapter = TRUE AND PNPDeviceID IS NOT NULL");

        foreach (ManagementObject obj in searcher.Get())
        {
            try
            {
                var name = obj["Name"]?.ToString() ?? "Unknown";
                var connId = obj["NetConnectionID"]?.ToString();
                var guidRaw = obj["GUID"]?.ToString();   // {curly} GUID = NetCfgInstanceId
                var pnp = obj["PNPDeviceID"]?.ToString();
                var mac = obj["MACAddress"]?.ToString();
                var speedBps = obj["Speed"] is ulong s ? s : 0;
                var status = obj["NetConnectionStatus"] is uint st ? st : 0;
                var adapterType = obj["AdapterType"]?.ToString() ?? "";

                if (string.IsNullOrEmpty(guidRaw) || string.IsNullOrEmpty(pnp)) continue;

                // Map PNPDeviceID → Class subkey name (NNNN) via the index we built up front.
                string? classSubkey = null;
                if (pnpToReg.TryGetValue(pnp, out var match))
                    classSubkey = match;

                if (classSubkey is null)
                {
                    _logger.LogDebug("NIC {Name}: no matching Class subkey for PNP {Pnp}.", name, pnp);
                    continue;
                }

                var info = new NetworkAdapterInfo(
                    Name: name,
                    ConnectionName: connId ?? name,
                    InterfaceGuid: guidRaw,
                    ClassRegPath: $@"{ClassKeyRoot}\{classSubkey}",
                    InterfaceRegPath: $@"{TcpipInterfacesRoot}\{StripBraces(guidRaw)}",
                    MacAddress: mac,
                    LinkSpeedBps: speedBps,
                    IsConnected: status == 2,
                    AdapterType: adapterType);

                adapters.Add(info);
            }
            catch (Exception ex) { _logger.LogWarning(ex, "NIC enumeration: skipping adapter."); }
        }

        return adapters
            .OrderByDescending(a => a.IsConnected)
            .ThenBy(a => a.ConnectionName)
            .ToList();
    }

    /// <summary>
    /// Builds a map of <c>PNPDeviceID → Class subkey name</c> by walking the network-adapter Class
    /// key and reading each subkey's <c>MatchingDeviceId</c> / <c>DeviceInstanceID</c>. Cheaper than
    /// reading the property for every WMI enumeration row.
    /// </summary>
    private Dictionary<string, string> BuildPnpInstanceToClassSubkeyIndex()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var classKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default)
                .OpenSubKey(ClassKeyRoot);
            if (classKey is null) return map;

            foreach (var sub in classKey.GetSubKeyNames())
            {
                if (!int.TryParse(sub, out _)) continue;  // skip "Properties" etc.
                using var nic = classKey.OpenSubKey(sub);
                if (nic is null) continue;

                // PowerShell-equivalent: $nic.GetValue("DeviceInstanceID") OR MatchingDeviceId
                var instance = nic.GetValue("DeviceInstanceId") as string;
                if (!string.IsNullOrEmpty(instance))
                {
                    map[instance] = sub;
                }
                // Fallback: NetCfgInstanceId (the {GUID}) can also be used to cross-reference
                var cfgId = nic.GetValue("NetCfgInstanceId") as string;
                if (!string.IsNullOrEmpty(cfgId)) map[$"CFG:{cfgId}"] = sub;
            }
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Failed to index NIC Class subkeys."); }
        return map;
    }

    // ============================================================
    // READ STATE
    // ============================================================

    /// <summary>
    /// Reads current state for every tweak in the catalog against <paramref name="adapter"/>.
    /// Global-stack tweaks use the catalog's FixedRegPath. Per-NIC / per-interface tweaks use
    /// the adapter's paths.
    /// </summary>
    public IReadOnlyList<NetworkTweakState> ReadAllTweakStates(NetworkAdapterInfo adapter)
    {
        var states = new List<NetworkTweakState>(NetworkTweakCatalog.All.Count);
        foreach (var def in NetworkTweakCatalog.All)
        {
            states.Add(ReadTweakState(adapter, def));
        }
        return states;
    }

    public NetworkTweakState ReadTweakState(NetworkAdapterInfo adapter, NetworkTweakDef def)
    {
        var path = ResolveRegPath(adapter, def);
        if (path is null)
            return new NetworkTweakState(def, CurrentOptionIndex: -1, CurrentRaw: null, Supported: false);

        var rawObj = ReadValue(path, def.PropertyName);
        if (rawObj is null)
            return new NetworkTweakState(def, CurrentOptionIndex: -1, CurrentRaw: null, Supported: false);

        var rawStr = NormalizeForCompare(rawObj);
        int matchIdx = -1;
        for (int i = 0; i < def.Options.Count; i++)
        {
            if (NormalizeForCompare(def.Options[i].Value) == rawStr)
            {
                matchIdx = i;
                break;
            }
        }
        return new NetworkTweakState(def, CurrentOptionIndex: matchIdx, CurrentRaw: rawStr, Supported: true);
    }

    // ============================================================
    // APPLY
    // ============================================================

    public ApplyOutcome ApplyTweak(NetworkAdapterInfo adapter, NetworkTweakDef def, int optionIndex)
    {
        if (optionIndex < 0 || optionIndex >= def.Options.Count)
            return new ApplyOutcome(def.Id, Success: false, Error: "Option index out of range.");

        var path = ResolveRegPath(adapter, def);
        if (path is null)
            return new ApplyOutcome(def.Id, Success: false, Error: "No registry path for this section.");

        try
        {
            WriteValue(path, def.PropertyName, def.Options[optionIndex].Value, def.Kind);
            _logger.LogInformation("Applied {Tweak}={Value} on {Adapter}.", def.Id, def.Options[optionIndex].Display, adapter.ConnectionName);
            return new ApplyOutcome(def.Id, Success: true, Error: null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Apply {Tweak} on {Adapter} failed.", def.Id, adapter.ConnectionName);
            return new ApplyOutcome(def.Id, Success: false, Error: ex.Message);
        }
    }

    public BatchApplyOutcome ApplyProfile(NetworkAdapterInfo adapter, NetworkProfile profile)
    {
        var results = new List<ApplyOutcome>();
        foreach (var def in NetworkTweakCatalog.All)
        {
            if (!profile.Selections.TryGetValue(def.Id, out var optionIdx)) continue;
            // Only attempt if the registry path is reachable. ReadTweakState tells us if Supported.
            var state = ReadTweakState(adapter, def);
            if (!state.Supported && def.Section == NetworkTweakSection.AdapterAdvanced)
            {
                // Adapter doesn't expose this property — skip silently.
                continue;
            }
            results.Add(ApplyTweak(adapter, def, optionIdx));
        }
        return new BatchApplyOutcome(results);
    }

    public BatchApplyOutcome ApplyAllRecommended(NetworkAdapterInfo adapter)
    {
        var results = new List<ApplyOutcome>();
        foreach (var def in NetworkTweakCatalog.All)
        {
            var state = ReadTweakState(adapter, def);
            if (!state.Supported && def.Section == NetworkTweakSection.AdapterAdvanced) continue;
            results.Add(ApplyTweak(adapter, def, def.RecommendedIndex));
        }
        return new BatchApplyOutcome(results);
    }

    // ============================================================
    // BACKUP (.reg snapshot of every touched registry path)
    // ============================================================

    public string Snapshot(NetworkAdapterInfo adapter)
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinOpt", "NetworkBackups");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"network-{Sanitize(adapter.ConnectionName)}-{DateTime.Now:yyyyMMdd-HHmmss}.reg");

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Windows Registry Editor Version 5.00");
        sb.AppendLine();

        // Adapter Class key
        AppendKeyContents(sb, $@"HKEY_LOCAL_MACHINE\{adapter.ClassRegPath}");

        // Per-interface TCP key (if exists)
        AppendKeyContents(sb, $@"HKEY_LOCAL_MACHINE\{adapter.InterfaceRegPath}");

        // Global keys we touch
        var globalPaths = NetworkTweakCatalog.All
            .Where(d => d.Section == NetworkTweakSection.GlobalStack && !string.IsNullOrEmpty(d.FixedRegPath))
            .Select(d => d.FixedRegPath!)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var p in globalPaths) AppendKeyContents(sb, p);

        File.WriteAllText(path, sb.ToString(), System.Text.Encoding.Unicode);
        _logger.LogInformation("Network backup written: {Path}", path);
        return path;
    }

    public void Restore(string regFile)
    {
        if (!File.Exists(regFile)) throw new FileNotFoundException(regFile);
        var psi = new System.Diagnostics.ProcessStartInfo("regedit.exe", $"/s \"{regFile}\"")
        {
            UseShellExecute = true,
            CreateNoWindow = true,
        };
        var p = System.Diagnostics.Process.Start(psi)
                ?? throw new InvalidOperationException("Failed to start regedit.");
        p.WaitForExit(15_000);
    }

    // ============================================================
    // INTERNAL HELPERS
    // ============================================================

    private string? ResolveRegPath(NetworkAdapterInfo adapter, NetworkTweakDef def) => def.Section switch
    {
        NetworkTweakSection.AdapterAdvanced => adapter.ClassRegPath,
        NetworkTweakSection.PerInterfaceTcp => adapter.InterfaceRegPath,
        NetworkTweakSection.GlobalStack => StripHkeyPrefix(def.FixedRegPath),
        _ => null,
    };

    private static string? StripHkeyPrefix(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        const string p = @"HKEY_LOCAL_MACHINE\";
        return path.StartsWith(p, StringComparison.OrdinalIgnoreCase) ? path[p.Length..] : path;
    }

    private static object? ReadValue(string hklmPath, string name)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        using var key = root.OpenSubKey(hklmPath);
        return key?.GetValue(name);
    }

    private static void WriteValue(string hklmPath, string name, object value, NetworkTweakValueKind kind)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        using var key = root.CreateSubKey(hklmPath, writable: true)
            ?? throw new InvalidOperationException($"Cannot open or create {hklmPath}.");

        switch (kind)
        {
            case NetworkTweakValueKind.Dword:
                var i = value is int x ? x : Convert.ToInt32(value);
                key.SetValue(name, i, RegistryValueKind.DWord);
                break;
            case NetworkTweakValueKind.String:
            case NetworkTweakValueKind.Enum:
                key.SetValue(name, value.ToString() ?? "", RegistryValueKind.String);
                break;
        }
    }

    private static string NormalizeForCompare(object value)
    {
        return value switch
        {
            int i => i.ToString(System.Globalization.CultureInfo.InvariantCulture),
            uint u => unchecked((int)u).ToString(System.Globalization.CultureInfo.InvariantCulture),
            long l => l.ToString(System.Globalization.CultureInfo.InvariantCulture),
            string s => s.Trim(),
            _ => value.ToString() ?? "",
        };
    }

    private static string StripBraces(string guid) => guid.TrimStart('{').TrimEnd('}');

    private static string Sanitize(string s)
    {
        var bad = Path.GetInvalidFileNameChars();
        var arr = s.ToCharArray();
        for (int i = 0; i < arr.Length; i++) if (Array.IndexOf(bad, arr[i]) >= 0) arr[i] = '_';
        return new string(arr);
    }

    private static void AppendKeyContents(System.Text.StringBuilder sb, string fullPath)
    {
        // .reg-file format: header line "[full path]" then "name"=value lines.
        var hklmPath = fullPath.StartsWith(@"HKEY_LOCAL_MACHINE\", StringComparison.OrdinalIgnoreCase)
            ? fullPath[@"HKEY_LOCAL_MACHINE\".Length..]
            : fullPath;

        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default);
        using var key = root.OpenSubKey(hklmPath);
        if (key is null) return;

        sb.AppendLine($"[{fullPath}]");
        foreach (var name in key.GetValueNames())
        {
            var v = key.GetValue(name);
            var kind = key.GetValueKind(name);
            sb.Append('"').Append(EscapeRegName(name)).Append("\"=");
            switch (kind)
            {
                case RegistryValueKind.DWord:
                    sb.Append($"dword:{Convert.ToInt32(v):x8}");
                    break;
                case RegistryValueKind.String:
                case RegistryValueKind.ExpandString:
                    sb.Append('"').Append(EscapeRegString(v?.ToString() ?? "")).Append('"');
                    break;
                default:
                    // Unsupported type for this backup format — write a comment placeholder.
                    sb.Append("\"\"");
                    break;
            }
            sb.AppendLine();
        }
        sb.AppendLine();
    }

    private static string EscapeRegName(string name) => name.Replace("\\", "\\\\").Replace("\"", "\\\"");
    private static string EscapeRegString(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
}

public sealed record NetworkAdapterInfo(
    string Name,
    string ConnectionName,
    string InterfaceGuid,
    string ClassRegPath,
    string InterfaceRegPath,
    string? MacAddress,
    ulong LinkSpeedBps,
    bool IsConnected,
    string AdapterType)
{
    public string LinkSpeedDisplay => LinkSpeedBps switch
    {
        0 => "—",
        < 1_000_000_000 => $"{LinkSpeedBps / 1_000_000d:0} Mb/s",
        _ => $"{LinkSpeedBps / 1_000_000_000d:0.#} Gb/s",
    };
    public string Subtitle => IsConnected
        ? $"Connected · {LinkSpeedDisplay}" + (string.IsNullOrEmpty(MacAddress) ? "" : $" · {MacAddress}")
        : "Not connected";
}

public sealed record NetworkTweakState(
    NetworkTweakDef Def,
    int CurrentOptionIndex,
    string? CurrentRaw,
    bool Supported);

public sealed record ApplyOutcome(string TweakId, bool Success, string? Error);
public sealed record BatchApplyOutcome(IReadOnlyList<ApplyOutcome> Results)
{
    public int SucceededCount => Results.Count(r => r.Success);
    public int FailedCount => Results.Count(r => !r.Success);
}
