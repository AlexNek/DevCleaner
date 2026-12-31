namespace DevCleaner.Installer.Services;

/// <summary>
/// Every prompt and picker the wizard shows. Each call fixes its own button set and icon,
/// so no WPF <c>MessageBox*</c> or folder-picker type reaches a view model, and each call
/// keeps today's owner: the seven owner-modal prompts stay owner-modal, the three owner-less
/// ones stay owner-less.
/// </summary>
public interface IInstallerDialogs
{
    /// <summary>Handle of the current main window, or <see cref="IntPtr.Zero"/> without one.</summary>
    IntPtr MainWindowHandle { get; }

    /// <summary>"Are you sure you want to cancel the installation?" — Yes/No, no owner.</summary>
    bool ConfirmCancel();

    /// <summary>"Are you sure you want to uninstall DevCleaner?" — Yes/No, owner-modal.</summary>
    bool ConfirmUninstall();

    /// <summary>Asks whether the leftover install folder should be deleted — Yes/No, owner-modal.</summary>
    bool ConfirmDeleteLeftovers(string installFolder);

    /// <summary>Asks whether to continue into a folder that already holds files — Yes/No, no owner.</summary>
    InstallerPromptChoice ConfirmOverwriteInstallFolder(string installFolder);

    /// <summary>Reports that a leftover folder could not be deleted — OK, owner-modal.</summary>
    void NotifyDeleteFailed(string installFolder, string message);

    /// <summary>Reports that the chosen folder is a whole drive or share, so the install is refused — OK, owner-modal.</summary>
    void NotifyInstallFolderIsRoot(string installFolder);

    /// <summary>Reports that a leftover registration could not be located — OK, owner-modal.</summary>
    void NotifyRelatedBundleNotFound();

    /// <summary>Reports that the leftover uninstaller threw when started — OK, owner-modal.</summary>
    void NotifyUninstallerStartFailed(string message);

    /// <summary>Reports that the leftover uninstaller produced no process — OK, owner-modal.</summary>
    void NotifyUninstallerNotStarted();

    /// <summary>Generic warning line — OK, no owner.</summary>
    void NotifyWarning(string message);

    /// <summary>Picks a folder; null when the picker was cancelled.</summary>
    string? BrowseFolder(string title, string initialFolder);
}
