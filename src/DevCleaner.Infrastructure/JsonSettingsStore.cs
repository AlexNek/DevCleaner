using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Settings storage as a plain JSON file. A missing or unreadable file yields defaults;
/// I/O errors are logged, never thrown. <see cref="TrySave"/> reports whether a write reached the file.
/// </summary>
public sealed class JsonSettingsStore : ISettingsSaveReporter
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
        // The Domain member keeps its never-throw contract and drops the outcome; a caller that must know whether
        // the record landed uses TrySave.
        _ = TrySave(settings);
    }

    /// <summary>
    /// Writes the record through the shared atomic helper and returns <see langword="false"/> when an I/O failure
    /// (a full or read-only drive, the file held by another process) left the previous file in place.
    /// </summary>
    public bool TrySave(UserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return JsonFileHelper.TryWrite(_settingsFilePath, settings, _logger);
    }
}
