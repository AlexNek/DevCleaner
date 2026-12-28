namespace DevCleaner.Domain;

/// <summary>
/// Operating-system environment facts used by the safety rules and archive checks.
/// </summary>
public interface ISystemEnvironment
{
    /// <summary>Full path of the current user's profile folder.</summary>
    string GetUserProfilePath();

    /// <summary>Volume root (for example "C:\") that contains the given path.</summary>
    string GetVolumeRoot(string path);
}
