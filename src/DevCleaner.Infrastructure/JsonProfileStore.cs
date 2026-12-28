using System.IO;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Profile storage: one plain JSON file per profile. A missing directory or file is an
/// empty set; I/O errors are logged, never thrown.
/// </summary>
public sealed class JsonProfileStore : IProfileStore
{
    private readonly string _profilesDirectory;
    private readonly ILogger _logger;

    public JsonProfileStore(string profilesDirectory, ILogger logger)
    {
        _profilesDirectory = profilesDirectory;
        _logger = logger;
    }

    public IReadOnlyList<Profile> LoadProfiles()
    {
        var profiles = new List<Profile>();
        if (!Directory.Exists(_profilesDirectory))
        {
            return profiles;
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(_profilesDirectory, "*.json").OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                var profile = JsonFileHelper.TryRead<Profile>(file, _logger);
                if (profile is not null)
                {
                    profiles.Add(profile);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not enumerate profiles directory {Directory}", _profilesDirectory);
        }

        return profiles;
    }

    public void SaveProfile(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var path = Path.Combine(_profilesDirectory, JsonFileHelper.GetSafeFileStem(profile.Id) + ".json");
        JsonFileHelper.TryWrite(path, profile, _logger);
    }

    public void DeleteProfile(string profileId)
    {
        var path = Path.Combine(_profilesDirectory, JsonFileHelper.GetSafeFileStem(profileId) + ".json");
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not delete profile file {FilePath}", path);
        }
    }
}
