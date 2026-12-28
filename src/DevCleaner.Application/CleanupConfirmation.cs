namespace DevCleaner.Application;

/// <summary>
/// Summary shown for the single explicit cleanup confirmation: action breakdown, total size,
/// archive destination, deletion mode, warnings and caveats.
/// </summary>
public sealed record CleanupConfirmation
{
    /// <summary>Findings that will be moved to the archive.</summary>
    public int ArchiveCount { get; init; }

    /// <summary>Findings that will be sent to the Recycle Bin, including nested findings removed with the outer folder that contains them.</summary>
    public int RecycleCount { get; init; }

    /// <summary>Findings that will be permanently deleted (opt-in).</summary>
    public int PermanentDeleteCount { get; init; }

    /// <summary>Nested findings already counted in the action of the outer folder that covers them (handled with that folder, not processed separately).</summary>
    public int CoveredNestedCount { get; init; }

    /// <summary>Total measured size in bytes of the selected findings.</summary>
    public long TotalSizeBytes { get; init; }

    /// <summary>Effective archive directory, when configured.</summary>
    public string? ArchiveDirectory { get; init; }

    /// <summary>Explanation when the archive directory is refused; null when acceptable.</summary>
    public string? ArchiveValidationError { get; init; }

    /// <summary>Honest space-impact note for archive moves; null when there are no archive moves.</summary>
    public string? SpaceNote { get; init; }

    /// <summary>True when permanent deletion is part of the cleanup and needs a separate acknowledgment.</summary>
    public bool RequiresPermanentAcknowledgment { get; init; }

    /// <summary>Distinct warnings carried by the selected findings.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>True when at least one finding has an actionable decision.</summary>
    public bool HasActions => ArchiveCount + RecycleCount + PermanentDeleteCount > 0;
}
