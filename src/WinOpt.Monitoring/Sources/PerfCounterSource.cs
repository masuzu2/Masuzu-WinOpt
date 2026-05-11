using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;

namespace WinOpt.Monitoring.Sources;

/// <summary>
/// Pulls CPU% (total + per-core), RAM usage, and disk% via Windows performance counters. These counters
/// require the Performance Counter service (running by default) but no admin rights to read.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class PerfCounterSource : IDisposable
{
    private readonly ILogger _logger;
    private readonly PerformanceCounter? _cpuTotal;
    private readonly PerformanceCounter? _memAvail;
    private readonly PerformanceCounter? _diskTotal;
    private readonly PerformanceCounter?[] _perCore;
    private readonly ulong _totalPhysicalBytes;

    public PerfCounterSource(ILogger logger)
    {
        _logger = logger;
        _totalPhysicalBytes = ReadTotalPhysicalMemory();

        // Each counter constructor can throw if the category isn't registered. Defend against that —
        // typical Windows installs always have them but corporate hardening sometimes disables them.
        _cpuTotal  = TryCreate("Processor", "% Processor Time", "_Total");
        _memAvail  = TryCreate("Memory", "Available Bytes", null);
        _diskTotal = TryCreate("PhysicalDisk", "% Disk Time", "_Total");

        var coreCount = Environment.ProcessorCount;
        _perCore = new PerformanceCounter?[coreCount];
        for (int i = 0; i < coreCount; i++)
        {
            _perCore[i] = TryCreate("Processor", "% Processor Time", i.ToString());
        }

        // First NextValue() always returns 0 — prime so the first real sample is meaningful.
        try
        {
            _cpuTotal?.NextValue();
            _diskTotal?.NextValue();
            foreach (var c in _perCore) c?.NextValue();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "PerformanceCounter priming failed; values may be 0 for the first sample.");
        }
    }

    public void Sample(HardwareReadings into)
    {
        try
        {
            if (_cpuTotal is not null) into.CpuPercent = _cpuTotal.NextValue();

            var perCore = new double[_perCore.Length];
            for (int i = 0; i < _perCore.Length; i++)
                perCore[i] = _perCore[i]?.NextValue() ?? 0;
            into.PerCorePercent = perCore;

            if (_memAvail is not null && _totalPhysicalBytes > 0)
            {
                var avail = (ulong)Math.Max(0, _memAvail.NextValue());
                into.RamTotalBytes = _totalPhysicalBytes;
                into.RamUsedBytes = _totalPhysicalBytes > avail ? _totalPhysicalBytes - avail : 0;
            }

            // % Disk Time can exceed 100 on multi-spindle systems; clamp for display.
            if (_diskTotal is not null)
                into.DiskActivePercent = Math.Min(100, _diskTotal.NextValue());
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogDebug(ex, "Performance counter read failed this tick.");
        }
    }

    public void Dispose()
    {
        _cpuTotal?.Dispose();
        _memAvail?.Dispose();
        _diskTotal?.Dispose();
        foreach (var c in _perCore) c?.Dispose();
    }

    private PerformanceCounter? TryCreate(string category, string counter, string? instance)
    {
        try
        {
            return instance is null
                ? new PerformanceCounter(category, counter, readOnly: true)
                : new PerformanceCounter(category, counter, instance, readOnly: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to create PerformanceCounter {Cat}/{Counter}/{Instance}.", category, counter, instance);
            return null;
        }
    }

    // ============================================================
    // Total physical memory via GlobalMemoryStatusEx — faster than WMI and doesn't need MMF spin-up.
    // ============================================================

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    private static ulong ReadTotalPhysicalMemory()
    {
        var status = new MEMORYSTATUSEX();
        status.dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>();
        return GlobalMemoryStatusEx(ref status) ? status.ullTotalPhys : 0;
    }
}
