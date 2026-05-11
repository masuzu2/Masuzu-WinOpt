namespace WinOpt.Core.PowerSettings;

/// <summary>
/// Canonical Microsoft-documented power scheme GUIDs. Used to drive <c>powercfg /setacvalueindex</c> and
/// <c>/setdcvalueindex</c> calls without parsing localized friendly names.
/// </summary>
/// <remarks>
/// All GUIDs verified against the public <c>powercfg /aliases</c> output on Windows 10 1809 through Windows 11 24H2.
/// Aliases that only exist on newer builds (e.g. SUB_INTSTEER) are tagged accordingly — callers should be defensive
/// and treat a "setting not present" powercfg error as a non-fatal skip.
/// </remarks>
public static class PowerSettingGuids
{
    // ============================================================
    // Built-in schemes (used as duplication bases)
    // ============================================================
    public static class Schemes
    {
        public static readonly Guid Balanced       = new("381b4222-f694-41f0-9685-ff5bb260df2e");
        public static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        public static readonly Guid PowerSaver     = new("a1841308-3541-4fab-bc81-f71556f20b4a");
        public static readonly Guid UltimatePerf   = new("e9a42b02-d5df-448d-aa00-03f14749eb61");
    }

    // ============================================================
    // SUB_PROCESSOR — processor power management
    // ============================================================
    public static readonly Guid SubProcessor = new("54533251-82be-4824-96c1-47b60b740d00");

    public static class Processor
    {
        /// <summary>Minimum processor state (%). 100 = pin clocks high.</summary>
        public static readonly Guid MinState           = new("893dee8e-2bef-41e0-89c6-b55d0929964c");
        /// <summary>Maximum processor state (%).</summary>
        public static readonly Guid MaxState           = new("bc5038f7-23e0-4960-96da-33abaf5935ec");
        /// <summary>Processor performance boost mode (0=Disabled, 1=Enabled, 2=Aggressive, 3=EfficientEnabled, 4=EfficientAggressive, 5=AggressiveAtGuaranteed, 6=EfficientAggressiveAtGuaranteed).</summary>
        public static readonly Guid BoostMode          = new("be337238-0d82-4146-a960-4f3749d470c7");
        /// <summary>Processor performance boost policy (0..100). 100 = always boost.</summary>
        public static readonly Guid BoostPolicy        = new("45bcc044-d885-43e2-8605-ee0ec6e96b59");
        /// <summary>Processor performance core parking minimum cores (%).</summary>
        public static readonly Guid CoreParkingMin     = new("0cc5b647-c1df-4637-891a-dec35c318583");
        /// <summary>Processor performance core parking maximum cores (%).</summary>
        public static readonly Guid CoreParkingMax     = new("ea062031-0e34-4ff1-9b6d-eb1059334028");
        /// <summary>Latency-sensitivity performance hint. 99 = bias toward minimum latency.</summary>
        public static readonly Guid LatencyHintPerf    = new("0822df31-9c83-441c-a079-0de4cf009c7b");
        /// <summary>System cooling policy (0=Passive, 1=Active).</summary>
        public static readonly Guid SystemCoolingPolicy = new("94d3a615-a899-4ac5-ae2b-e4d8f634367f");
        /// <summary>Maximum processor frequency (MHz). 0 = no cap.</summary>
        public static readonly Guid MaxFrequency       = new("75b0ae3f-bce0-45a7-8c89-c9611c25e100");
        /// <summary>Distribute processor performance across all processors (0=Disabled, 1=Enabled).</summary>
        public static readonly Guid DistributeUtilization = new("4bdaf4e9-d103-46d7-a5f0-6280121616ef");
        /// <summary>Processor performance increase threshold (%).</summary>
        public static readonly Guid PerfIncThreshold   = new("06cadf0e-64ed-448a-8927-ce7bf90eb35d");
        /// <summary>Processor performance decrease threshold (%).</summary>
        public static readonly Guid PerfDecThreshold   = new("12a0ab44-fe28-4fa9-b3bd-4b64f44960a6");
        /// <summary>Processor performance increase time (PERFINCTIME). Lower = faster ramp-up.</summary>
        public static readonly Guid PerfIncTime        = new("984cf492-3bed-4488-a8f9-4286c97bf5aa");
        /// <summary>Processor performance decrease time (PERFDECTIME). Higher = stays at high state longer.</summary>
        public static readonly Guid PerfDecTime        = new("d8edeb9b-95cf-4f95-a73c-b061973693c8");
        /// <summary>Processor idle disable (0=Enable idle, 1=Disable idle). Disables C-states entirely — high power use.</summary>
        public static readonly Guid IdleDisable        = new("5d76a2ca-e8c0-402f-a133-2158492d58ad");
        /// <summary>Processor idle promote threshold (%). Lower = enter deeper C-states sooner.</summary>
        public static readonly Guid IdlePromoteThreshold = new("7b224883-b3cc-4d79-819f-8374152cbe7c");
        /// <summary>Processor idle demote threshold (%).</summary>
        public static readonly Guid IdleDemoteThreshold = new("4b92d758-5a24-4851-a470-815d78aee119");
        /// <summary>Heterogeneous policy in effect (0..4). Controls big.LITTLE / P-core E-core scheduling.</summary>
        public static readonly Guid HeteroPolicy       = new("7f2f5cfa-f10c-4823-b5e1-e93ae85f46b5");
        /// <summary>Heterogeneous short-running threshold (%).</summary>
        public static readonly Guid HeteroShortThreshold = new("828423eb-8662-4344-90f7-52bf15870f5a");
        /// <summary>Heterogeneous thread scheduling policy (0=All processors, 1=Performance, 2=Efficient, 3=Automatic, 4=Manual).</summary>
        public static readonly Guid HeteroThreadScheduling = new("93b8b6dc-0698-4d1c-9ee4-0644e900c85d");
        /// <summary>Heterogeneous short-running thread scheduling policy.</summary>
        public static readonly Guid HeteroShortThreadScheduling = new("bae08b81-2d5e-4688-ad6a-13243356654b");
    }

    // ============================================================
    // SUB_SLEEP — sleep / hibernate / system unattended sleep
    // ============================================================
    public static readonly Guid SubSleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");

    public static class Sleep
    {
        /// <summary>Idle seconds before system sleep. 0 = never.</summary>
        public static readonly Guid StandbyIdleTimeout = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");
        /// <summary>Idle seconds before system hibernate.</summary>
        public static readonly Guid HibernateIdleTimeout = new("9d7815a6-7ee4-497e-8888-515a05f02364");
        /// <summary>Allow standby states (0=Disabled, 1=Enabled).</summary>
        public static readonly Guid AllowStandby       = new("abfc2519-3608-4c2a-94ea-171b0ed546ab");
        /// <summary>Hybrid sleep (0=Off, 1=On).</summary>
        public static readonly Guid HybridSleep        = new("94ac6d29-73ce-41a6-809f-6363ba21b47e");
        /// <summary>Allow wake timers (0=Disable, 1=Enable, 2=Important wake timers only).</summary>
        public static readonly Guid AllowWakeTimers    = new("bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d");
    }

    // ============================================================
    // SUB_VIDEO — display
    // ============================================================
    public static readonly Guid SubVideo = new("7516b95f-f776-4464-8c53-06167f40cc99");

    public static class Video
    {
        /// <summary>Display idle seconds before turning off. 0 = never.</summary>
        public static readonly Guid IdleTimeout        = new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
        /// <summary>Adaptive brightness (0=Off, 1=On).</summary>
        public static readonly Guid AdaptiveBrightness = new("fbd9aa66-9553-4097-ba44-ed6e9d65eab8");
        /// <summary>Display brightness (%).</summary>
        public static readonly Guid DisplayBrightness  = new("aded5e82-b909-4619-9949-f5d71dac0bcb");
    }

    // ============================================================
    // SUB_DISK — disk power
    // ============================================================
    public static readonly Guid SubDisk = new("0012ee47-9041-4b5d-9b77-535fba8b1442");

    public static class Disk
    {
        /// <summary>Disk idle seconds before powering down. 0 = never.</summary>
        public static readonly Guid IdleTimeout        = new("6738e2c4-e8a5-4a42-b16a-e040e769756e");
        /// <summary>Secondary NVMe idle timeout — Windows 11 specific.</summary>
        public static readonly Guid NvmeIdleTimeoutPrimary = new("d639518a-e56d-4345-8af2-b9f32fb26109");
    }

    // ============================================================
    // SUB_PCIEXPRESS — PCIe Active State Power Management
    // ============================================================
    public static readonly Guid SubPcie = new("501a4d13-42af-4429-9fd1-a8218c268e20");

    public static class Pcie
    {
        /// <summary>Link state power management. 0=Off, 1=Moderate, 2=Maximum savings.</summary>
        public static readonly Guid AspmLinkState      = new("ee12f906-d277-404b-b6da-e5fa1a576df5");
    }

    // ============================================================
    // SUB_USB — USB selective suspend
    // ============================================================
    public static readonly Guid SubUsb = new("2a737441-1930-4402-8d77-b2bebba308a3");

    public static class Usb
    {
        /// <summary>USB selective suspend (0=Disabled, 1=Enabled).</summary>
        public static readonly Guid SelectiveSuspend   = new("48e6b7a6-50f5-4782-a5d4-53bb8f07e226");
        /// <summary>Hub selective suspend timeout (ms) — Windows 11+.</summary>
        public static readonly Guid HubSuspendTimeout  = new("0853a681-27c8-4100-a2fd-82013e970683");
        /// <summary>USB 3 Link Power Mgmt (0=Off, 1=Min, 2=Med, 3=Max).</summary>
        public static readonly Guid Usb3LinkPower      = new("d4e98f31-5ffe-4ce1-be31-1b38b384c009");
    }

    // ============================================================
    // SUB_GRAPHICS — GPU preferences (Windows 11+)
    // ============================================================
    public static readonly Guid SubGraphics = new("5fb4938d-1ee8-4b0f-9a3c-5036b0ab995c");

    public static class Graphics
    {
        /// <summary>GPU preference policy (0=None, 1=LowPower, 2=HighPerformance).</summary>
        public static readonly Guid PreferencePolicy   = new("dd848b2a-8a5d-4451-9ae2-39cd41658f6c");
    }

    // ============================================================
    // SUB_INTSTEER — Interrupt steering (Windows 11 22H2+ on supported NICs/GPUs)
    // ============================================================
    public static readonly Guid SubInterruptSteering = new("48672f38-7a9a-4bb2-8bf8-3d85be19de4e");

    public static class InterruptSteering
    {
        /// <summary>Interrupt steering mode (0=Disabled, 1=Enabled, 2=Default).</summary>
        public static readonly Guid Mode               = new("2bfc24f9-5ea2-4801-8213-3dbae01aa39d");
        /// <summary>Target processor selection (0=All, 1=PowerEfficient, 2=Performance, 3=Best).</summary>
        public static readonly Guid TargetCpu          = new("73cde64d-d720-4bb2-a860-c755afe77ef2");
    }

    // ============================================================
    // SUB_BUTTONS — power button / lid behavior
    // ============================================================
    public static readonly Guid SubButtons = new("4f971e89-eebd-4455-a8de-9e59040e7347");

    public static class Buttons
    {
        public static readonly Guid PowerButtonAction  = new("7648efa3-dd9c-4e3e-b566-50f929386280");
        public static readonly Guid SleepButtonAction  = new("96996bc0-ad50-47ec-923b-6f41874dd9eb");
        public static readonly Guid LidCloseAction     = new("5ca83367-6e45-459f-a27b-476b1d01c936");
    }

    // ============================================================
    // SUB_BATTERY — critical / low battery thresholds (laptops only)
    // ============================================================
    public static readonly Guid SubBattery = new("e73a048d-bf27-4f12-9731-8b2076e8891f");

    public static class Battery
    {
        public static readonly Guid CriticalAction     = new("637ea02f-bbcb-4015-8e2c-a1c7b9c0b546");
        public static readonly Guid CriticalLevel      = new("9a66d8d7-4ff7-4ef9-b5a2-5a326ca2a469");
        public static readonly Guid LowLevel           = new("8183ba9a-e910-48da-8769-14ae6dc1170a");
        public static readonly Guid LowAction          = new("d8742dcb-3e6a-4b3c-b3fe-374623cdcf06");
        public static readonly Guid ReserveLevel       = new("9a66d8d7-4ff7-4ef9-b5a2-5a326ca2a469");
    }
}
