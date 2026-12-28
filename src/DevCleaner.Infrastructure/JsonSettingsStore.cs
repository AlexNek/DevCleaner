using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Settings storage as a plain JSON file. A missing or unreadable file yields defaults;
/// I/O errors are logged, never thrown.
/// </summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private readonly string _settingsFilePath;
    private readonly ILogger _logger;

    public JsonSettingsStore(string settingsFilePath, ILogger logger)
    {
        _settingsFilePath = settingsFilePath;
        _logger = logger;
    }

    public UserSettings Load()
    {
        return JsonFileHelper.TryRead<UserSettings>(_settingsFilePath, _logger) ?? new UserSettings();
    }

    public void Save(UserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        JsonFileHelper.TryWrite(_settingsFilePath, settings, _logger);
    }
}
