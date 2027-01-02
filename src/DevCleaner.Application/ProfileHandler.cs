using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Profile workflow: loads, creates, saves and deletes named profiles through the profile store.
/// </summary>
public sealed class ProfileHandler
{
    private readonly IProfileStore _profileStore;
    private readonly IScanSessionStore? _sessionStore;
    private readonly IScanIndexStore? _scanIndexStore;

    public ProfileHandler(
        IProfileStore profileStore,
        IScanSessionStore? sessionStore = null,
        IScanIndexStore? scanIndexStore = null)
    {
        _profileStore = profileStore;
        _sessionStore = sessionStore;
        _scanIndexStore = scanIndexStore;
    }

    /// <summary>Loads all saved profiles.</summary>
    public IReadOnlyList<Profile> LoadProfiles()
    {
        return _profileStore.LoadProfiles();
    }

    /// <summary>Loads all saved profiles off the calling thread.</summary>
    public Task<IReadOnlyList<Profile>> LoadProfilesAsync() => Task.Run(LoadProfiles);

    /// <summary>Creates a new unsaved profile with a fresh identifier and safe defaults.</summary>
    public static Profile CreateProfile(string name)
    {
        return new Profile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = string.IsNullOrWhiteSpace(name) ? "New profile" : name.Trim(),
            AllowPermanentDeletion = false,
        };
    }

    /// <summary>Persists a profile.</summary>
    public void SaveProfile(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profileStore.SaveProfile(profile);
    }

    /// <summary>Persists a profile off the calling thread.</summary>
    public Task SaveProfileAsync(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Task.Run(() => SaveProfile(profile));
    }

    /// <summary>Deletes a profile by identifier off the calling thread, together with its saved discovery session and index.</summary>
    public Task DeleteProfileAsync(string profileId) => Task.Run(() => DeleteProfile(profileId));

    /// <summary>Deletes a profile by identifier together with its saved discovery session and index.</summary>
    private void DeleteProfile(string profileId)
    {
        _profileStore.DeleteProfile(profileId);
        _sessionStore?.Delete(profileId);
        _scanIndexStore?.Delete(profileId);
    }
}
