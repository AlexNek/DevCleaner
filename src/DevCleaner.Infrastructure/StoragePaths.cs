using System.IO;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Resolves the local storage layout under %LOCALAPPDATA%\DevCleaner: settings file, and
/// directories for templates, custom rules, profiles, discovery sessions, history and logs.
/// </summary>
public sealed class StoragePaths
{
    public StoragePaths(string rootDirectory)
    {
        RootDirectory = rootDirectory;
    }

    public string RootDirectory { get; }

    public string TemplatesDirectory => Path.Combine(RootDirectory, "templates");

    public string RulesDirectory => Path.Combine(RootDirectory, "rules");

    public string ProfilesDirectory => Path.Combine(RootDirectory, "profiles");

    public string HistoryDirectory => Path.Combine(RootDirectory, "history");

    public string SessionsDirectory => Path.Combine(RootDirectory, "sessions");

    public string LogsDirectory => Path.Combine(RootDirectory, "logs");

    public string SettingsFilePath => Path.Combine(RootDirectory, "settings.json");

    /// <summary>Rolling log file path under the logs directory.</summary>
    public string LogFilePath => Path.Combine(LogsDirectory, "devcleaner-.log");

    /// <summary>Creates the local data layout for the current user.</summary>
    public static StoragePaths CreateDefault()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new StoragePaths(Path.Combine(localAppData, "DevCleaner"));
    }

    /// <summary>Creates all storage directories when missing.</summary>
    public void EnsureDirectories()
    {
        Directory.CreateDirectory(TemplatesDirectory);
        Directory.CreateDirectory(RulesDirectory);
        Directory.CreateDirectory(ProfilesDirectory);
        Directory.CreateDirectory(HistoryDirectory);
        Directory.CreateDirectory(SessionsDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }
}
