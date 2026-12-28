namespace DevCleaner.Domain;

/// <summary>
/// Stores the discovery index per profile so unchanged directories are not listed again on
/// the next scan. A missing, unreadable or stale index simply means a full discovery.
/// </summary>
public interface IScanIndexStore
{
    /// <summary>Loads the saved discovery index for the profile, or null when none exists.</summary>
    ScanDirectoryIndex? Load(string profileId);

    /// <summary>Replaces the saved discovery index for the profile.</summary>
    void Save(string profileId, ScanDirectoryIndex index);

    /// <summary>Deletes the saved discovery index for the profile, ignoring a missing index.</summary>
    void Delete(string profileId);
}
