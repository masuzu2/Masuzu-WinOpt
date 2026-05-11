using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Models;
using WinOpt.Core.PowerSettings;

namespace WinOpt.Infrastructure.Power;

/// <summary>
/// Implements <see cref="IPowerPlanService"/> against <c>powrprof.dll</c>. Falls back to <c>powercfg.exe</c>
/// for export/import (file-format ops) since the PowrProf surface for those is undocumented.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class PowerPlanService : IPowerPlanService
{
    private readonly IPowerCfg _powerCfg;
    private readonly ILogger<PowerPlanService> _logger;

    private static readonly Regex ImportedGuidRegex = new(
        @"(?<guid>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})",
        RegexOptions.Compiled);

    public PowerPlanService(IPowerCfg powerCfg, ILogger<PowerPlanService> logger)
    {
        _powerCfg = powerCfg;
        _logger = logger;
    }

    // ============================================================
    // List + active scheme
    // ============================================================

    public Task<IReadOnlyList<PowerPlan>> ListAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<PowerPlan>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var active = GetActiveSchemeBlocking();

            var plans = new List<PowerPlan>();
            uint index = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var guid = Guid.Empty;
                uint size = (uint)Marshal.SizeOf<Guid>();
                var status = PowrProf.PowerEnumerate(
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    PowrProf.PowerDataAccessor.ACCESS_SCHEME,
                    index,
                    ref guid,
                    ref size);

                if (status == PowrProf.ERROR_NO_MORE_ITEMS) break;
                if (status != PowrProf.ERROR_SUCCESS)
                {
                    throw new InvalidOperationException(
                        $"PowerEnumerate failed at index {index} with Win32 error {status}.");
                }

                var name = ReadSchemeFriendlyName(guid) ?? guid.ToString("D");
                var description = ReadSchemeDescription(guid);
                plans.Add(new PowerPlan
                {
                    Id = guid,
                    Name = name,
                    Description = description,
                    IsActive = guid == active,
                });
                index++;
            }

            _logger.LogInformation("Enumerated {Count} power schemes (active: {Active}).", plans.Count, active);
            return plans;
        }, cancellationToken);
    }

    public Task<Guid> GetActiveAsync(CancellationToken cancellationToken = default)
        => Task.Run(() => GetActiveSchemeBlocking(), cancellationToken);

    private static Guid GetActiveSchemeBlocking()
    {
        var status = PowrProf.PowerGetActiveScheme(IntPtr.Zero, out var ptr);
        if (status != PowrProf.ERROR_SUCCESS)
        {
            throw new InvalidOperationException($"PowerGetActiveScheme failed with Win32 error {status}.");
        }
        try
        {
            return Marshal.PtrToStructure<Guid>(ptr);
        }
        finally
        {
            PowrProf.LocalFree(ptr);
        }
    }

    public Task SetActiveAsync(Guid planId, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var guid = planId;
            var status = PowrProf.PowerSetActiveScheme(IntPtr.Zero, ref guid);
            if (status != PowrProf.ERROR_SUCCESS)
            {
                throw new InvalidOperationException(
                    $"PowerSetActiveScheme({planId:D}) failed with Win32 error {status}. " +
                    "Administrator privileges are typically required.");
            }
            _logger.LogInformation("Active power scheme set to {PlanId}.", planId);
        }, cancellationToken);
    }

    // ============================================================
    // Duplicate / delete / rename
    // ============================================================

    public Task<Guid> DuplicateAsync(Guid sourcePlanId, string? newName = null, string? newDescription = null, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var source = sourcePlanId;
            var destPtr = IntPtr.Zero;
            var status = PowrProf.PowerDuplicateScheme(IntPtr.Zero, ref source, ref destPtr);
            if (status != PowrProf.ERROR_SUCCESS || destPtr == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    $"PowerDuplicateScheme({sourcePlanId:D}) failed with Win32 error {status}.");
            }

            Guid newGuid;
            try
            {
                newGuid = Marshal.PtrToStructure<Guid>(destPtr);
            }
            finally
            {
                PowrProf.LocalFree(destPtr);
            }

            if (newName is not null)
            {
                WriteSchemeFriendlyName(newGuid, newName);
            }
            if (newDescription is not null)
            {
                WriteSchemeDescription(newGuid, newDescription);
            }

            _logger.LogInformation("Duplicated scheme {Source} -> {Dest} (\"{Name}\").", sourcePlanId, newGuid, newName);
            return newGuid;
        }, cancellationToken);
    }

    public Task DeleteAsync(Guid planId, CancellationToken cancellationToken = default)
    {
        return Task.Run(async () =>
        {
            var active = await GetActiveAsync(cancellationToken).ConfigureAwait(false);
            if (active == planId)
            {
                throw new InvalidOperationException("Refusing to delete the currently active power scheme.");
            }

            var guid = planId;
            var status = PowrProf.PowerDeleteScheme(IntPtr.Zero, ref guid);
            if (status != PowrProf.ERROR_SUCCESS)
            {
                throw new InvalidOperationException(
                    $"PowerDeleteScheme({planId:D}) failed with Win32 error {status}.");
            }
            _logger.LogInformation("Deleted power scheme {PlanId}.", planId);
        }, cancellationToken);
    }

    public Task RenameAsync(Guid planId, string newName, string? newDescription = null, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            WriteSchemeFriendlyName(planId, newName);
            if (newDescription is not null) WriteSchemeDescription(planId, newDescription);
        }, cancellationToken);
    }

    // ============================================================
    // Settings: load + apply
    // ============================================================

    public Task LoadSettingsAsync(PowerPlan plan, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            plan.Settings.Clear();

            uint sgIndex = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var subgroup = Guid.Empty;
                uint size = (uint)Marshal.SizeOf<Guid>();
                var sgStatus = PowrProf.PowerEnumerate(
                    IntPtr.Zero,
                    GuidToHGlobal(plan.Id, out var planPtr),
                    IntPtr.Zero,
                    PowrProf.PowerDataAccessor.ACCESS_SUBGROUP,
                    sgIndex,
                    ref subgroup,
                    ref size);
                Marshal.FreeHGlobal(planPtr);

                if (sgStatus == PowrProf.ERROR_NO_MORE_ITEMS) break;
                if (sgStatus != PowrProf.ERROR_SUCCESS) break;

                var settingsMap = new Dictionary<Guid, PowerSettingValues>();
                uint setIndex = 0;
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var setting = Guid.Empty;
                    uint setSize = (uint)Marshal.SizeOf<Guid>();
                    var setPtr = GuidToHGlobal(plan.Id, out var p1);
                    var sgPtr = GuidToHGlobal(subgroup, out var p2);
                    var setStatus = PowrProf.PowerEnumerate(
                        IntPtr.Zero,
                        setPtr,
                        sgPtr,
                        PowrProf.PowerDataAccessor.ACCESS_INDIVIDUAL_SETTING,
                        setIndex,
                        ref setting,
                        ref setSize);
                    Marshal.FreeHGlobal(p1);
                    Marshal.FreeHGlobal(p2);

                    if (setStatus == PowrProf.ERROR_NO_MORE_ITEMS) break;
                    if (setStatus != PowrProf.ERROR_SUCCESS) break;

                    var planGuid = plan.Id;
                    var sg = subgroup;
                    var sg2 = setting;

                    var acStatus = PowrProf.PowerReadACValueIndex(IntPtr.Zero, ref planGuid, ref sg, ref sg2, out var ac);
                    var dcStatus = PowrProf.PowerReadDCValueIndex(IntPtr.Zero, ref planGuid, ref sg, ref sg2, out var dc);
                    if (acStatus == PowrProf.ERROR_SUCCESS || dcStatus == PowrProf.ERROR_SUCCESS)
                    {
                        settingsMap[setting] = new PowerSettingValues(
                            acStatus == PowrProf.ERROR_SUCCESS ? ac : 0,
                            dcStatus == PowrProf.ERROR_SUCCESS ? dc : 0);
                    }
                    setIndex++;
                }

                if (settingsMap.Count > 0) plan.Settings[subgroup] = settingsMap;
                sgIndex++;
            }

            _logger.LogDebug("Loaded {SubgroupCount} subgroups for plan {PlanId}.", plan.Settings.Count, plan.Id);
        }, cancellationToken);
    }

    public Task<bool> ApplySettingAsync(Guid planId, Guid subgroupGuid, Guid settingGuid, uint acValue, uint dcValue, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var p = planId; var sg = subgroupGuid; var s = settingGuid;
            var acStatus = PowrProf.PowerWriteACValueIndex(IntPtr.Zero, ref p, ref sg, ref s, acValue);
            var dcStatus = PowrProf.PowerWriteDCValueIndex(IntPtr.Zero, ref p, ref sg, ref s, dcValue);

            if (acStatus == PowrProf.ERROR_FILE_NOT_FOUND && dcStatus == PowrProf.ERROR_FILE_NOT_FOUND)
            {
                _logger.LogDebug("Setting {Setting} not present on this build — skipped.", settingGuid);
                return false;
            }

            if (acStatus != PowrProf.ERROR_SUCCESS)
                throw new InvalidOperationException($"PowerWriteACValueIndex failed: Win32 error {acStatus}.");
            if (dcStatus != PowrProf.ERROR_SUCCESS)
                throw new InvalidOperationException($"PowerWriteDCValueIndex failed: Win32 error {dcStatus}.");

            // PowerSetActiveScheme is the documented way to flush pending changes into the active scheme.
            // Calling it on the currently active scheme is the supported no-op pattern for "commit".
            var active = GetActiveSchemeBlocking();
            if (active == planId)
            {
                var a = planId;
                PowrProf.PowerSetActiveScheme(IntPtr.Zero, ref a);
            }
            return true;
        }, cancellationToken);
    }

    // ============================================================
    // Export / import (via powercfg.exe — file format ops)
    // ============================================================

    public async Task ExportAsync(Guid planId, string filePath, CancellationToken cancellationToken = default)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        await _powerCfg.RunAsync($"/export \"{filePath}\" {planId:D}", cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Exported {PlanId} -> {File}.", planId, filePath);
    }

    public async Task<Guid> ImportAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(filePath)) throw new FileNotFoundException("Power plan file not found.", filePath);

        var stdOut = await _powerCfg.RunAsync($"/import \"{filePath}\"", cancellationToken).ConfigureAwait(false);
        var match = ImportedGuidRegex.Match(stdOut);
        if (!match.Success || !Guid.TryParse(match.Groups["guid"].Value, out var guid))
        {
            throw new InvalidOperationException(
                $"powercfg /import succeeded but output didn't contain a GUID. Output:\n{stdOut}");
        }
        _logger.LogInformation("Imported {File} -> {PlanId}.", filePath, guid);
        return guid;
    }

    // ============================================================
    // Helpers
    // ============================================================

    private static IntPtr GuidToHGlobal(Guid value, out IntPtr ptr)
    {
        ptr = Marshal.AllocHGlobal(Marshal.SizeOf<Guid>());
        Marshal.StructureToPtr(value, ptr, false);
        return ptr;
    }

    private static string? ReadSchemeFriendlyName(Guid schemeGuid) =>
        ReadStringBuffer((IntPtr buf, ref uint size) =>
        {
            var g = schemeGuid;
            return PowrProf.PowerReadFriendlyName(IntPtr.Zero, ref g, IntPtr.Zero, IntPtr.Zero, buf, ref size);
        });

    private static string? ReadSchemeDescription(Guid schemeGuid) =>
        ReadStringBuffer((IntPtr buf, ref uint size) =>
        {
            var g = schemeGuid;
            return PowrProf.PowerReadDescription(IntPtr.Zero, ref g, IntPtr.Zero, IntPtr.Zero, buf, ref size);
        });

    private static void WriteSchemeFriendlyName(Guid schemeGuid, string name)
    {
        var bytes = System.Text.Encoding.Unicode.GetBytes(name + '\0');
        var ptr = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, ptr, bytes.Length);
            var g = schemeGuid;
            var status = PowrProf.PowerWriteFriendlyName(IntPtr.Zero, ref g, IntPtr.Zero, IntPtr.Zero, ptr, (uint)bytes.Length);
            if (status != PowrProf.ERROR_SUCCESS)
                throw new InvalidOperationException($"PowerWriteFriendlyName failed with Win32 error {status}.");
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    private static void WriteSchemeDescription(Guid schemeGuid, string description)
    {
        var bytes = System.Text.Encoding.Unicode.GetBytes(description + '\0');
        var ptr = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, ptr, bytes.Length);
            var g = schemeGuid;
            var status = PowrProf.PowerWriteDescription(IntPtr.Zero, ref g, IntPtr.Zero, IntPtr.Zero, ptr, (uint)bytes.Length);
            if (status != PowrProf.ERROR_SUCCESS)
                throw new InvalidOperationException($"PowerWriteDescription failed with Win32 error {status}.");
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    private delegate uint StringReader(IntPtr buffer, ref uint size);

    private static string? ReadStringBuffer(StringReader reader)
    {
        uint size = 0;
        // First call sizes the buffer.
        reader(IntPtr.Zero, ref size);
        if (size == 0) return null;

        var ptr = Marshal.AllocHGlobal((int)size);
        try
        {
            var status = reader(ptr, ref size);
            if (status != PowrProf.ERROR_SUCCESS) return null;
            return Marshal.PtrToStringUni(ptr);
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }
}
