using System.Runtime.Versioning;

namespace WinOpt.Gaming.Tweaks.Debloat;

/// <summary>Print Spooler. Required for printing — disable if you don't have a printer.</summary>
[SupportedOSPlatform("windows")]
public sealed class SpoolerServiceTweak : ServiceDisableTweakBase
{
    protected override string ServiceName => "Spooler";
    public override string Id => "svc_spooler";
    public override string Title => "Disable Print Spooler";
    public override string Description => "Required for printing only. Free a process + reduce PrintNightmare-style attack surface.";
    public override string Rationale =>
        "On a printer-less gaming PC the Spooler service runs idle, occasionally checks for printer events, " +
        "and is the path of choice for multiple historical Windows privilege-escalation CVEs. Disabling " +
        "removes both the running process and the attack surface.";
}

/// <summary>Themes (desktop theming). Not required to display — Windows falls back to classic look.</summary>
[SupportedOSPlatform("windows")]
public sealed class ThemesServiceTweak : ServiceDisableTweakBase
{
    protected override string ServiceName => "Themes";
    public override string Id => "svc_themes";
    public override string Title => "Disable Themes (classic look)";
    public override string Description => "Disables the visual theming service. Windows reverts to a flat classic look — saves a small amount of resources.";
    public override string Rationale =>
        "Themes is a minor service in modern Windows, but disabling it removes wallpaper / accent-color " +
        "background processing. Cosmetic trade-off — most extreme gamers don't notice the visual change.";
    public override Core.Models.SafetyLevel Safety => Core.Models.SafetyLevel.Moderate;
}

/// <summary>Bluetooth Support Service. Disable if no Bluetooth devices.</summary>
[SupportedOSPlatform("windows")]
public sealed class BluetoothServiceTweak : ServiceDisableTweakBase
{
    protected override string ServiceName => "bthserv";
    public override string Id => "svc_bluetooth";
    public override string Title => "Disable Bluetooth Support (bthserv)";
    public override string Description => "Disables the Bluetooth stack. Only relevant if you have no BT mouse/keyboard/headset.";
    public override string Rationale =>
        "Bluetooth Support keeps the BT radio in driver/host mode and runs background discovery / pairing tasks. " +
        "Disabling on a desktop with no BT devices frees a small amount of CPU + memory.";
}

/// <summary>Windows Error Reporting. Uploads crash dumps. Background-only.</summary>
[SupportedOSPlatform("windows")]
public sealed class WerSvcServiceTweak : ServiceDisableTweakBase
{
    protected override string ServiceName => "WerSvc";
    public override string Id => "svc_wer";
    public override string Title => "Disable Windows Error Reporting";
    public override string Description => "Stops the service that collects + uploads crash dumps to Microsoft.";
    public override string Rationale =>
        "On crash, this service collects a memory dump + queues it for upload. The upload phase can spike " +
        "disk + network. If you don't need MS crash analytics, disabling removes that background activity.";
    public override Core.Models.SafetyLevel Safety => Core.Models.SafetyLevel.Safe;
}

/// <summary>BITS — Background Intelligent Transfer Service. Used by Windows Update + AV definition downloads.</summary>
[SupportedOSPlatform("windows")]
public sealed class BitsServiceTweak : ServiceDisableTweakBase
{
    protected override string ServiceName => "BITS";
    public override string Id => "svc_bits";
    public override string Title => "Disable BITS (background downloader)";
    public override string Description => "Stops the throttled background download service used by Windows Update + Defender.";
    public override string Rationale =>
        "BITS aggressively pre-fetches updates. Sometimes this pumps tens of MB/s on an idle connection while " +
        "you're gaming, which inflates packet latency. Disabling stops the auto-downloads — you can re-enable " +
        "before running Windows Update manually.";
    public override Core.Models.SafetyLevel Safety => Core.Models.SafetyLevel.Moderate;
}

/// <summary>Remote Registry. Lets remote machines edit your registry. Should never be on unless you're the admin of a domain.</summary>
[SupportedOSPlatform("windows")]
public sealed class RemoteRegistryServiceTweak : ServiceDisableTweakBase
{
    protected override string ServiceName => "RemoteRegistry";
    public override string Id => "svc_remoteregistry";
    public override string Title => "Disable Remote Registry";
    public override string Description => "Closes the network-accessible registry editing endpoint.";
    public override string Rationale =>
        "Allows authenticated remote users to modify HKLM. Almost no consumer machine needs this on, and it's " +
        "another small process running. Cleanup + minor security win.";
    public override Core.Models.SafetyLevel Safety => Core.Models.SafetyLevel.Safe;
}
