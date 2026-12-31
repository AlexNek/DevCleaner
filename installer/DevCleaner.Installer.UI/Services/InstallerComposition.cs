using DevCleaner.Installer.ViewModels;
using WixToolset.BootstrapperApplicationApi;

namespace DevCleaner.Installer.Services;

/// <summary>Everything <see cref="InstallerComposition.Create"/> built for one run.</summary>
public sealed record InstallerComponents(
    IBurnEngineGateway Gateway,
    IInstallerDialogs Dialogs,
    IMaintenanceService Maintenance,
    ILeftoverCleanupService LeftoverCleanup,
    ISystemLauncher Launcher,
    IInstallLocationService Location,
    IOperatorLog OperatorLog,
    SilentInstallerFlow SilentFlow,
    InstallerViewModel? ViewModel);

/// <summary>
/// Composition root of the installer UI: the seam graph over the Burn engine and the
/// inbound event source, shared by the wizard and the silent path. This is the only
/// place, besides <see cref="BurnEngineGateway"/>'s constructor, that names <c>IEngine</c>.
/// </summary>
public static class InstallerComposition
{
    /// <param name="relaunchAfterInstall">
    /// Captured by the bootstrapper application in <c>OnCreate</c> from the /relaunch switch.
    /// </param>
    /// <param name="withViewModel">
    /// A wizard run needs the view model; a silent run must not own one, because its answer to
    /// PlanComplete would apply the engine a second time. Defaults to the wizard.
    /// </param>
    public static InstallerComponents Create(
        IEngine engine, IBurnEventSource burnEvents, bool relaunchAfterInstall, bool withViewModel = true)
    {
        var gateway = new BurnEngineGateway(engine, burnEvents);
        var location = new InstallLocationService();
        var dialogs = new WpfInstallerDialogs();
        var maintenance = new MaintenanceService();
        var cleanup = new LeftoverCleanupService(location);
        var launcher = new SystemLauncher();
        var log = new OperatorLog();

        return new InstallerComponents(
            gateway,
            dialogs,
            maintenance,
            cleanup,
            launcher,
            location,
            log,
            new SilentInstallerFlow(gateway, launcher, location, log, relaunchAfterInstall),
            withViewModel
                ? new InstallerViewModel(gateway, dialogs, maintenance, cleanup, launcher, location)
                : null);
    }
}
