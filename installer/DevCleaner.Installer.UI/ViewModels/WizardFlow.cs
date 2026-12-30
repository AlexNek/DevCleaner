using DevCleaner.Installer.Services;
using static DevCleaner.Installer.ViewModels.InstallerViewModel;

namespace DevCleaner.Installer.ViewModels;

/// <summary>
/// The wizard's page and maintenance-intent decisions, computed from plain values so
/// they can be exercised without WPF, a Burn host or a machine. It never shows a prompt
/// and never reaches the filesystem - the view model hands the answers in.
/// </summary>
public sealed class WizardFlow
{
    /// <summary>Which maintenance route an Update/Repair/Uninstall request took.</summary>
    public enum Intent
    {
        /// <summary>Nothing is available for the current machine state.</summary>
        None,

        /// <summary>This bundle is registered: drive it through Burn.</summary>
        PlanBundle,

        /// <summary>Only a related bundle registration remains: run its quiet uninstaller.</summary>
        RelatedBundle,

        /// <summary>Only a related MSI product remains: drive it through msiexec.</summary>
        RelatedMsi
    }

    /// <summary>Next: the license guard is defense in depth for keyboard navigation.</summary>
    public InstallerState Next(InstallerState current, bool licenseAccepted) => current switch
    {
        InstallerState.Welcome => InstallerState.License,
        InstallerState.License when !licenseAccepted => InstallerState.License,
        InstallerState.License => InstallerState.Directory,
        _ => current,
    };

    /// <summary>
    /// Back: from Welcome it returns to the maintenance page when an existing install
    /// was detected (the wizard was entered via "Install to a different folder").
    /// </summary>
    public InstallerState Back(InstallerState current, bool isExistingInstall) => current switch
    {
        InstallerState.Welcome => isExistingInstall ? InstallerState.Maintenance : InstallerState.Welcome,
        InstallerState.License => InstallerState.Welcome,
        InstallerState.Directory => InstallerState.License,
        _ => current,
    };

    /// <summary>Starting an install stays on the folder page when the overwrite prompt was not accepted.</summary>
    public InstallerState StartInstall(bool folderExistsAndNonEmpty, InstallerPromptChoice answer) =>
        folderExistsAndNonEmpty && answer != InstallerPromptChoice.Yes
            ? InstallerState.Directory
            : InstallerState.Progress;

    public Intent ChooseRepair(bool bundleInstalled, bool hasRelatedMsiProductCode) => bundleInstalled
        ? Intent.PlanBundle
        : hasRelatedMsiProductCode ? Intent.RelatedMsi : Intent.None;

    public Intent ChooseUninstall(bool bundleInstalled, bool hasRelatedBundleId, bool hasRelatedMsiProductCode)
    {
        if (bundleInstalled)
            return Intent.PlanBundle;
        if (hasRelatedBundleId)
            return Intent.RelatedBundle;
        return hasRelatedMsiProductCode ? Intent.RelatedMsi : Intent.None;
    }

    /// <summary>
    /// Only an install leaves an application to launch - never start DevCleaner
    /// after a repair or uninstall pass.
    /// </summary>
    public bool LaunchesApplication(bool launchAfterInstall, InstallerAction action) =>
        launchAfterInstall && action == InstallerAction.Install;
}
