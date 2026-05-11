using Microsoft.Win32;

namespace WinOpt.Gaming;

/// <summary>
/// Optional tweak interface — implement when a tweak's registry targets aren't known up-front
/// (e.g. per-game tweaks that detect installed exe paths at runtime). The
/// <see cref="GamingOrchestrator"/> uses these targets for backup before apply.
/// </summary>
public interface IExtensibleTargetTweak
{
    IEnumerable<RegistryTarget> GetTargets();
}
