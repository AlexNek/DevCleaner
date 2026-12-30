namespace DevCleaner.Installer.Services;

/// <summary>
/// The maintenance work that touches the machine outside Burn: the Add/Remove Programs
/// read of a leftover registration, the two process runs and the installed-exe version.
/// Returns values and results only — it never shows a dialog.
/// </summary>
public interface IMaintenanceService
{
    /// <summary>
    /// Quiet uninstall command of the related bundle behind
    /// <paramref name="relatedBundleId"/>, read from its ARP entry
    /// (per-machine first, then per-user). Null when nothing was found.
    /// </summary>
    string? GetRelatedBundleUninstallCommand(string? relatedBundleId);

    /// <summary>Splits a "file" args command line into its quoted file and argument parts.</summary>
    (string File, string Arguments) SplitCommandLine(string command);

    /// <summary>
    /// Starts the resolved uninstaller and waits for it, reporting which of the three
    /// outcomes happened. A start failure is caught here and handed back as text, so no
    /// exception type crosses into the view model.
    /// </summary>
    Task<InstallerUninstallResult> RunUninstallerAsync(string file, string arguments);

    /// <summary>Runs msiexec with the given arguments and waits for it to finish.</summary>
    Task<int> RunMsiExecAsync(string arguments);

    /// <summary>Product version of an installed exe, "Unknown" when it cannot be read.</summary>
    string ReadExeVersion(string exePath);
}
