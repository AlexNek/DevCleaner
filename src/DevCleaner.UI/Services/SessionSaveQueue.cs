using DevCleaner.Application;
using Microsoft.Extensions.Logging;

namespace DevCleaner.UI.Services;

/// <summary>
/// The <see cref="ISessionSaveQueue"/> over <see cref="ScanSessionHandler"/>: pending snapshots sit in one
/// dictionary keyed by profile, a single background consumer writes them one at a time, and the calling thread only
/// ever hands a snapshot in. A store failure is logged on the consumer and never reaches the UI (refactors/05 D2).
/// </summary>
public sealed class SessionSaveQueue(ScanSessionHandler handler, ILogger logger) : ISessionSaveQueue
{
    /// <summary>
    /// How long <see cref="Dispose"/> waits for the writes already queued or in flight before it gives up and lets
    /// the consumer finish them on its own.
    /// </summary>
    internal static readonly TimeSpan ExitFlushTimeout = TimeSpan.FromSeconds(2);

    private readonly object _gate = new();
    private readonly Dictionary<string, SessionSnapshot> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _suspended = new(StringComparer.OrdinalIgnoreCase);
    private readonly ManualResetEventSlim _drained = new(true);
    private Task? _inFlight;
    private bool _disposed;

    /// <inheritdoc />
    public void Schedule(string profileId, SessionSnapshot snapshot)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                logger.LogDebug("Ignored a session save for profile {ProfileId}: the queue is disposed", profileId);
                return;
            }

            // A delete that spans more than the drain suspends its profile before its first await; a raise landing
            // in that window must not queue the deleted profile's state back behind it.
            if (_suspended.Contains(profileId))
            {
                logger.LogDebug("Ignored a session save for profile {ProfileId}: its deletion is in progress", profileId);
                return;
            }

            // Last write wins: one pending snapshot per profile, whatever the number of raises behind it.
            _pending[profileId] = snapshot;
            _drained.Reset();
            _inFlight ??= Task.Run(RunConsumerAsync);
        }
    }

    /// <inheritdoc />
    public IDisposable Suspend(string profileId)
    {
        lock (_gate)
        {
            _suspended.Add(profileId);
            _pending.Remove(profileId);
        }

        return new Suspension(this, profileId);
    }

    /// <inheritdoc />
    public async Task VoidAsync(string profileId)
    {
        lock (_gate)
        {
            _pending.Remove(profileId);
        }

        await DrainInFlightAsync().ConfigureAwait(true);
    }

    /// <inheritdoc />
    public async Task FlushAsync()
    {
        // Each pass waits the consumer out, and the consumer stays alive only while a snapshot is pending, so the
        // pass either empties the queue or picks up work a concurrent UI change scheduled in the meantime.
        while (HasPendingWork())
        {
            await DrainInFlightAsync().ConfigureAwait(true);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        // Disposed first, so nothing new can be scheduled and the consumer's remaining work is a finite list it drains
        // in submission order. The consumer is then waited out, and it is the *only* writer: it clears _drained solely
        // when the queue is empty, so a wait that succeeds means every queued snapshot already reached the store.
        logger.LogDebug("Disposing the session save queue and draining any queued snapshot");
        lock (_gate)
        {
            _disposed = true;
        }

        if (_drained.Wait(ExitFlushTimeout))
        {
            return;
        }

        // A timed-out wait proves nothing about where the in-flight write is — it may be mid-way through staging and
        // moving this very profile's path. Writing the queued snapshot here would be a second writer of one target,
        // and the older snapshot that is still running would land last. The snapshot is left to the consumer, which
        // keeps draining after this returns, and the give-up is reported instead of being papered over.
        logger.LogWarning(
            "The session save queue was disposed while a write is still running; the queued snapshots are left to that writer instead of a second one");
    }

    /// <summary>Waits until no write is running; a consumer only stays alive while something is pending.</summary>
    private async Task DrainInFlightAsync()
    {
        while (true)
        {
            Task? inFlight;
            lock (_gate)
            {
                inFlight = _inFlight;
            }

            if (inFlight is null)
            {
                return;
            }

            await inFlight.ConfigureAwait(true);
        }
    }

    private bool HasPendingWork()
    {
        lock (_gate)
        {
            return _pending.Count > 0 || _inFlight is not null;
        }
    }

    private async Task RunConsumerAsync()
    {
        while (true)
        {
            KeyValuePair<string, SessionSnapshot> next;
            lock (_gate)
            {
                if (_pending.Count == 0)
                {
                    _inFlight = null;
                    _drained.Set();
                    return;
                }

                next = _pending.First();
                _pending.Remove(next.Key);
            }

            try
            {
                await handler.SaveAsync(
                    next.Key,
                    next.Value.Findings,
                    next.Value.RootWarnings,
                    next.Value.Warnings,
                    next.Value.Elapsed,
                    next.Value.CleanupPausedForLater);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Saving the discovery session of profile {ProfileId} failed", next.Key);
            }
        }
    }

    /// <summary>Releases the <see cref="Suspend"/> hold on one profile; disposing it twice changes nothing.</summary>
    private sealed class Suspension(SessionSaveQueue queue, string profileId) : IDisposable
    {
        public void Dispose()
        {
            lock (queue._gate)
            {
                queue._suspended.Remove(profileId);
            }
        }
    }
}
