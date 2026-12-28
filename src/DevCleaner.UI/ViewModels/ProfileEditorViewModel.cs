using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Profile selection and commands: load, create, save, delete and switch profiles, delegating
/// the editable fields to <see cref="Fields"/>.
/// </summary>
public sealed partial class ProfileEditorViewModel : ObservableObject
{
    private readonly ProfileHandler _profileHandler;
    private readonly RuleAuthoringHandler _ruleAuthoring;
    private readonly IDialogService _dialogs;
    private Profile? _loadedProfile;
    private bool _isLoading;

    public ProfileEditorViewModel(ProfileHandler profileHandler, RuleAuthoringHandler ruleAuthoring, IDialogService dialogs)
    {
        _profileHandler = profileHandler;
        _ruleAuthoring = ruleAuthoring;
        _dialogs = dialogs;
        Fields.AgeThresholdChanged += () => AgeThresholdChanged?.Invoke();
    }

    /// <summary>Raised when the selected profile changes or is saved.</summary>
    public event Action<Profile?>? ActiveProfileChanged;

    /// <summary>Raised when the age-threshold text changes so staleness can be re-evaluated.</summary>
    public event Action? AgeThresholdChanged;

    /// <summary>Raised after the dialog save persists the profile so the editor window can close.</summary>
    public event Action? CloseRequested;

    /// <summary>Editable fields of the selected profile.</summary>
    public ProfileFieldsViewModel Fields { get; } = new();

    public ObservableCollection<Profile> Profiles { get; } = [];

    [ObservableProperty]
    private Profile? _selectedProfile;

    partial void OnSelectedProfileChanged(Profile? value)
    {
        if (_isLoading || value is null)
        {
            return;
        }

        if (_loadedProfile is not null && string.Equals(_loadedProfile.Id, value.Id, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        PersistLoaded();
        LoadProfileFields(value);
        ActiveProfileChanged?.Invoke(value);
    }

    /// <summary>Loads templates, rules and profiles and selects the last active profile.</summary>
    public void Initialize(UserSettings settings)
    {
        Initialize(
            settings,
            _ruleAuthoring.LoadTemplates(),
            _ruleAuthoring.LoadCustomRules(),
            _profileHandler.LoadProfiles());
    }

    /// <summary>
    /// Applies preloaded templates, rules and profiles and selects the last active profile so
    /// startup loading can happen off the UI thread.
    /// </summary>
    public void Initialize(
        UserSettings settings,
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyList<CustomRule> customRules,
        IReadOnlyList<Profile> profiles)
    {
        Fields.LoadRules(templates, customRules, null);
        Profiles.Clear();
        var loaded = profiles.Count == 0 ? CreateDefaultProfile() : profiles;
        foreach (var profile in loaded)
        {
            Profiles.Add(profile);
        }

        var active = Profiles.FirstOrDefault(profile =>
                string.Equals(profile.Id, settings.ActiveProfileId, StringComparison.OrdinalIgnoreCase))
            ?? Profiles[0];
        Activate(active);
    }

    /// <summary>Reloads templates and custom rules after the settings window changed them.</summary>
    public void RefreshRules()
    {
        Fields.LoadRules(
            _ruleAuthoring.LoadTemplates(),
            _ruleAuthoring.LoadCustomRules(),
            null);
    }

    /// <summary>Builds the profile from the current editor fields, or null when none is selected.</summary>
    public Profile? CurrentProfile()
    {
        return _loadedProfile is null ? null : Fields.BuildProfile(_loadedProfile.Id);
    }

    /// <summary>Parses the age threshold in days; null means use the settings default.</summary>
    public int? ParseAgeThresholdDays()
    {
        return Fields.ParseAgeThresholdDays();
    }

    /// <summary>Persists the current profile and returns the saved record.</summary>
    public Profile? SaveCurrent()
    {
        if (_loadedProfile is null)
        {
            Fields.StatusMessage = "No profile selected.";
            return null;
        }

        var saved = Fields.BuildProfile(_loadedProfile.Id);
        _profileHandler.SaveProfile(saved);
        _loadedProfile = saved;
        var index = IndexOf(saved.Id);
        if (index >= 0)
        {
            _isLoading = true;
            try
            {
                Profiles[index] = saved;
                SelectedProfile = saved;
            }
            finally
            {
                _isLoading = false;
            }
        }

        Fields.StatusMessage = $"Saved profile '{saved.Name}'.";
        ActiveProfileChanged?.Invoke(saved);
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
                Profiles[index] = profile;
            }

            SelectedProfile = Profiles.FirstOrDefault(item =>
                string.Equals(item.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
            Fields.UpdateExclusions(profile);
        }
        finally
        {
            _isLoading = false;
        }
    }

    [RelayCommand]
    private void AddRoot()
    {
        var picked = _dialogs.PickFolder();
        if (picked is not null && Fields.AddRootPath(picked))
        {
            SaveRootChange();
        }
    }

    [RelayCommand]
    private void RemoveRoot(RootItemViewModel? root)
    {
        if (root is not null && Fields.Roots.Remove(root))
        {
            Fields.StatusMessage = $"Removed root '{root.Path}' from the profile.";
            SaveRootChange();
        }
    }

    /// <summary>Persists a root change made directly in the sidebar while keeping its status message.</summary>
    private void SaveRootChange()
    {
        var message = Fields.StatusMessage;
        if (SaveCurrent() is not null)
        {
            Fields.StatusMessage = message;
        }
    }

    [RelayCommand]
    private void BrowseArchive()
    {
        var picked = _dialogs.PickFolder(string.IsNullOrWhiteSpace(Fields.ArchiveDirectory) ? null : Fields.ArchiveDirectory);
        if (picked is not null)
        {
            Fields.ArchiveDirectory = picked;
        }
    }

    [RelayCommand]
    private void EditProfile()
    {
        if (_loadedProfile is null)
        {
            Fields.StatusMessage = "No profile selected.";
            return;
        }

        _dialogs.ShowProfileEditor(this);
    }

    [RelayCommand]
    private void SaveProfile()
    {
        if (SaveCurrent() is not null)
        {
            CloseRequested?.Invoke();
        }
    }

    [RelayCommand]
    private void NewProfile()
    {
        PersistLoaded();
        var profile = ProfileHandler.CreateProfile("New profile");
        _profileHandler.SaveProfile(profile);
        Profiles.Add(profile);
        Activate(profile);
        Fields.StatusMessage = "Created a new profile. Add roots and templates, then save.";
    }

    [RelayCommand]
    private void DeleteProfile()
    {
        var target = SelectedProfile;
        if (target is null)
        {
            return;
        }

        if (!_dialogs.Confirm("Delete profile", $"Delete profile '{target.Name}'? This cannot be undone."))
        {
            return;
        }

        _profileHandler.DeleteProfile(target.Id);
        _isLoading = true;
        Profiles.Remove(target);
        _isLoading = false;
        _loadedProfile = null;
        if (Profiles.Count == 0)
        {
            var fallback = ProfileHandler.CreateProfile("Default");
            _profileHandler.SaveProfile(fallback);
            Profiles.Add(fallback);
        }

        Activate(Profiles[0]);
        Fields.StatusMessage = $"Deleted profile '{target.Name}'.";
    }

    private void Activate(Profile profile)
    {
        LoadProfileFields(profile);
        _isLoading = true;
        try
        {
            SelectedProfile = profile;
        }
        finally
        {
            _isLoading = false;
        }

        ActiveProfileChanged?.Invoke(profile);
    }

    private void PersistLoaded()
    {
        if (_loadedProfile is null)
        {
            return;
        }

        var saved = Fields.BuildProfile(_loadedProfile.Id);
        _profileHandler.SaveProfile(saved);
        var previousId = _loadedProfile.Id;
        _loadedProfile = saved;
        var index = IndexOf(previousId);
        if (index >= 0)
        {
            _isLoading = true;
            try
            {
                Profiles[index] = saved;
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
        _profileHandler.SaveProfile(defaults);
        return [defaults];
    }

    private void LoadProfileFields(Profile profile)
    {
        _loadedProfile = profile;
        Fields.LoadProfile(profile);
    }

    private int IndexOf(string profileId)
    {
        for (var i = 0; i < Profiles.Count; i++)
        {
            if (string.Equals(Profiles[i].Id, profileId, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}
