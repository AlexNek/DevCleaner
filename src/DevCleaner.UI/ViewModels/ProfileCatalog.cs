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
    IDialogService dialogs)
{
    private Profile? _loadedProfile;
    private bool _isLoading;

    public bool HasLoadedProfile => _loadedProfile is not null;

    /// <summary>Builds the profile from the current editor fields, or null when none is loaded.</summary>
    public Profile? CurrentProfile() => _loadedProfile is null ? null : owner.Fields.BuildProfile(_loadedProfile.Id);

    /// <summary>Loads templates, rules and profiles and selects the last active profile.</summary>
    public void Initialize(UserSettings settings)
        => Initialize(settings, ruleAuthoring.LoadTemplates(), ruleAuthoring.LoadCustomRules(), profileHandler.LoadProfiles());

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

    /// <summary>Reloads templates and custom rules after the settings window changed them.</summary>
    public void RefreshRules()
        => owner.Fields.LoadRules(ruleAuthoring.LoadTemplates(), ruleAuthoring.LoadCustomRules(), null);

    /// <summary>Persists the current profile and returns the saved record.</summary>
    public Profile? SaveCurrent()
    {
        if (_loadedProfile is null)
        {
            owner.Fields.StatusMessage = "No profile selected.";
            return null;
        }

        var saved = owner.Fields.BuildProfile(_loadedProfile.Id);
        profileHandler.SaveProfile(saved);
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

        PersistLoaded();
        LoadProfileFields(value);
        owner.RaiseActiveProfileChanged(value);
    }

    public void NewProfile()
    {
        PersistLoaded();
        var profile = ProfileHandler.CreateProfile("New profile");
        profileHandler.SaveProfile(profile);
        owner.Profiles.Add(profile);
        Activate(profile);
        owner.Fields.StatusMessage = "Created a new profile. Add roots and templates, then save.";
    }

    public void DeleteProfile()
    {
        var target = owner.SelectedProfile;
        if (target is null) return;

        if (!dialogs.Confirm("Delete profile", $"Delete profile '{target.Name}'? This cannot be undone."))
        {
            return;
        }

        profileHandler.DeleteProfile(target.Id);
        _isLoading = true;
        owner.Profiles.Remove(target);
        _isLoading = false;
        _loadedProfile = null;
        if (owner.Profiles.Count == 0)
        {
            var fallback = ProfileHandler.CreateProfile("Default");
            profileHandler.SaveProfile(fallback);
            owner.Profiles.Add(fallback);
        }

        Activate(owner.Profiles[0]);
        owner.Fields.StatusMessage = $"Deleted profile '{target.Name}'.";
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
    }

    private void PersistLoaded()
    {
        if (_loadedProfile is null) return;

        var saved = owner.Fields.BuildProfile(_loadedProfile.Id);
        profileHandler.SaveProfile(saved);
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
