using DevCleaner.Installer.Services;

namespace DevCleaner.Installer.ViewModels;

/// <summary>
/// Every text the installer shows that is not a prompt: the broken-install notice, the
/// progress and result lines, the finish page and the window caption. Pure string work -
/// no WPF, no Burn, no filesystem.
/// </summary>
public static class MaintenanceMessages
{
    /// <summary>Headless uninstaller runs need a visible hint about the UAC prompt.</summary>
    public const string UninstallProgress =
        "Uninstalling... Approve the Windows security prompt (UAC) if it appears.";

    public const string RepairCompleted = "Repair completed successfully.";

    /// <summary>Status line on the page shown while the wizard re-detects after a bundle uninstall.</summary>
    public const string UninstallCompleted = "Uninstall completed.";

    private const string RemovedMessage = "DevCleaner was removed from this computer.";
    private const string FilesRemainMessage = "The DevCleaner registration was removed, but some files remain.";

    /// <summary>
    /// Broken-install notice text; mentions only the actions the current
    /// machine state actually offers, so the page never promises buttons
    /// that are hidden.
    /// </summary>
    public static string MaintenanceNotice(string installedVersion, bool canRepair, bool canUninstall)
    {
        var notice = $"DevCleaner is registered on this computer (version {installedVersion}), " +
                     "but its files are missing - the folder was removed outside of Setup.";

        if (canRepair && canUninstall)
            notice += " Use Repair to restore the files, or Uninstall to remove the registration.";
        else if (canRepair)
            notice += " Use Repair to restore the files.";
        else if (canUninstall)
            notice += " Use Uninstall to remove the leftover registration, or Update to install this version.";
        else
            notice += " Use Update to install this version.";

        return notice;
    }

    /// <summary>
    /// The line shown when msiexec reported a failure, or null when the exit code needs
    /// no report (0 = success, 1602 = user cancelled, 3010 = reboot required).
    /// </summary>
    public static string? MsiExecResult(int exitCode, string operation) => exitCode switch
    {
        0 or 1602 or 3010 => null,
        _ => $"{operation} did not complete (msiexec exit code {exitCode}).",
    };

    /// <summary>What the uninstall pass left behind, shown after the next detection.</summary>
    public static string RemovalMessage(bool fullyRemoved) =>
        fullyRemoved ? RemovedMessage : FilesRemainMessage;

    /// <summary>Status line for the pass that was just planned.</summary>
    public static string PlanStartedText(InstallerAction action) => action switch
    {
        InstallerAction.Install => "Installing...",
        InstallerAction.Repair => "Repairing...",
        InstallerAction.Uninstall => UninstallProgress,
        InstallerAction.UpdateReplace => "Updating...",
        _ => "Working...",
    };

    /// <summary>
    /// Status line when the apply pass begins. Matched to the actual pass -
    /// PlanStartedText already set the right message, but ApplyBegin fires later and
    /// must not reset it to "Installing..." during an uninstall or repair.
    /// </summary>
    public static string ApplyBeginText(InstallerAction action) => action switch
    {
        InstallerAction.Uninstall => UninstallProgress,
        InstallerAction.Repair => "Repairing...",
        InstallerAction.UpdateReplace => "Updating...",
        _ => "Installing...",
    };

    public static string ApplySuccessText(InstallerAction action) =>
        action == InstallerAction.Repair ? RepairCompleted : "Installation completed successfully.";

    /// <summary>Finish-page text, adapted to the applied action (install vs repair).</summary>
    public static string FinishText(InstallerAction action) =>
        action == InstallerAction.Repair
            ? "DevCleaner has been repaired successfully."
            : "DevCleaner has been successfully installed.";

    public static string DetectFailure(int status) => $"Detection failed: 0x{status:X8}";

    public static string PlanFailure(int status) => $"Planning failed: 0x{status:X8}";

    public static string ApplyFailure(InstallerAction action, int status) => action switch
    {
        InstallerAction.Uninstall => $"Uninstall failed: 0x{status:X8}",
        InstallerAction.Repair => $"Repair failed: 0x{status:X8}",
        _ => $"Installation failed: 0x{status:X8}",
    };

    /// <summary>
    /// Composes the window caption from the bundle version Burn read from
    /// the manifest (WixBundleVersion = Bundle/@Version). Falls back to the
    /// plain caption when the variable is unavailable.
    /// </summary>
    public static string WindowTitle(string? bundleVersion) =>
        string.IsNullOrWhiteSpace(bundleVersion) ? "DevCleaner Setup" : $"DevCleaner {bundleVersion} Setup";
}
