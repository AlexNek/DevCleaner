using System.IO;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Settings storage as a plain JSON file. A missing or unreadable file yields defaults;
/// I/O errors are logged, never thrown. <see cref="TrySave"/> reports whether a write reached the file;
/// <see cref="TryLoad"/> reports whether the returned record came from the file or stood in for a transient failure.
/// </summary>
public sealed class JsonSettingsStore : ISettingsSaveReporter, ISettingsLoadReporter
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
    /// Reads the record through the shared helper and returns <see langword="false"/> when an I/O failure or content
    /// the deserializer rejected left it holding a stand-in default. A settings file that has never been written is
    /// reported as a successful read of the defaults — that is what the file does hold, and a decorator's cache may
    /// keep the answer.
    /// </summary>
    public bool TryLoad(out UserSettings settings)
    {
        var fileExistedBeforeRead = File.Exists(_settingsFilePath);
        var loaded = JsonFileHelper.TryRead<UserSettings>(_settingsFilePath, _logger);
        if (loaded is null)
        {
            settings = new UserSettings();
            // Missing before the read → the defaults are the file's answer (true); present but unreadable → a
            // transient failure the caller must not cache (false).
            return !fileExistedBeforeRead;
        }

        settings = loaded;
        return true;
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
