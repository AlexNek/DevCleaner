using DevCleaner.Installer.Services;

namespace DevCleaner.Installer.ViewModels;

/// <summary>
/// The maintenance routes that run outside Burn: repairing or removing a related MSI product
/// through msiexec, removing a leftover related-bundle registration through the quiet uninstaller
/// recorded in its Add/Remove Programs entry, and deleting the files an uninstall left behind.
/// The machine work goes through the services and the prompts through
/// <see cref="IInstallerDialogs"/>; it returns what the wizard has to show and never touches a
/// view-model property.
/// </summary>
public sealed class MaintenanceWorkflow
{
    /// <summary>
    /// How a route ended. <see cref="PendingDetectMessage"/> is the line to show after the next
    /// detection (null for none); <see cref="Refresh"/> asks for that re-detect, while its absence
    /// means the route failed and the wizard goes back to the maintenance page.
    /// </summary>
    public sealed record Outcome(string? PendingDetectMessage, bool Refresh);

    private readonly IInstallerDialogs _dialogs;
    private readonly IMaintenanceService _maintenance;
    private readonly ILeftoverCleanupService _cleanup;

    public MaintenanceWorkflow(IInstallerDialogs dialogs, IMaintenanceService maintenance, ILeftoverCleanupService cleanup)
    {
        _dialogs = dialogs;
        _maintenance = maintenance;
        _cleanup = cleanup;
    }

    /// <summary>Repairs the related MSI product directly - the same operation as the MSI's Repair.</summary>
    public async Task<Outcome> RepairRelatedMsiAsync(string? productCode)
    {
        var exitCode = await _maintenance.RunMsiExecAsync($"/f{productCode}");
        ReportMsiExecResult(exitCode, "Repair");
        return new Outcome(exitCode is 0 or 3010 ? MaintenanceMessages.RepairCompleted : null, Refresh: true);
    }

    /// <summary>Removes the related MSI product directly - the same operation as the MSI's Remove.</summary>
    public async Task<Outcome> RemoveRelatedMsiAsync(string? productCode, string installFolder)
    {
        var exitCode = await _maintenance.RunMsiExecAsync($"/x{productCode}");
        return RemovedWith(exitCode, installFolder);
    }

    /// <summary>
    /// Removes a leftover related-bundle registration by running the quiet uninstaller recorded in
    /// its Add/Remove Programs entry - the same command ARP uses. Used when only the registration
    /// remains (files and MSI already gone).
    /// </summary>
    public async Task<Outcome> RemoveRelatedBundleAsync(string? relatedBundleId, string installFolder)
    {
        var command = _maintenance.GetRelatedBundleUninstallCommand(relatedBundleId);
        if (command is null)
        {
            _dialogs.NotifyRelatedBundleNotFound();
            return new Outcome(null, Refresh: false);
        }

        var (file, arguments) = _maintenance.SplitCommandLine(command);

        // The two start failures each keep their own prompt and end the route without a result
        // line, a cleanup offer or a re-detect. A start that threw reports the message it threw
        // with; one that produced no process has nothing to report.
        var result = await _maintenance.RunUninstallerAsync(file, arguments);
        if (result is InstallerUninstallResult.Failed failed)
        {
            _dialogs.NotifyUninstallerStartFailed(failed.Message);
            return new Outcome(null, Refresh: false);
        }

        if (result is InstallerUninstallResult.NotStarted)
        {
            _dialogs.NotifyUninstallerNotStarted();
            return new Outcome(null, Refresh: false);
        }

        return result switch
        {
            InstallerUninstallResult.Started started => RemovedWith(started.ExitCode, installFolder),
            _ => new Outcome(null, Refresh: false),
        };
    }

    /// <summary>
    /// Wraps up a bundle uninstall Burn finished: it only removes what is still registered, so when
    /// the MSI product registration was already gone the plan executed nothing and the installed
    /// files stay on disk. Returns the line telling the user what the removal actually left.
    /// </summary>
    public string FinishUninstall(string installFolder) =>
        MaintenanceMessages.RemovalMessage(CleanupLeftoverFiles(installFolder));

    /// <summary>
    /// When the MSI registration is already gone, an uninstall only clears the bundle registration
    /// - the installed files remain on disk. Detect that case and offer to delete the leftover
    /// folder so "uninstall" actually leaves a clean machine. True means nothing is left behind:
    /// either there was nothing to clean or the folder was deleted.
    /// </summary>
    public bool CleanupLeftoverFiles(string installFolder)
    {
        if (!_cleanup.NeedsCleanup(installFolder))
            return true;

        var outcome = _cleanup.DeleteLeftovers(installFolder, _dialogs.ConfirmDeleteLeftovers(installFolder));
        if (outcome is LeftoverCleanupOutcome.Failed failed)
        {
            _dialogs.NotifyDeleteFailed(installFolder, failed.Message);
            return false;
        }

        return outcome is LeftoverCleanupOutcome.Deleted;
    }

    /// <summary>Reports one external uninstall attempt: its result line, then the cleanup offer.</summary>
    private Outcome RemovedWith(int exitCode, string installFolder)
    {
        ReportMsiExecResult(exitCode, "Uninstall");
        var removed = exitCode is 0 or 3010 && CleanupLeftoverFiles(installFolder);
        return new Outcome(MaintenanceMessages.RemovalMessage(removed), Refresh: true);
    }

    private void ReportMsiExecResult(int exitCode, string operation)
    {
        var line = MaintenanceMessages.MsiExecResult(exitCode, operation);
        if (line is not null)
            _dialogs.NotifyWarning(line);
    }
}
