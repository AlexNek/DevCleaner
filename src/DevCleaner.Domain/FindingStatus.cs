namespace DevCleaner.Domain;

/// <summary>
/// Lifecycle state of a finding: from discovery through cleanup.
/// </summary>
public enum FindingStatus
{
    /// <summary>Discovered by a scan; no action taken.</summary>
    Discovered,

    /// <summary>Contains protected content or an embedded reparse point; blocked, never partially cleaned.</summary>
    Blocked,

    /// <summary>Excluded by the user; persisted to the profile exclusions.</summary>
    Excluded,

    /// <summary>The folder could not be fully read during scanning.</summary>
    Inaccessible,

    /// <summary>Sent to the Recycle Bin.</summary>
    Recycled,

    /// <summary>Moved to the archive directory.</summary>
    Archived,

    /// <summary>Deleted permanently.</summary>
    Removed,

    /// <summary>Skipped during cleanup (collision, changed since scan, uncertain target).</summary>
    Skipped,

    /// <summary>Cleanup failed for this item.</summary>
    Failed,

    /// <summary>Cleanup was cancelled before this item was processed.</summary>
    Cancelled,
}
