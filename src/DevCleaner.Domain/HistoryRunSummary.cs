namespace DevCleaner.Domain;

/// <summary>
/// Summary of a cleanup run listed in the history view's index.
/// </summary>
public sealed record HistoryRunSummary
{
    /// <summary>Run identifier.</summary>
    public required string Id { get; init; }

    /// <summary>UTC time the cleanup started.</summary>
    public DateTime StartedUtc { get; init; }

    /// <summary>UTC time the cleanup ended.</summary>
    public DateTime CompletedUtc { get; init; }

    /// <summary>Display name of the profile used, when any.</summary>
    public string? ProfileName { get; init; }

    /// <summary>Total actioned entries in the run.</summary>
    public int EntryCount { get; init; }

    /// <summary>Entries moved to the Recycle Bin.</summary>
    public int RecycledCount { get; init; }

    /// <summary>Entries moved to the archive.</summary>
    public int MovedCount { get; init; }

    /// <summary>Entries permanently deleted.</summary>
    public int RemovedCount { get; init; }

    /// <summary>Entries skipped.</summary>
    public int SkippedCount { get; init; }

    /// <summary>Entries that failed.</summary>
    public int FailedCount { get; init; }

    /// <summary>Entries cancelled before processing.</summary>
    public int CancelledCount { get; init; }

    /// <summary>Sum of measured sizes of the run's entries.</summary>
    public long TotalSizeBytes { get; init; }
}
