namespace DevCleaner.Installer.Services;

/// <summary>
/// The leftover-folder work of an uninstall. Two members because the sequence is
/// gate -&gt; prompt -&gt; delete and the prompt belongs to the view model: the service is
/// handed the answer, it does not ask.
/// </summary>
public interface ILeftoverCleanupService
{
    /// <summary>True when installed files are still present in <paramref name="installFolder"/>.</summary>
    bool NeedsCleanup(string installFolder);

    /// <summary>
    /// Deletes the leftover install folder when <paramref name="approved"/> was answered
    /// yes. Deletes inside the install folder only, with the guards the wizard has always had.
    /// </summary>
    LeftoverCleanupOutcome DeleteLeftovers(string installFolder, bool approved);
}
