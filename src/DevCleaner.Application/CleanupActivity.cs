namespace DevCleaner.Application;

/// <summary>
/// Live activity for the item currently being processed, reported before it completes: the
/// started item before its verification begins and the recycle operation's running counts.
/// </summary>
public sealed record CleanupActivity(
    int Current,
    int Total,
    string Path,
    CleanupItemStage Stage,
    int WorkDone = 0,
    int WorkTotal = 0);
