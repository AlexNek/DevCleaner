namespace DevCleaner.Domain;

/// <summary>
/// Checks for a newer application release and installs it only after an explicit user request.
/// </summary>
public interface IUpdateService
{
    /// <summary>Latest completed check result, or null if no check has run yet.</summary>
    UpdateCheckResult? LastCheck { get; }

    /// <summary>Raised whenever a check completes (available, up to date, or failed).</summary>
    event EventHandler<UpdateCheckCompletedEventArgs>? UpdateCheckCompleted;

    /// <summary>
    /// Checks for updates without showing a modal dialog; results are surfaced through
    /// <see cref="UpdateCheckCompleted"/>. When <paramref name="reportErrors"/> is true (manual
    /// check), a failed check is meant to be reported to the user.
    /// </summary>
    void CheckForUpdates(bool reportErrors = false);

    /// <summary>Downloads, verifies and launches the installer of the last available update, then shuts down.</summary>
    void InstallUpdate();

    /// <summary>Raised to report download/install progress and errors.</summary>
    event EventHandler<InstallProgressEventArgs>? InstallProgressChanged;
}
