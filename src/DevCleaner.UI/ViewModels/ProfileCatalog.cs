using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The profile catalog behind <see cref="ProfileEditorViewModel"/>: the Profiles collection and
/// selection bookkeeping, loading and last-active selection, and the create/save/delete/activate calls
/// into ProfileHandler. The bound properties stay on the view model; this class drives their content.
/// </summary>
public sealed class ProfileCatalog(
    ProfileEditorViewModel owner,
    ProfileHandler profileHandler,
    RuleAuthoringHandler ruleAuthoring,
    IDialogService dialogs,
    ISessionSaveQueue sessionSaveQueue)
{
    private Profile? _loadedProfile;
    private bool _isLoading;

    /// <summary>
    /// The in-flight work the last selection change started (persist the outgoing profile, load the new fields,
    /// then await what the raise set in motion); <see cref="Task.CompletedTask"/> when nothing is running.
    /// </summary>
    public Task PendingProfileSync { get; private set; } = Task.CompletedTask;

    public bool HasLoadedProfile => _loadedProfile is not null;

    /// <summary>Builds the profile from the current editor fields, or null when none is loaded.</summary>
    public Profile? CurrentProfile() => _loadedProfile is null ? null : owner.Fields.BuildProfile(_loadedProfile.Id);

    /// <summary>Loads templates, rules and profiles off the calling thread, then selects the last active profile.</summary>
    public async Task InitializeAsync(UserSettings settings)
    {
        var templates = await ruleAuthoring.LoadTemplatesAsync().ConfigureAwait(true);
        var customRules = await ruleAuthoring.LoadCustomRulesAsync().ConfigureAwait(true);
        var profiles = await LoadProfilesOrCreateAsync().ConfigureAwait(true);
        Initialize(settings, templates, customRules, profiles);
    }

    /// <summary>Applies preloaded templates, rules and profiles and selects the last active profile.</summary>
    public void Initialize(
        UserSettings settings,
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyList<CustomRule> customRules,
        IReadOnlyList<Profile> profiles)
    {
        owner.Fields.LoadRules(templates, customRules, null);
        owner.Profiles.Clear();
        var loaded = profiles.Count == 0 ? CreateDefaultProfile() : profiles;
        foreach (var profile in loaded)
        {
            owner.Profiles.Add(profile);
        }

        var active = owner.Profiles.FirstOrDefault(profile =>
                string.Equals(profile.Id, settings.ActiveProfileId, StringComparison.OrdinalIgnoreCase))
            ?? owner.Profiles[0];
        Activate(active);
    }

    /// <summary>Reloads templates and custom rules off the calling thread after the settings window changed them.</summary>
    public async Task RefreshRulesAsync()
    {
        var templates = await ruleAuthoring.LoadTemplatesAsync().ConfigureAwait(true);
        var customRules = await ruleAuthoring.LoadCustomRulesAsync().ConfigureAwait(true);
        owner.Fields.LoadRules(templates, customRules, null);
    }

    /// <summary>Persists the current profile off the calling thread and returns the saved record.</summary>
    public async Task<Profile?> SaveCurrentAsync()
    {
        if (_loadedProfile is null)
        {
            owner.Fields.StatusMessage = "No profile selected.";
            return null;
        }

        var saved = owner.Fields.BuildProfile(_loadedProfile.Id);
        await profileHandler.SaveProfileAsync(saved).ConfigureAwait(true);
        _loadedProfile = saved;
        var index = IndexOf(saved.Id);
        if (index >= 0)
        {
            _isLoading = true;
            try
            {
                owner.Profiles[index] = saved;
                owner.SelectedProfile = saved;
            }
            finally
            {
                _isLoading = false;
            }
        }

        owner.Fields.StatusMessage = $"Saved profile '{saved.Name}'.";
        owner.RaiseActiveProfileChanged(saved);
        await AwaitRaisedProfileSyncAsync().ConfigureAwait(true);
        return saved;
    }

    /// <summary>Adopts a profile persisted by another workflow (for example an added exclusion).</summary>
    public void ApplyExternalProfile(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _loadedProfile = profile;
        var index = IndexOf(profile.Id);
        _isLoading = true;
        try
        {
            if (index >= 0)
            {
                owner.Profiles[index] = profile;
            }

            owner.SelectedProfile = owner.Profiles.FirstOrDefault(item =>
                string.Equals(item.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
            owner.Fields.UpdateExclusions(profile);
        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>Handles a user-driven selection change: persist the previous profile and load the new fields.</summary>
    public void HandleSelectedProfileChanged(Profile? value)
    {
        if (_isLoading || value is null) return;
        if (_loadedProfile is not null && string.Equals(_loadedProfile.Id, value.Id, StringComparison.OrdinalIgnoreCase)) return;

        PendingProfileSync = PersistLoadAndSyncAsync(value);
    }

    public async Task NewProfileAsync()
    {
        await PersistLoadedAsync().ConfigureAwait(true);
        var profile = ProfileHandler.CreateProfile("New profile");
        await profileHandler.SaveProfileAsync(profile).ConfigureAwait(true);
        owner.Profiles.Add(profile);
        Activate(profile);
        owner.Fields.StatusMessage = "Created a new profile. Add roots and templates, then save.";
        await AwaitRaisedProfileSyncAsync().ConfigureAwait(true);
    }

    public async Task DeleteProfileAsync()
    {
        var target = owner.SelectedProfile;
        if (target is null) return;

        if (!dialogs.Confirm("Delete profile", $"Delete profile '{target.Name}'? This cannot be undone."))
        {
            return;
        }

        await sessionSaveQueue.VoidAsync(target.Id).ConfigureAwait(true);
        await profileHandler.DeleteProfileAsync(target.Id).ConfigureAwait(true);
        _isLoading = true;
        owner.Profiles.Remove(target);
        _isLoading = false;
        _loadedProfile = null;
        if (owner.Profiles.Count == 0)
        {
            var fallback = ProfileHandler.CreateProfile("Default");
            await profileHandler.SaveProfileAsync(fallback).ConfigureAwait(true);
            owner.Profiles.Add(fallback);
        }

        Activate(owner.Profiles[0]);
        owner.Fields.StatusMessage = $"Deleted profile '{target.Name}'.";
        await AwaitRaisedProfileSyncAsync().ConfigureAwait(true);
    }

    private void Activate(Profile profile)
    {
        LoadProfileFields(profile);
        _isLoading = true;
        try
        {
            owner.SelectedProfile = profile;
        }
        finally
        {
            _isLoading = false;
        }

        owner.RaiseActiveProfileChanged(profile);
        if (owner.PendingProfileSyncObserver?.Invoke() is { } raisedWork)
        {
            PendingProfileSync = raisedWork;
        }
    }

    private async Task PersistLoadAndSyncAsync(Profile value)
    {
        await PersistLoadedAsync().ConfigureAwait(true);
        LoadProfileFields(value);
        owner.RaiseActiveProfileChanged(value);
        await AwaitRaisedProfileSyncAsync().ConfigureAwait(true);
    }

    /// <summary>
    /// A raised active-profile change starts off-thread work in the profile-sync coordinator; folding that task
    /// into the calling command's task means one await by the caller covers the whole persistence chain.
    /// </summary>
    private async Task AwaitRaisedProfileSyncAsync()
    {
        if (owner.PendingProfileSyncObserver?.Invoke() is { } raisedWork)
        {
            await raisedWork.ConfigureAwait(true);
        }
    }

    private async Task PersistLoadedAsync()
    {
        if (_loadedProfile is null) return;

        var saved = owner.Fields.BuildProfile(_loadedProfile.Id);
        await profileHandler.SaveProfileAsync(saved).ConfigureAwait(true);
        var previousId = _loadedProfile.Id;
        _loadedProfile = saved;
        var index = IndexOf(previousId);
        if (index >= 0)
        {
            _isLoading = true;
            try
            {
                owner.Profiles[index] = saved;
            }
            finally
            {
                _isLoading = false;
            }
        }
    }

    /// <summary>Loads the profiles, persisting a Default profile when the store is empty.</summary>
    private async Task<IReadOnlyList<Profile>> LoadProfilesOrCreateAsync()
    {
        var profiles = await profileHandler.LoadProfilesAsync().ConfigureAwait(true);
        if (profiles.Count > 0) return profiles;

        var defaults = ProfileHandler.CreateProfile("Default");
        await profileHandler.SaveProfileAsync(defaults).ConfigureAwait(true);
        return [defaults];
    }

    /// <summary>
    /// Persists a Default profile on the calling thread. Reached only through the preloaded startup snapshot
    /// (plan D3's retained synchronous startup pair) on a first run with an empty store.
    /// </summary>
    private IReadOnlyList<Profile> CreateDefaultProfile()
    {
        var defaults = ProfileHandler.CreateProfile("Default");
        profileHandler.SaveProfile(defaults);
        return [defaults];
    }

    private void LoadProfileFields(Profile profile)
    {
        _loadedProfile = profile;
        owner.Fields.LoadProfile(profile);
    }

    private int IndexOf(string profileId)
    {
        for (var i = 0; i < owner.Profiles.Count; i++)
        {
            if (string.Equals(owner.Profiles[i].Id, profileId, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}
