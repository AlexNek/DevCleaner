namespace DevCleaner.Domain;

/// <summary>
/// Action outcome recorded in history for a finding acted on during cleanup.
/// </summary>
public enum ActionOutcome
{
    /// <summary>Moved to the Recycle Bin.</summary>
    Recycled,

    /// <summary>Moved to the archive directory.</summary>
    Moved,

    /// <summary>Permanently deleted.</summary>
    Removed,

    /// <summary>Not acted on (collision, changed target, uncertain item).</summary>
    Skipped,

    /// <summary>The action failed; the reason is recorded per item.</summary>
    Failed,

    /// <summary>Cleanup was cancelled before this item was processed.</summary>
    Cancelled,
}
