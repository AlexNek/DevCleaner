namespace DevCleaner.Domain;

/// <summary>
/// A single cleanup run: one JSON-lines file under the history directory, one line per entry.
/// </summary>
public sealed record CleanupRunRecord
{
    /// <summary>Run identifier; also the history file name stem.</summary>
    public required string Id { get; init; }

    /// <summary>UTC time the cleanup started.</summary>
    public DateTime StartedUtc { get; init; }

    /// <summary>UTC time the cleanup ended (including cancellation).</summary>
    public DateTime CompletedUtc { get; init; }

    /// <summary>Display name of the profile used, when any.</summary>
    public string? ProfileName { get; init; }

    /// <summary>Entries recorded for this run.</summary>
    public IReadOnlyList<HistoryEntry> Entries { get; init; } = [];
}
