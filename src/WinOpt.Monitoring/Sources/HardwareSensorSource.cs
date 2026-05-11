using LibreHardwareMonitor.Hardware;
using Microsoft.Extensions.Logging;

namespace WinOpt.Monitoring.Sources;

/// <summary>
/// Reads CPU/GPU temperatures, package power, and clocks via <c>LibreHardwareMonitorLib</c>. Opening the
/// library loads the WinRing0 kernel driver — that's why this class isolates the dependency behind
/// <see cref="TryOpen"/>: if the driver fails (signed-driver enforcement, virtualized environment, etc.)
/// we set <see cref="IsAvailable"/> to false and the monitoring page falls back to perf-counter data only.
/// </summary>
internal sealed class HardwareSensorSource : IDisposable
{
    private readonly ILogger _logger;
    private Computer? _computer;

    public HardwareSensorSource(ILogger logger) => _logger = logger;

    public bool IsAvailable => _computer is not null;

    public bool TryOpen()
    {
        try
        {
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = true,
                IsStorageEnabled = false,     // expensive (SMART polling); not needed for the page
                IsMotherboardEnabled = false, // not needed
                IsControllerEnabled = false,
                IsNetworkEnabled = false,
                IsBatteryEnabled = false,
                IsPsuEnabled = false,
            };
            _computer.Open();
            _logger.LogInformation("LibreHardwareMonitor opened. {Count} hardware items detected.",
                _computer.Hardware.Count);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "LibreHardwareMonitor failed to open — temp/power/clock data unavailable.");
            _computer = null;
            return false;
        }
    }

    public void Sample(HardwareReadings into)
    {
        if (_computer is null) return;
        try
        {
            foreach (var hw in _computer.Hardware)
            {
                hw.Update();
                foreach (var sub in hw.SubHardware) sub.Update();
                ExtractFrom(hw, into);
                foreach (var sub in hw.SubHardware) ExtractFrom(sub, into);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Sensor sample failed this tick.");
        }
    }

    private static void ExtractFrom(IHardware hw, HardwareReadings into)
    {
        switch (hw.HardwareType)
        {
            case HardwareType.Cpu:
                ExtractCpu(hw, into);
                break;
            case HardwareType.GpuNvidia:
            case HardwareType.GpuAmd:
            case HardwareType.GpuIntel:
                ExtractGpu(hw, into);
                break;
        }
    }

    private static void ExtractCpu(IHardware hw, HardwareReadings into)
    {
        double? hottestCore = null;
        foreach (var s in hw.Sensors)
        {
            if (!s.Value.HasValue) continue;
            var v = (double)s.Value.Value;

            switch (s.SensorType)
            {
                case SensorType.Temperature:
                    // Prefer Package temp; fall back to highest core temp.
                    if (s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase))
                        into.CpuTempC = v;
                    else if (s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                        if (hottestCore is null || v > hottestCore) hottestCore = v;
                    break;
                case SensorType.Power when s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase):
                    into.CpuPackagePowerW = v;
                    break;
                case SensorType.Clock when s.Name.Contains("Core #1") || s.Name == "CPU Core #1":
                    into.CpuClockMHz = v;
                    break;
            }
        }
        if (into.CpuTempC is null && hottestCore is not null) into.CpuTempC = hottestCore;
    }

    private static void ExtractGpu(IHardware hw, HardwareReadings into)
    {
        foreach (var s in hw.Sensors)
        {
            if (!s.Value.HasValue) continue;
            var v = (double)s.Value.Value;

            switch (s.SensorType)
            {
                case SensorType.Temperature when s.Name == "GPU Core":
                    into.GpuTempC = v; break;
                case SensorType.Load when s.Name == "GPU Core":
                    into.GpuPercent = v; break;
                case SensorType.Power when s.Name is "GPU Package" or "GPU":
                    into.GpuPowerW = v; break;
                case SensorType.Clock when s.Name == "GPU Core":
                    into.GpuClockMHz = v; break;
                case SensorType.SmallData when s.Name.Contains("Memory Used"):
                    into.GpuMemoryUsedMB = v; break;
            }
        }
    }

    public void Dispose()
    {
        try { _computer?.Close(); }
        catch (Exception ex) { _logger.LogDebug(ex, "Failed closing LibreHardwareMonitor."); }
        _computer = null;
    }
}
