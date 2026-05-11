using System.Management;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Extensions.Logging;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;

namespace WinOpt.Infrastructure.Hardware;

/// <summary>
/// Real hardware analyzer backed by WMI (<c>System.Management</c>) for vendor strings + capacities, and by
/// <see cref="CpuTopologyReader"/> for accurate physical-core / P-core / E-core counts.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiHardwareAnalyzer : IHardwareAnalyzer
{
    private readonly ILogger<WmiHardwareAnalyzer> _logger;

    public WmiHardwareAnalyzer(ILogger<WmiHardwareAnalyzer> logger) => _logger = logger;

    public Task<HardwareProfile> AnalyzeAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var cpu = ReadCpu();
            var gpus = ReadGpus();
            var memory = ReadMemory();
            var storage = ReadStorage();
            var battery = ReadBattery();
            var os = ReadOs();

            var profile = new HardwareProfile(cpu, gpus, memory, storage, battery, os, DateTimeOffset.UtcNow);
            _logger.LogInformation(
                "Hardware analyzed: {Cpu} ({P}P+{E}E/{L} logical), {GpuCount} GPU, {Ram} GB RAM, {DiskCount} disks, battery={HasBattery}.",
                cpu.Name, cpu.PerformanceCoreCount, cpu.EfficiencyCoreCount, cpu.LogicalProcessors,
                gpus.Count, memory.TotalBytes / (1024d * 1024d * 1024d), storage.Count, battery is not null);
            return profile;
        }, cancellationToken);
    }

    // ============================================================
    // CPU
    // ============================================================
    private CpuInfo ReadCpu()
    {
        var topology = CpuTopologyReader.Read();

        string name = "Unknown CPU", manufacturer = "Unknown", arch = "Unknown", socket = "";
        uint maxClockMHz = 0;

        using (var searcher = new ManagementObjectSearcher(
            "SELECT Name, Manufacturer, Architecture, MaxClockSpeed, SocketDesignation FROM Win32_Processor"))
        {
            foreach (ManagementObject mo in searcher.Get())
            {
                name = (mo["Name"] as string)?.Trim() ?? name;
                manufacturer = (mo["Manufacturer"] as string)?.Trim() ?? manufacturer;
                arch = DecodeArchitecture(mo["Architecture"]);
                maxClockMHz = ToUInt32(mo["MaxClockSpeed"]);
                socket = (mo["SocketDesignation"] as string)?.Trim() ?? "";
                break; // first physical package is representative
            }
        }

        var hasSmt = topology.LogicalProcessors > topology.PhysicalCores;
        var caps = CpuFeatureDetector.Detect();

        return new CpuInfo(
            Name: name,
            Manufacturer: manufacturer,
            Architecture: arch,
            PhysicalCores: topology.PhysicalCores,
            LogicalProcessors: topology.LogicalProcessors,
            PerformanceCoreCount: topology.PerformanceCores,
            EfficiencyCoreCount: topology.EfficiencyCores,
            NumaNodeCount: topology.NumaNodeCount,
            L2CacheKB: topology.L2KB,
            L3CacheKB: topology.L3KB,
            MaxClockMHz: maxClockMHz,
            HasSmt: hasSmt,
            HasAvx2: caps.Avx2,
            HasAvx512: caps.Avx512,
            SocketDesignation: string.IsNullOrWhiteSpace(socket) ? null : socket);
    }

    private static string DecodeArchitecture(object? raw)
    {
        if (raw is null) return "Unknown";
        return Convert.ToUInt16(raw) switch
        {
            0 => "x86",
            1 => "MIPS",
            5 => "ARM",
            6 => "ia64",
            9 => "x64",
            12 => "ARM64",
            _ => "Unknown",
        };
    }

    // ============================================================
    // GPU
    // ============================================================
    private IReadOnlyList<GpuInfo> ReadGpus()
    {
        var list = new List<GpuInfo>();
        using var searcher = new ManagementObjectSearcher(
            "SELECT Name, AdapterCompatibility, AdapterRAM, DriverVersion, DriverDate, VideoProcessor, PNPDeviceID FROM Win32_VideoController");
        foreach (ManagementObject mo in searcher.Get())
        {
            var name = (mo["Name"] as string)?.Trim() ?? "Unknown";
            var vendor = (mo["AdapterCompatibility"] as string)?.Trim() ?? "Unknown";
            var pnpId = (mo["PNPDeviceID"] as string)?.Trim() ?? "";

            var kind = ClassifyGpu(name, vendor, pnpId);

            ulong vram = 0;
            if (mo["AdapterRAM"] is uint ramUInt) vram = ramUInt;
            else if (mo["AdapterRAM"] is int ramInt && ramInt > 0) vram = (ulong)ramInt;

            DateTimeOffset? driverDate = null;
            if (mo["DriverDate"] is string ddRaw && !string.IsNullOrEmpty(ddRaw))
            {
                try { driverDate = ManagementDateTimeConverter.ToDateTime(ddRaw); }
                catch { driverDate = null; }
            }

            list.Add(new GpuInfo(
                Name: name,
                Vendor: vendor,
                Kind: kind,
                AdapterRamBytes: vram,
                DriverVersion: mo["DriverVersion"] as string,
                DriverDate: driverDate,
                VideoProcessor: mo["VideoProcessor"] as string));
        }
        return list;
    }

    private static GpuKind ClassifyGpu(string name, string vendor, string pnpId)
    {
        var lowName = name.ToLowerInvariant();
        var lowVendor = vendor.ToLowerInvariant();

        if (lowName.Contains("microsoft basic display") || lowName.Contains("virtual"))
            return GpuKind.Virtual;

        if (lowVendor.Contains("nvidia")) return GpuKind.Discrete;

        if (lowVendor.Contains("amd") || lowVendor.Contains("ati") || lowVendor.Contains("advanced micro"))
        {
            // Integrated Radeon Vega/RDNA APUs share the AMD vendor — fall back to PNPDeviceID heuristic.
            return pnpId.Contains("PCI\\VEN_1002&DEV_15", StringComparison.OrdinalIgnoreCase)
                ? GpuKind.Integrated
                : GpuKind.Discrete;
        }

        if (lowVendor.Contains("intel"))
        {
            // Intel discrete (Arc) tends to have "Arc" in the name; UHD/Iris/HD are integrated.
            return lowName.Contains("arc") ? GpuKind.Discrete : GpuKind.Integrated;
        }

        return GpuKind.Unknown;
    }

    // ============================================================
    // Memory
    // ============================================================
    private MemoryInfo ReadMemory()
    {
        var modules = new List<MemoryModule>();
        ulong total = 0;
        int configuredMHz = 0, maxMHz = 0;
        string? formFactor = null;

        using var searcher = new ManagementObjectSearcher(
            "SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber, FormFactor, BankLabel FROM Win32_PhysicalMemory");
        foreach (ManagementObject mo in searcher.Get())
        {
            ulong cap = ToUInt64(mo["Capacity"]);
            int speed = (int)ToUInt32(mo["Speed"]);
            int configured = (int)ToUInt32(mo["ConfiguredClockSpeed"]);
            var ff = DecodeFormFactor(mo["FormFactor"]);

            total += cap;
            if (configured > configuredMHz) configuredMHz = configured;
            if (speed > maxMHz) maxMHz = speed;
            formFactor ??= ff;

            modules.Add(new MemoryModule(
                Manufacturer: ((mo["Manufacturer"] as string) ?? "Unknown").Trim(),
                PartNumber: ((mo["PartNumber"] as string) ?? "").Trim(),
                CapacityBytes: cap,
                ConfiguredClockMHz: configured,
                SpeedMHz: speed,
                FormFactor: ff,
                BankLabel: mo["BankLabel"] as string));
        }

        return new MemoryInfo(total, modules.Count, configuredMHz, maxMHz, formFactor, modules);
    }

    private static string? DecodeFormFactor(object? raw)
    {
        if (raw is null) return null;
        return Convert.ToUInt16(raw) switch
        {
            8 => "DIMM",
            12 => "SO-DIMM",
            13 => "Micro-DIMM",
            _ => null,
        };
    }

    // ============================================================
    // Storage
    // ============================================================
    private IReadOnlyList<StorageInfo> ReadStorage()
    {
        var list = new List<StorageInfo>();

        // First pass: Win32_DiskDrive for vendor strings + capacities.
        using (var searcher = new ManagementObjectSearcher(
            "SELECT Model, SerialNumber, Size, InterfaceType, MediaType, Partitions, FirmwareRevision FROM Win32_DiskDrive"))
        {
            foreach (ManagementObject mo in searcher.Get())
            {
                var model = ((mo["Model"] as string) ?? "Unknown").Trim();
                var iface = ((mo["InterfaceType"] as string) ?? "Unknown").Trim();
                var size = ToUInt64(mo["Size"]);
                var serial = (mo["SerialNumber"] as string)?.Trim();
                var firmware = (mo["FirmwareRevision"] as string)?.Trim();
                var partitions = mo["Partitions"] is null ? (int?)null : (int)ToUInt32(mo["Partitions"]);

                var media = ClassifyMedia(model, iface);
                list.Add(new StorageInfo(model, serial, size, iface, media, partitions, firmware));
            }
        }

        // Second pass: MSFT_PhysicalDisk overrides MediaType when available (3 = HDD, 4 = SSD).
        try
        {
            var scope = new ManagementScope(@"\\.\Root\Microsoft\Windows\Storage");
            scope.Connect();
            using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(
                "SELECT FriendlyName, MediaType, BusType FROM MSFT_PhysicalDisk"));
            int idx = 0;
            foreach (ManagementObject mo in searcher.Get())
            {
                if (idx >= list.Count) break;
                ushort mediaType = mo["MediaType"] is null ? (ushort)0 : Convert.ToUInt16(mo["MediaType"]);
                ushort busType = mo["BusType"] is null ? (ushort)0 : Convert.ToUInt16(mo["BusType"]);
                var refined = (busType, mediaType) switch
                {
                    (17, _) => StorageMedia.Nvme,        // 17 = NVMe
                    (_, 4) => StorageMedia.Ssd,
                    (_, 3) => StorageMedia.Hdd,
                    _ => list[idx].Media,
                };
                if (refined != list[idx].Media)
                {
                    list[idx] = list[idx] with { Media = refined };
                }
                idx++;
            }
        }
        catch (ManagementException ex)
        {
            _logger.LogDebug(ex, "MSFT_PhysicalDisk query failed — keeping heuristic media types.");
        }

        return list;
    }

    private static StorageMedia ClassifyMedia(string model, string iface)
    {
        var m = model.ToLowerInvariant();
        if (m.Contains("nvme")) return StorageMedia.Nvme;
        if (m.Contains("ssd") || m.Contains("solid state")) return StorageMedia.Ssd;
        if (iface.Equals("SCSI", StringComparison.OrdinalIgnoreCase) && m.Contains("samsung")) return StorageMedia.Ssd;
        return StorageMedia.Hdd;
    }

    // ============================================================
    // Battery
    // ============================================================
    private BatteryInfo? ReadBattery()
    {
        BatteryInfo? result = null;
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, EstimatedChargeRemaining, Chemistry, DeviceID FROM Win32_Battery");
            foreach (ManagementObject mo in searcher.Get())
            {
                var name = (mo["Name"] as string) ?? "Battery";
                var charge = mo["EstimatedChargeRemaining"] is null ? 0 : Convert.ToInt32(mo["EstimatedChargeRemaining"]);
                var chemistry = DecodeBatteryChemistry(mo["Chemistry"]);
                result = new BatteryInfo(name, null, 0, 0, charge, chemistry, null);
                break;
            }

            if (result is null) return null;

            // FullChargedCapacity + DesignedCapacity live in the root\WMI namespace.
            int design = 0, full = 0;
            using (var s2 = new ManagementObjectSearcher(@"\\.\root\wmi",
                "SELECT DesignedCapacity FROM BatteryStaticData"))
            {
                foreach (ManagementObject mo in s2.Get())
                {
                    design = mo["DesignedCapacity"] is null ? 0 : Convert.ToInt32(mo["DesignedCapacity"]);
                    break;
                }
            }
            using (var s3 = new ManagementObjectSearcher(@"\\.\root\wmi",
                "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity"))
            {
                foreach (ManagementObject mo in s3.Get())
                {
                    full = mo["FullChargedCapacity"] is null ? 0 : Convert.ToInt32(mo["FullChargedCapacity"]);
                    break;
                }
            }

            return result with { DesignCapacityMwh = design, FullChargeCapacityMwh = full };
        }
        catch (ManagementException ex)
        {
            _logger.LogDebug(ex, "Battery WMI query failed — assuming desktop.");
            return null;
        }
    }

    private static string? DecodeBatteryChemistry(object? raw)
    {
        if (raw is null) return null;
        return Convert.ToUInt16(raw) switch
        {
            3 => "Lead-Acid",
            4 => "NiCd",
            5 => "NiMH",
            6 => "Li-ion",
            7 => "Zinc-air",
            8 => "Li-polymer",
            _ => null,
        };
    }

    // ============================================================
    // OS
    // ============================================================
    private OsInfo ReadOs()
    {
        string caption = "Unknown", version = "0.0", build = "0", arch = "x64";
        ulong memTotal = 0;
        bool isServer = false;
        string computer = Environment.MachineName;

        using (var searcher = new ManagementObjectSearcher(
            "SELECT Caption, Version, BuildNumber, OSArchitecture, TotalVisibleMemorySize, ProductType FROM Win32_OperatingSystem"))
        {
            foreach (ManagementObject mo in searcher.Get())
            {
                caption = ((mo["Caption"] as string) ?? caption).Trim();
                version = ((mo["Version"] as string) ?? version).Trim();
                build = ((mo["BuildNumber"] as string) ?? build).Trim();
                arch = ((mo["OSArchitecture"] as string) ?? arch).Trim();
                memTotal = ToUInt64(mo["TotalVisibleMemorySize"]) * 1024UL; // KB -> bytes
                isServer = ToUInt32(mo["ProductType"]) != 1; // 1 = workstation
                break;
            }
        }

        return new OsInfo(caption, version, build, arch, memTotal, isServer, computer, IsRunningAsAdmin());
    }

    private static bool IsRunningAsAdmin()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    // ============================================================
    // WMI helpers — values often arrive as ulong-wrapped strings or boxed primitives.
    // ============================================================
    private static uint ToUInt32(object? v) => v switch
    {
        null => 0u,
        uint u => u,
        int i => i < 0 ? 0u : (uint)i,
        long l => l < 0 ? 0u : (uint)l,
        ulong ul => (uint)ul,
        string s => uint.TryParse(s, out var p) ? p : 0u,
        _ => Convert.ToUInt32(v),
    };

    private static ulong ToUInt64(object? v) => v switch
    {
        null => 0UL,
        ulong u => u,
        uint i => i,
        long l => l < 0 ? 0UL : (ulong)l,
        string s => ulong.TryParse(s, out var p) ? p : 0UL,
        _ => Convert.ToUInt64(v),
    };
}
