using System.Runtime.Versioning;
using Microsoft.Win32;
using WinOpt.Core.Models;

namespace WinOpt.Gaming.Tweaks.Debloat;

/// <summary>
/// Common base for "disable this Windows service" tweaks. Reads the current start type from
/// <c>HKLM\SYSTEM\CurrentControlSet\Services\&lt;name&gt;\Start</c> (2=Auto, 3=Manual, 4=Disabled)
/// and writes Disabled via <c>sc.exe config &lt;name&gt; start=disabled</c>.
/// </summary>
[SupportedOSPlatform("windows")]
public abstract class ServiceDisableTweakBase : IGamingTweak, IExtensibleTargetTweak
{
    protected abstract string ServiceName { get; }
    public abstract string Id { get; }
    public abstract string Title { get; }
    public abstract string Description { get; }
    public abstract string Rationale { get; }
    public GamingCategory Category => GamingCategory.Cleanup;
    public virtual SafetyLevel Safety => SafetyLevel.Moderate;
    public virtual bool RequiresReboot => false;

    public TweakReading Read()
    {
        var start = ServiceControl.ReadStartType(ServiceName);
        if (start is null)
            return new TweakReading("(service not installed)", "absent", IsAtRecommended: true, IsAbsent: true);
        var status = start switch
        {
            0 => "Boot",
            1 => "System",
            2 => "Auto",
            3 => "Manual",
            4 => "Disabled",
            _ => start.ToString()!,
        };
        return new TweakReading(status, $"start={start}", IsAtRecommended: start == 4, IsAbsent: false);
    }

    public TweakAction? Recommend(HardwareProfile hardware)
    {
        var r = Read();
        if (r.IsAbsent || r.IsAtRecommended) return null;
        return new TweakAction("Disabled", "start=4 (Disabled)",
            $"Disable the {ServiceName} service so it stops consuming CPU + I/O.");
    }

    public void Apply(TweakAction action) => ServiceControl.Disable(ServiceName);

    public IEnumerable<RegistryTarget> GetTargets()
    {
        yield return new RegistryTarget(RegistryHive.LocalMachine,
            $@"SYSTEM\CurrentControlSet\Services\{ServiceName}", "Start");
    }
}

/// <summary>"Connected User Experiences and Telemetry" — Windows telemetry uploader.</summary>
[SupportedOSPlatform("windows")]
public sealed class DiagTrackServiceTweak : ServiceDisableTweakBase
{
    protected override string ServiceName => "DiagTrack";
    public override string Id => "svc_diagtrack";
    public override string Title => "Disable DiagTrack (Telemetry uploader)";
    public override string Description => "Stops the service that uploads Windows telemetry back to Microsoft.";
    public override string Rationale =>
        "DiagTrack uploads usage stats over the network in the background. Disabling it saves a few MB of " +
        "memory and small but measurable network + disk activity. Does not break anything end-user-facing.";
}

/// <summary>Application-level push messaging — Microsoft store, etc. Not needed for gaming.</summary>
[SupportedOSPlatform("windows")]
public sealed class DmwappushServiceTweak : ServiceDisableTweakBase
{
    protected override string ServiceName => "dmwappushservice";
    public override string Id => "svc_dmwappush";
    public override string Title => "Disable Device Management Wireless App Push";
    public override string Description => "WAP push messaging for MDM-managed devices. Useless on a home gaming PC.";
    public override string Rationale =>
        "Used by Microsoft Intune / enterprise MDM. On a personal gaming machine it just runs idle. Safe to disable.";
}

/// <summary>SysMain (formerly Superfetch). Predictive caching service. Worth disabling on SSDs.</summary>
[SupportedOSPlatform("windows")]
public sealed class SysMainServiceTweak : ServiceDisableTweakBase
{
    protected override string ServiceName => "SysMain";
    public override string Id => "svc_sysmain";
    public override string Title => "Disable SysMain (Superfetch / prefetch)";
    public override string Description => "Predictive memory caching. Helpful on HDDs, mostly wasted on SSDs.";
    public override string Rationale =>
        "Pre-loads frequently-used apps into RAM. On an SSD the predicted page hits are already fast, while " +
        "SysMain's background I/O steals SSD bandwidth from active workloads (including the game). " +
        "Disable if your boot drive is SSD/NVMe.";
}

/// <summary>WSearch (Windows Search indexer). High CPU + disk under heavy game install/update workloads.</summary>
[SupportedOSPlatform("windows")]
public sealed class WSearchServiceTweak : ServiceDisableTweakBase
{
    protected override string ServiceName => "WSearch";
    public override string Id => "svc_wsearch";
    public override string Title => "Disable Windows Search indexer";
    public override string Description => "Stops the background filesystem indexer.";
    public override string Rationale =>
        "Search indexing scans the disk continuously and can take 5–15% CPU + significant I/O while running. " +
        "If you rarely use Start-menu file search, disabling it is a clean win. You can still find files via " +
        "File Explorer's slow-search (full path scan) when needed.";
}

/// <summary>Xbox Live Auth Manager. Required for Xbox sign-in but not for most games.</summary>
[SupportedOSPlatform("windows")]
public sealed class XblAuthManagerServiceTweak : ServiceDisableTweakBase
{
    protected override string ServiceName => "XblAuthManager";
    public override string Id => "svc_xbl_auth";
    public override string Title => "Disable Xbox Live Auth Manager";
    public override string Description => "Background service for Xbox Live identity. Only used by Microsoft Store games.";
    public override string Rationale =>
        "If you don't play Microsoft Store / Xbox app titles, this service idles in the background. Disable to " +
        "free a small amount of memory + remove a network-poll background task.";
    public override SafetyLevel Safety => SafetyLevel.Safe;
}

/// <summary>Xbox Game Save service. Cloud-saves for MS Store games.</summary>
[SupportedOSPlatform("windows")]
public sealed class XblGameSaveServiceTweak : ServiceDisableTweakBase
{
    protected override string ServiceName => "XblGameSave";
    public override string Id => "svc_xbl_save";
    public override string Title => "Disable Xbox Game Save";
    public override string Description => "Cloud-saves syncing for Xbox / MS Store games.";
    public override string Rationale =>
        "Background sync of game saves to the cloud. Disable if you don't use MS Store games.";
    public override SafetyLevel Safety => SafetyLevel.Safe;
}
