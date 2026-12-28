namespace DevCleaner.Domain;

/// <summary>
/// Persists profiles as plain JSON files. A missing file is an empty set; I/O errors are
/// logged, never thrown.
/// </summary>
public interface IProfileStore
{
    /// <summary>Loads all saved profiles.</summary>
    IReadOnlyList<Profile> LoadProfiles();

    /// <summary>Saves a profile (one file per profile).</summary>
    void SaveProfile(Profile profile);

    /// <summary>Deletes a profile.</summary>
    void DeleteProfile(string profileId);
}
