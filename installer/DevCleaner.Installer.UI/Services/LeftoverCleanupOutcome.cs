namespace DevCleaner.Installer.Services;

/// <summary>
/// The answer of a leftover-folder delete. The prompt is not asked here — the view
/// model owns it and hands the answer in — so the service only reports what the
/// filesystem did with it.
/// </summary>
public abstract record LeftoverCleanupOutcome
{
    private LeftoverCleanupOutcome() { }

    /// <summary>The user declined the delete prompt.</summary>
    public sealed record Declined : LeftoverCleanupOutcome;

    /// <summary>The leftover folder is gone.</summary>
    public sealed record Deleted : LeftoverCleanupOutcome;

    /// <summary>The delete threw; <see cref="Failed.Message"/> is the caught message as text.</summary>
    public sealed record Failed(string Message) : LeftoverCleanupOutcome;
}
