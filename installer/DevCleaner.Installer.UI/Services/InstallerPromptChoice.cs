namespace DevCleaner.Installer.Services;

/// <summary>
/// The answer a prompt received, in installer vocabulary: no WPF
/// <c>MessageBoxResult</c>/<c>MessageBoxButton</c>/<c>MessageBoxImage</c> type
/// crosses the dialog seam into a view model.
/// </summary>
public enum InstallerPromptChoice
{
    None,
    Ok,
    Cancel,
    Yes,
    No
}
