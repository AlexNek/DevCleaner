using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>Outcome of a cleanup run: records, updated findings and summary totals.</summary>
public sealed record CleanupResult
{
    /// <summary>Identifier of the recorded history run; null when nothing was acted on.</summary>
    public string? RunId { get; init; }

    /// <summary>History entries recorded for this run.</summary>
    public IReadOnlyList<HistoryEntry> Entries { get; init; } = [];

    /// <summary>All findings after the run, with updated statuses and outcomes.</summary>
    public IReadOnlyList<Finding> Findings { get; init; } = [];

    /// <summary>True when cancellation stopped the run before all items were processed.</summary>
    public bool WasCancelled { get; init; }

    /// <summary>True when the run stopped after the current item to continue in a later run.</summary>
    public bool WasPausedForLater { get; init; }

    /// <summary>Entries moved to the Recycle Bin.</summary>
    public int RecycledCount => Entries.Count(entry => entry.Outcome == ActionOutcome.Recycled);

    /// <summary>Entries archived.</summary>
    public int MovedCount => Entries.Count(entry => entry.Outcome == ActionOutcome.Moved);

    /// <summary>Entries permanently deleted.</summary>
    public int RemovedCount => Entries.Count(entry => entry.Outcome == ActionOutcome.Removed);

    /// <summary>Entries skipped during revalidation or due to collisions.</summary>
    public int SkippedCount => Entries.Count(entry => entry.Outcome == ActionOutcome.Skipped);

    /// <summary>Entries that failed.</summary>
    public int FailedCount => Entries.Count(entry => entry.Outcome == ActionOutcome.Failed);

    /// <summary>Entries cancelled before processing.</summary>
    public int CancelledCount => Entries.Count(entry => entry.Outcome == ActionOutcome.Cancelled);

    /// <summary>Sum of measured sizes of the run's entries.</summary>
    public long ProcessedSizeBytes => Entries.Sum(entry => entry.SizeBytes);
}
