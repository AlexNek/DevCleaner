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
    /// How long <see cref="Dispose"/> waits for the writes already queued or in flight before it writes the rest inline.
    /// </summary>
    internal static readonly TimeSpan ExitFlushTimeout = TimeSpan.FromSeconds(2);

    private readonly object _gate = new();
    private readonly Dictionary<string, SessionSnapshot> _pending = new(StringComparer.OrdinalIgnoreCase);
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

            // Last write wins: one pending snapshot per profile, whatever the number of raises behind it.
            _pending[profileId] = snapshot;
            _drained.Reset();
            _inFlight ??= Task.Run(RunConsumerAsync);
        }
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
        // in submission order. The consumer is then waited out *before* the leftover is written: it may still be
        // writing an older snapshot of the same profile, and two writers of one target both stage and move that same
        // path, so a leftover that lands first is overwritten by the older snapshot the consumer is still writing.
        lock (_gate)
        {
            _disposed = true;
        }

        _drained.Wait(ExitFlushTimeout);

        List<KeyValuePair<string, SessionSnapshot>> leftover;
        lock (_gate)
        {
            leftover = _pending.ToList();
            _pending.Clear();
        }

        foreach (var (profileId, snapshot) in leftover)
        {
            WriteInline(profileId, snapshot);
        }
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

    private void WriteInline(string profileId, SessionSnapshot snapshot)
    {
        try
        {
            handler.Save(
                profileId,
                snapshot.Findings,
                snapshot.RootWarnings,
                snapshot.Warnings,
                snapshot.Elapsed,
                snapshot.CleanupPausedForLater);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Saving the discovery session of profile {ProfileId} failed during the exit flush", profileId);
        }
    }
}
