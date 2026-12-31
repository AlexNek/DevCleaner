namespace DevCleaner.Installer.Services;

/// <summary>
/// Installer-owned engine action, one member per Burn <c>LaunchAction</c> value the
/// code can forward to <c>Plan</c>. Burn's <c>Unknown</c>/<c>Help</c> pair is normalized
/// to <see cref="Install"/> by the bootstrapper application before it arrives here,
/// so the map inside <see cref="BurnEngineGateway"/> is total.
/// </summary>
public enum InstallerAction
{
    Install,
    Repair,
    Uninstall,
    UpdateReplace,
    Modify,
    Layout,
    Cache,
    UnsafeUninstall,
    UpdateReplaceEmbedded
}
