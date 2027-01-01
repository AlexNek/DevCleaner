using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Settings workflow: loads and saves the plain settings DTO through the settings store.
/// </summary>
public sealed class SettingsHandler
{
    private readonly ISettingsStore _settingsStore;

    /// <summary>
    /// One ordered writer for the whole settings record. Every read-modify-write and every whole-record save
    /// is chained behind the work already submitted, so two callers that each change different fields cannot
    /// both read the same base and overwrite each other, and the newest submitted record is the last one the
    /// store sees. Chained tasks rather than a semaphore: a semaphore does not promise its waiters any order,
    /// and the order the writes land in is exactly what this guard exists to control. Non-blocking: the waiters
    /// await, no thread is held.
    /// </summary>
    private readonly object _sequenceGate = new();

    private Task _sequence = Task.CompletedTask;

    public SettingsHandler(ISettingsStore settingsStore)
    {
        _settingsStore = settingsStore;
    }

    /// <summary>Loads settings; defaults are returned when no settings file exists.</summary>
    public UserSettings Load()
    {
        return _settingsStore.Load();
    }

    /// <summary>Loads settings off the calling thread.</summary>
    public Task<UserSettings> LoadAsync() => Task.Run(Load);

    /// <summary>
    /// Persists settings off the calling thread. Writes the value as a whole record: a caller that owns
    /// only some of the fields must use <see cref="UpdateAsync"/> instead, or it persists a copy it read
    /// before someone else's change and silently drops that change.
    /// </summary>
    public Task SaveAsync(UserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Enqueue(() => _settingsStore.Save(settings));
    }

    /// <summary>
    /// Reads the settings the store holds, applies <paramref name="mutate"/> and persists the result as one
    /// indivisible step, and returns the record the store actually holds afterwards. The read, the change and
    /// the write run together off the calling thread and inside the ordered writer, so a second concurrent
    /// update of a different field is queued behind it and sees this write in its own base. When the store
    /// refuses the write (a decorator that gates its cache on a reporter's answer, a full drive, a file held
    /// elsewhere) the caller sees the value that is still on disk rather than the proposal that never landed.
    /// The delegate must build a new record from its argument and captured values only — it runs on a pool
    /// thread and must touch no UI state.
    /// </summary>
    public Task<UserSettings> UpdateAsync(Func<UserSettings, UserSettings> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        return Enqueue(() =>
        {
            var latest = mutate(_settingsStore.Load());
            _settingsStore.Save(latest);
            // Ask the store what it now holds rather than trusting the proposal: a refused write leaves the
            // cached record unchanged, and callers that carry the returned value as their own copy must not
            // start from a record the file never received.
            return _settingsStore.Load();
        });
    }

    /// <summary>
    /// Appends <paramref name="work"/> to the handler's single writer chain and returns its task. Each unit runs
    /// on a pool thread only after the one submitted before it has finished, whatever that one returned. A unit
    /// that faults does not strand the ones behind it — the next writer still needs its settings persisted.
    /// </summary>
    private Task<T> Enqueue<T>(Func<T> work)
    {
        lock (_sequenceGate)
        {
            var scheduled = _sequence.ContinueWith(
                _ => work(),
                CancellationToken.None,
                TaskContinuationOptions.DenyChildAttach,
                TaskScheduler.Default);
            _sequence = scheduled;
            return scheduled;
        }
    }

    private Task Enqueue(Action work) => Enqueue<object?>(() =>
    {
        work();
        return null;
    });
}
