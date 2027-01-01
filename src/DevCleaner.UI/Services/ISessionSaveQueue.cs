using DevCleaner.Application;
using DevCleaner.Domain;

namespace DevCleaner.UI.Services;

/// <summary>
/// The session state captured on the UI thread for one profile: the same values a session save takes, handed to
/// <see cref="ISessionSaveQueue.Schedule"/> by reference so the queue writes the state as it was at the raise.
/// </summary>
public sealed record SessionSnapshot(
    IReadOnlyList<Finding> Findings,
    IReadOnlyList<RootWarning> RootWarnings,
    IReadOnlyList<string> Warnings,
    TimeSpan Elapsed,
    bool CleanupPausedForLater);

/// <summary>
/// Coalescing queue for discovery-session writes: one pending snapshot per profile, drained by a single background
/// consumer one write at a time, so a burst of findings changes costs one write instead of one per change
/// (refactors/05 D2). Scheduling never blocks the UI thread, and a failure never reaches it.
/// </summary>
public interface ISessionSaveQueue : IDisposable
{
    /// <summary>
    /// Records <paramref name="snapshot"/> as the single pending value for <paramref name="profileId"/> — a newer
    /// schedule replaces it, last write wins — and signals the consumer. Returns immediately.
    /// </summary>
    void Schedule(string profileId, SessionSnapshot snapshot);

    /// <summary>
    /// Drops the pending snapshot of <paramref name="profileId"/> and completes once no write is in flight, so a
    /// caller that deletes the session file can await this first and never have a queued snapshot recreate it.
    /// </summary>
    Task VoidAsync(string profileId);

    /// <summary>
    /// Suspends snapshots scheduled for <paramref name="profileId"/> — <see cref="Schedule"/> drops them instead of
    /// queueing — until the returned token is disposed. A caller whose delete spans more than the queue's drain
    /// (<see cref="VoidAsync"/> followed by the file delete itself) takes this before its first await, so no raise
    /// in that window can queue a new snapshot of the deleted profile behind the drain.
    /// </summary>
    IDisposable Suspend(string profileId);

    /// <summary>Completes when nothing is pending and no write is in flight.</summary>
    Task FlushAsync();
}
