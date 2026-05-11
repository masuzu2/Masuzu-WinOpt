using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;

namespace WinOpt.App.ViewModels;

public partial class HardwareViewModel : ObservableObject
{
    private readonly IHardwareAnalyzer _analyzer;
    private readonly ILogger<HardwareViewModel> _logger;

    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private HardwareProfile? _profile;
    [ObservableProperty] private string? _error;

    // Hero-card metrics
    [ObservableProperty] private string _heroTitle = "Analyzing…";
    [ObservableProperty] private string _heroSubtitle = "Running WMI + topology analysis";
    [ObservableProperty] private string _coreLine = "—";
    [ObservableProperty] private string _gpuLine = "—";
    [ObservableProperty] private string _memoryLine = "—";
    [ObservableProperty] private string _osLine = "—";

    public ObservableCollection<HardwareCard> Cards { get; } = new();
    public ObservableCollection<CapabilityChip> Capabilities { get; } = new();

    public HardwareViewModel(IHardwareAnalyzer analyzer, ILogger<HardwareViewModel> logger)
    {
        _analyzer = analyzer;
        _logger = logger;
        _ = AnalyzeAsync();
    }

    [RelayCommand]
    private async Task AnalyzeAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        Error = null;
        try
        {
            var p = await _analyzer.AnalyzeAsync();
            Profile = p;
            HeroTitle = p.Cpu.Name.Trim();
            HeroSubtitle = $"{p.Cpu.PhysicalCores} cores  •  {p.Cpu.LogicalProcessors} threads" +
                (p.Cpu.IsHybrid ? $"  •  {p.Cpu.PerformanceCoreCount}P + {p.Cpu.EfficiencyCoreCount}E" : "");
            CoreLine = $"{p.Cpu.MaxClockMHz} MHz max  •  L3 {p.Cpu.L3CacheKB / 1024.0:0.0} MB  •  {p.Cpu.Architecture}";
            GpuLine = p.Gpus.Count > 0 ? $"{p.Gpus[0].Name.Trim()}  •  {p.Gpus[0].Kind}" : "No GPU detected";
            MemoryLine = $"{p.Memory.TotalBytes / (1024d * 1024d * 1024d):0.#} GB" +
                (p.Memory.ConfiguredClockMHz > 0 ? $"  •  {p.Memory.ConfiguredClockMHz} MHz" : "") +
                $"  •  {p.Memory.ModuleCount} module(s)";
            OsLine = $"{p.Os.Caption.Trim()}  •  build {p.Os.BuildNumber}  •  {p.Os.Architecture}";

            RebuildCapabilities(p);
            RebuildCards(p);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Hardware analysis failed.");
            Error = ex.Message;
        }
        finally { IsLoading = false; }
    }

    private void RebuildCapabilities(HardwareProfile p)
    {
        Capabilities.Clear();
        if (p.Cpu.HasSmt)        Capabilities.Add(new CapabilityChip("SMT / HT"));
        if (p.Cpu.IsHybrid)      Capabilities.Add(new CapabilityChip("Hybrid CPU"));
        if (p.Cpu.HasAvx2)       Capabilities.Add(new CapabilityChip("AVX2"));
        if (p.Cpu.HasAvx512)     Capabilities.Add(new CapabilityChip("AVX-512"));
        if (p.HasDiscreteGpu)    Capabilities.Add(new CapabilityChip("Discrete GPU"));
        if (p.Storage.Any(s => s.Media == StorageMedia.Nvme)) Capabilities.Add(new CapabilityChip("NVMe"));
        if (p.IsLaptop)          Capabilities.Add(new CapabilityChip("Laptop / DC"));
        if (p.Os.RunningAsAdministrator) Capabilities.Add(new CapabilityChip("Admin", IsAccent: true));
        else Capabilities.Add(new CapabilityChip("NOT elevated", IsWarning: true));
    }

    private void RebuildCards(HardwareProfile p)
    {
        Cards.Clear();
        var cpu = p.Cpu;

        Cards.Add(new HardwareCard(
            "CPU", "🧠", cpu.Name.Trim(),
            new[]
            {
                ("Vendor / arch", $"{cpu.Manufacturer.Trim()} • {cpu.Architecture}"),
                ("Cores / threads", $"{cpu.PhysicalCores} cores / {cpu.LogicalProcessors} threads"
                    + (cpu.IsHybrid ? $"  ({cpu.PerformanceCoreCount}P + {cpu.EfficiencyCoreCount}E)" : "")),
                ("SMT / HT", cpu.HasSmt ? "Enabled" : "Disabled"),
                ("Max base clock", $"{cpu.MaxClockMHz} MHz"),
                ("L2 / L3 cache", $"{cpu.L2CacheKB / 1024.0:0.0} MB / {cpu.L3CacheKB / 1024.0:0.0} MB"),
                ("Vector ISA", JoinExtensions(cpu)),
                ("Socket", cpu.SocketDesignation ?? "unspecified"),
            }));

        for (int i = 0; i < p.Gpus.Count; i++)
        {
            var g = p.Gpus[i];
            Cards.Add(new HardwareCard(
                p.Gpus.Count > 1 ? $"GPU {i + 1}" : "GPU", "🎨", g.Name,
                new[]
                {
                    ("Vendor / kind", $"{g.Vendor} • {g.Kind}"),
                    ("VRAM", g.AdapterRamBytes > 0 ? $"{g.AdapterRamBytes / (1024d * 1024d * 1024d):0.0} GB" : "unknown"),
                    ("Driver", g.DriverVersion ?? "unknown"),
                    ("Driver date", g.DriverDate?.ToString("yyyy-MM-dd") ?? "unknown"),
                }));
        }

        Cards.Add(new HardwareCard(
            "Memory", "🧱",
            $"{p.Memory.TotalBytes / (1024d * 1024d * 1024d):0.#} GB across {p.Memory.ModuleCount} module(s)",
            new[]
            {
                ("Configured speed", $"{p.Memory.ConfiguredClockMHz} MHz"),
                ("Module max speed", $"{p.Memory.MaxClockMHz} MHz"),
                ("Form factor", p.Memory.FormFactor ?? "unknown"),
            }.Concat(p.Memory.Modules.Select((m, idx) =>
                ($"Module {idx + 1}",
                 $"{(m.CapacityBytes / (1024d * 1024d * 1024d)):0.#} GB • {m.SpeedMHz} MHz • {m.Manufacturer} {m.PartNumber}".Trim()))).ToArray()));

        foreach (var (disk, idx) in p.Storage.Select((d, i) => (d, i)))
        {
            Cards.Add(new HardwareCard(
                p.Storage.Count > 1 ? $"Storage {idx + 1}" : "Storage", "💾", disk.Model,
                new[]
                {
                    ("Media", disk.Media.ToString()),
                    ("Interface", disk.InterfaceType),
                    ("Capacity", $"{disk.SizeBytes / (1024d * 1024d * 1024d):0} GB"),
                    ("Firmware", disk.FirmwareRevision ?? "unknown"),
                    ("Serial", disk.SerialNumber ?? "unknown"),
                }));
        }

        if (p.Battery is { } b)
        {
            Cards.Add(new HardwareCard(
                "Battery", "🔋", b.Name,
                new[]
                {
                    ("Chemistry", b.Chemistry ?? "unknown"),
                    ("Design capacity", $"{b.DesignCapacityMwh} mWh"),
                    ("Full-charge capacity", $"{b.FullChargeCapacityMwh} mWh"),
                    ("Battery health", $"{b.HealthRatio:P0}"),
                    ("Charge remaining", $"{b.EstimatedChargeRemainingPct} %"),
                }));
        }

        Cards.Add(new HardwareCard(
            "Operating system", "🖥", p.Os.Caption,
            new[]
            {
                ("Version / build", $"{p.Os.Version}  ({p.Os.BuildNumber})"),
                ("Architecture", p.Os.Architecture),
                ("Total RAM", $"{p.Os.TotalVisibleMemoryBytes / (1024d * 1024d * 1024d):0.#} GB"),
                ("Machine name", p.Os.ComputerName),
                ("Server SKU", p.Os.IsServer ? "Yes" : "No"),
                ("Elevated", p.Os.RunningAsAdministrator ? "Yes" : "No — power writes will fail"),
            }));
    }

    private static string JoinExtensions(CpuInfo cpu)
    {
        var ext = new List<string>();
        if (cpu.HasAvx2) ext.Add("AVX2");
        if (cpu.HasAvx512) ext.Add("AVX-512");
        return ext.Count == 0 ? "Base ISA" : string.Join(" • ", ext);
    }
}

public sealed record HardwareCard(string Tag, string Glyph, string Subtitle, IReadOnlyList<(string Label, string Value)> Rows);

public sealed record CapabilityChip(string Label, bool IsAccent = false, bool IsWarning = false);
