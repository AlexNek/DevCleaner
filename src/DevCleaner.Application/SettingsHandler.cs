using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Settings workflow: loads and saves the plain settings DTO through the settings store.
/// </summary>
public sealed class SettingsHandler
{
    private readonly ISettingsStore _settingsStore;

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

    /// <summary>Persists settings off the calling thread.</summary>
    public Task SaveAsync(UserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Task.Run(() => _settingsStore.Save(settings));
    }
}
