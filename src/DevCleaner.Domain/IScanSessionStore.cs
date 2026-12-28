namespace DevCleaner.Domain;

/// <summary>
/// Stores the last discovery session per profile so findings and pending decisions survive
/// an application restart.
/// </summary>
public interface IScanSessionStore
{
    /// <summary>Loads the saved session for the profile, or null when none exists.</summary>
    ScanSession? Load(string profileId);

    /// <summary>Replaces the saved session for the session's profile.</summary>
    void Save(ScanSession session);

    /// <summary>Deletes the saved session for the profile, ignoring a missing session.</summary>
    void Delete(string profileId);
}
