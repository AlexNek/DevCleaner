using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace DevCleaner.Installer.Services;

/// <summary>
/// WPF implementation of <see cref="IInstallerDialogs"/>: the only place the installer
/// names <c>MessageBox</c>, its button/icon enums and <c>OpenFolderDialog</c>. Texts,
/// button sets, icons and window owners are the ones the wizard has always shown.
/// </summary>
public sealed class WpfInstallerDialogs : IInstallerDialogs
{
    private const string Caption = "DevCleaner Setup";

    /// <summary>Burn needs a real parent hwnd for an interactive apply; zero without a window.</summary>
    public IntPtr MainWindowHandle =>
        Application.Current?.MainWindow is null
            ? IntPtr.Zero
            : new WindowInteropHelper(Application.Current.MainWindow).Handle;

    public bool ConfirmCancel() =>
        MessageBox.Show(
            "Are you sure you want to cancel the installation?",
            Caption,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) == MessageBoxResult.Yes;

    public bool ConfirmUninstall() =>
        MessageBox.Show(
            Application.Current?.MainWindow,
            "Are you sure you want to uninstall DevCleaner?",
            Caption,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) == MessageBoxResult.Yes;

    public bool ConfirmDeleteLeftovers(string installFolder) =>
        MessageBox.Show(
            Application.Current?.MainWindow,
            "The uninstaller removed the DevCleaner registration, but installed files " +
            $"were left behind in:\n\n{installFolder}\n\nDelete this folder now?",
            Caption,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) == MessageBoxResult.Yes;

    public InstallerPromptChoice ConfirmOverwriteInstallFolder(string installFolder)
    {
        var result = MessageBox.Show(
            $"The folder '{installFolder}' already exists and is not empty.\n\n" +
            "Existing files in this folder may be overwritten or mixed with " +
            "the new installation.\n\nDo you want to continue anyway?",
            Caption,
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        return result switch
        {
            MessageBoxResult.Yes => InstallerPromptChoice.Yes,
            MessageBoxResult.No => InstallerPromptChoice.No,
            MessageBoxResult.Cancel => InstallerPromptChoice.Cancel,
            _ => InstallerPromptChoice.None,
        };
    }

    public void NotifyDeleteFailed(string installFolder, string message) =>
        MessageBox.Show(
            Application.Current?.MainWindow,
            $"The leftover folder could not be deleted:\n{message}\n\n" +
            $"Remove '{installFolder}' manually.",
            Caption,
            MessageBoxButton.OK,
            MessageBoxImage.Warning);

    public void NotifyInstallFolderIsRoot(string installFolder) =>
        MessageBox.Show(
            Application.Current?.MainWindow,
            "DevCleaner cannot be installed in the root of a drive or share:\n\n" +
            $"{installFolder}\n\n" +
            "Choose a folder inside it instead, such as a new folder named DevCleaner.",
            Caption,
            MessageBoxButton.OK,
            MessageBoxImage.Warning);

    public void NotifyRelatedBundleNotFound() =>
        MessageBox.Show(
            Application.Current?.MainWindow,
            "The leftover DevCleaner registration could not be located for removal.",
            Caption,
            MessageBoxButton.OK,
            MessageBoxImage.Warning);

    public void NotifyUninstallerStartFailed(string message) =>
        MessageBox.Show(
            Application.Current?.MainWindow,
            $"The leftover DevCleaner uninstaller could not be started:\n{message}",
            Caption,
            MessageBoxButton.OK,
            MessageBoxImage.Warning);

    public void NotifyUninstallerNotStarted() =>
        MessageBox.Show(
            Application.Current?.MainWindow,
            "The leftover DevCleaner uninstaller could not be started.",
            Caption,
            MessageBoxButton.OK,
            MessageBoxImage.Warning);

    public void NotifyWarning(string message) =>
        MessageBox.Show(message, Caption, MessageBoxButton.OK, MessageBoxImage.Warning);

    public string? BrowseFolder(string title, string initialFolder)
    {
        var dialog = new OpenFolderDialog
        {
            Title = title,
            InitialDirectory = initialFolder
        };

        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }
}
