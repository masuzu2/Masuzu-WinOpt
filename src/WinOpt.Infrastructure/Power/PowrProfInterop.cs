using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace WinOpt.Infrastructure.Power;

/// <summary>
/// P/Invoke surface to <c>powrprof.dll</c>. Used in preference to parsing <c>powercfg.exe</c> output, which is
/// localized and version-dependent. All functions return <c>ERROR_SUCCESS</c> (0) on success; non-zero values
/// are Win32 error codes (e.g. <c>ERROR_FILE_NOT_FOUND = 2</c> when a setting GUID doesn't exist on this build).
/// </summary>
[SupportedOSPlatform("windows")]
internal static class PowrProf
{
    public const uint ERROR_SUCCESS = 0;
    public const uint ERROR_FILE_NOT_FOUND = 2;
    public const uint ERROR_NO_MORE_ITEMS = 259;

    /// <summary>Flags for <see cref="PowerEnumerate"/>.</summary>
    public enum PowerDataAccessor : uint
    {
        ACCESS_SCHEME = 16,
        ACCESS_SUBGROUP = 17,
        ACCESS_INDIVIDUAL_SETTING = 18,
        ACCESS_ACTIVE_SCHEME = 19,
        ACCESS_CREATE_SCHEME = 20,
        ACCESS_AC_POWER_SETTING_INDEX = 0,
        ACCESS_DC_POWER_SETTING_INDEX = 1,
    }

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    public static extern uint PowerEnumerate(
        IntPtr RootPowerKey,
        IntPtr SchemeGuid,
        IntPtr SubgroupOfPowerSettingsGuid,
        PowerDataAccessor AccessFlags,
        uint Index,
        ref Guid Buffer,
        ref uint BufferSize);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    public static extern uint PowerReadFriendlyName(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        IntPtr SubGroupOfPowerSettingsGuid,
        IntPtr PowerSettingGuid,
        IntPtr Buffer,
        ref uint BufferSize);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    public static extern uint PowerReadDescription(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        IntPtr SubGroupOfPowerSettingsGuid,
        IntPtr PowerSettingGuid,
        IntPtr Buffer,
        ref uint BufferSize);

    [DllImport("powrprof.dll")]
    public static extern uint PowerGetActiveScheme(
        IntPtr UserRootPowerKey,
        out IntPtr ActivePolicyGuid);

    [DllImport("powrprof.dll")]
    public static extern uint PowerSetActiveScheme(
        IntPtr UserRootPowerKey,
        ref Guid SchemeGuid);

    [DllImport("powrprof.dll")]
    public static extern uint PowerDuplicateScheme(
        IntPtr RootPowerKey,
        ref Guid SourceSchemeGuid,
        ref IntPtr DestinationSchemeGuid);

    [DllImport("powrprof.dll")]
    public static extern uint PowerDeleteScheme(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid);

    [DllImport("powrprof.dll")]
    public static extern uint PowerReadACValueIndex(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        ref Guid SubGroupOfPowerSettingsGuid,
        ref Guid PowerSettingGuid,
        out uint AcValueIndex);

    [DllImport("powrprof.dll")]
    public static extern uint PowerReadDCValueIndex(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        ref Guid SubGroupOfPowerSettingsGuid,
        ref Guid PowerSettingGuid,
        out uint DcValueIndex);

    [DllImport("powrprof.dll")]
    public static extern uint PowerWriteACValueIndex(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        ref Guid SubGroupOfPowerSettingsGuid,
        ref Guid PowerSettingGuid,
        uint AcValueIndex);

    [DllImport("powrprof.dll")]
    public static extern uint PowerWriteDCValueIndex(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        ref Guid SubGroupOfPowerSettingsGuid,
        ref Guid PowerSettingGuid,
        uint DcValueIndex);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    public static extern uint PowerWriteFriendlyName(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        IntPtr SubGroupOfPowerSettingsGuid,
        IntPtr PowerSettingGuid,
        IntPtr Buffer,
        uint BufferSize);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    public static extern uint PowerWriteDescription(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        IntPtr SubGroupOfPowerSettingsGuid,
        IntPtr PowerSettingGuid,
        IntPtr Buffer,
        uint BufferSize);

    [DllImport("kernel32.dll")]
    public static extern IntPtr LocalFree(IntPtr hMem);
}
