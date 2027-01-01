using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Settings workflow: loads and saves the plain settings DTO through the settings store.
/// </summary>
public sealed class SettingsHandler
{
    private readonly ISettingsStore _settingsStore;

    /// <summary>
    /// Serialises <see cref="UpdateAsync"/> so two callers that each change different fields of the one
    /// settings record cannot both read the same base and then overwrite each other. Non-blocking: the
    /// waiters await, no thread is held.
    /// </summary>
    private readonly SemaphoreSlim _updateGate = new(1, 1);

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
        return Task.Run(() => _settingsStore.Save(settings));
    }

    /// <summary>
    /// Reads the settings the store holds, applies <paramref name="mutate"/> and persists the result as one
    /// indivisible step, and returns what was written. The read, the change and the write run together off
    /// the calling thread and inside <see cref="_updateGate"/>, so a second concurrent update of a different
    /// field is queued behind it and sees this write in its own base. The delegate must build a new record
    /// from its argument and captured values only — it runs on a pool thread and must touch no UI state.
    /// </summary>
    public Task<UserSettings> UpdateAsync(Func<UserSettings, UserSettings> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        return UpdateCoreAsync(mutate);
    }

    private async Task<UserSettings> UpdateCoreAsync(Func<UserSettings, UserSettings> mutate)
    {
        await _updateGate.WaitAsync();
        try
        {
            return await Task.Run(() =>
            {
                var latest = mutate(_settingsStore.Load());
                _settingsStore.Save(latest);
                return latest;
            });
        }
        finally
        {
            _updateGate.Release();
        }
    }
}
