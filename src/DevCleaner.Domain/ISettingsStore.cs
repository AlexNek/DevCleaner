namespace DevCleaner.Domain;

/// <summary>
/// Persists application settings as a plain JSON file. I/O errors are logged, never thrown.
/// </summary>
public interface ISettingsStore
{
    /// <summary>Loads settings; returns defaults when the file is missing.</summary>
    UserSettings Load();

    /// <summary>Saves settings.</summary>
    void Save(UserSettings settings);
}
