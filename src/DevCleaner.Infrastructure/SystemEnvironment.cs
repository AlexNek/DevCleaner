using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>Operating-system environment facts: user profile path and volume roots.</summary>
public sealed class SystemEnvironment : ISystemEnvironment
{
    public string GetUserProfilePath()
    {
        return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    public string GetVolumeRoot(string path)
    {
        var normalized = PathText.Normalize(path);
        return PathText.GetVolumeRootText(normalized);
    }
}
