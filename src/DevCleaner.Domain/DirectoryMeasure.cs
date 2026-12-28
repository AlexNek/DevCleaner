namespace DevCleaner.Domain;

/// <summary>
/// Recursive measurement of a candidate folder. Reparse points inside are never followed;
/// protected content is reported instead of blocking the measurement.
/// </summary>
public sealed record DirectoryMeasure
{
    /// <summary>Total size in bytes of files measured inside the folder.</summary>
    public long SizeBytes { get; init; }

    /// <summary>Number of files measured inside the folder.</summary>
    public int FileCount { get; init; }

    /// <summary>Newest file last-write time inside the folder, when any file was measured.</summary>
    public DateTime? LastWriteUtc { get; init; }

    /// <summary>True when protected content was encountered inside the folder.</summary>
    public bool ContainsProtectedContent { get; init; }

    /// <summary>Description of the first protected item encountered.</summary>
    public string? ProtectedContentDetail { get; init; }

    /// <summary>True when a reparse point was encountered inside the folder.</summary>
    public bool ContainsReparsePoint { get; init; }

    /// <summary>Description of the first reparse point encountered.</summary>
    public string? ReparsePointDetail { get; init; }

    /// <summary>False when the candidate folder itself could not be read.</summary>
    public bool IsAccessible { get; init; } = true;

    /// <summary>True when some inner files or folders could not be read and the size is a lower bound.</summary>
    public bool IsIncomplete { get; init; }

    /// <summary>Content-evidence summary of the measured files (generated output versus hand-authored).</summary>
    public OutputEvidence Evidence { get; init; } = OutputEvidence.Empty;

    /// <summary>Reason for the first access error, when any.</summary>
    public string? ErrorReason { get; init; }
}
