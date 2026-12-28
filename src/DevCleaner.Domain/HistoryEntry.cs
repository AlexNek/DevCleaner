namespace DevCleaner.Domain;

/// <summary>
/// One entry of a cleanup run: the acted-on candidate, its decision and the recorded outcome.
/// </summary>
public sealed record HistoryEntry
{
    /// <summary>UTC timestamp of the action.</summary>
    public DateTime TimestampUtc { get; init; }

    /// <summary>Root folder the candidate belongs to.</summary>
    public required string RootPath { get; init; }

    /// <summary>Candidate folder path.</summary>
    public required string CandidatePath { get; init; }

    /// <summary>Matching template or custom rule display name.</summary>
    public required string SourceName { get; init; }

    /// <summary>Decision the user made for this candidate.</summary>
    public required CleanupDecision Decision { get; init; }

    /// <summary>Outcome of executing the decision.</summary>
    public required ActionOutcome Outcome { get; init; }

    /// <summary>Measured size in bytes at action time.</summary>
    public long SizeBytes { get; init; }

    /// <summary>Measured file count at action time.</summary>
    public int FileCount { get; init; }

    /// <summary>Actionable failure or skip reason, when the outcome was not successful.</summary>
    public string? FailureReason { get; init; }

    /// <summary>Archive destination for a move that succeeded.</summary>
    public string? ArchiveDestination { get; init; }
}
