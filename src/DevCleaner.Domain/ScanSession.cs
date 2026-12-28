namespace DevCleaner.Domain;

/// <summary>
/// Persisted discovery session for one profile: the findings with their measurements and
/// pending decisions, the broad-root warnings and the general scan warnings of the last scan.
/// </summary>
public sealed record ScanSession
{
    /// <summary>Identifier of the profile this session belongs to.</summary>
    public required string ProfileId { get; init; }

    /// <summary>UTC time the session was saved.</summary>
    public DateTime SavedUtc { get; init; }

    /// <summary>Time the scan that produced this session took; zero for sessions saved before timing was recorded.</summary>
    public TimeSpan Elapsed { get; init; }

    /// <summary>Findings of the last scan with their current decisions and statuses.</summary>
    public IReadOnlyList<Finding> Findings { get; init; } = [];

    /// <summary>Broad-root warnings captured by the scan.</summary>
    public IReadOnlyList<ScanSessionRootWarning> RootWarnings { get; init; } = [];

    /// <summary>General scan warnings captured by the scan.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>
    /// True when the last cleanup run was stopped for later, leaving the remaining marked findings
    /// ready to resume; null for sessions saved before pause tracking existed.
    /// </summary>
    public bool? CleanupPausedForLater { get; init; }
}
