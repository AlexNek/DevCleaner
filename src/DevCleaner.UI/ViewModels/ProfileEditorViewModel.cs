using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Profile selection and commands: the bound surface of the profile editor. Catalog loading, selection
/// bookkeeping and ProfileHandler persistence live in <see cref="ProfileCatalog"/>, the root/archive
/// sidebar edits in <see cref="ProfileRootOps"/>, and the editable fields in <see cref="Fields"/>.
/// </summary>
public sealed partial class ProfileEditorViewModel : ObservableObject
{
    private readonly IDialogService _dialogs;
    private readonly ProfileCatalog _catalog;
    private readonly ProfileRootOps _rootOps;

    public ProfileEditorViewModel(ProfileHandler profileHandler, RuleAuthoringHandler ruleAuthoring, IDialogService dialogs)
    {
        _dialogs = dialogs;
        _catalog = new ProfileCatalog(this, profileHandler, ruleAuthoring, dialogs);
        _rootOps = new ProfileRootOps(this, dialogs);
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

    partial void OnSelectedProfileChanged(Profile? value) => _catalog.HandleSelectedProfileChanged(value);

    /// <summary>Loads templates, rules and profiles and selects the last active profile.</summary>
    public void Initialize(UserSettings settings) => _catalog.Initialize(settings);

    /// <summary>Applies preloaded templates, rules and profiles and selects the last active profile.</summary>
    public void Initialize(
        UserSettings settings,
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyList<CustomRule> customRules,
        IReadOnlyList<Profile> profiles) => _catalog.Initialize(settings, templates, customRules, profiles);

    /// <summary>Reloads templates and custom rules after the settings window changed them.</summary>
    public void RefreshRules() => _catalog.RefreshRules();

    /// <summary>Builds the profile from the current editor fields, or null when none is selected.</summary>
    public Profile? CurrentProfile() => _catalog.CurrentProfile();

    /// <summary>Parses the age threshold in days; null means use the settings default.</summary>
    public int? ParseAgeThresholdDays() => Fields.ParseAgeThresholdDays();

    /// <summary>Persists the current profile and returns the saved record.</summary>
    public Profile? SaveCurrent() => _catalog.SaveCurrent();

    /// <summary>Adopts a profile persisted by another workflow (for example an added exclusion).</summary>
    public void ApplyExternalProfile(Profile profile) => _catalog.ApplyExternalProfile(profile);

    internal void RaiseActiveProfileChanged(Profile? profile) => ActiveProfileChanged?.Invoke(profile);

    [RelayCommand]
    private void AddRoot() => _rootOps.AddRoot();

    [RelayCommand]
    private void RemoveRoot(RootItemViewModel? root) => _rootOps.RemoveRoot(root);

    [RelayCommand]
    private void BrowseArchive() => _rootOps.BrowseArchive();

    [RelayCommand]
    private void EditProfile()
    {
        if (!_catalog.HasLoadedProfile)
        {
            Fields.StatusMessage = "No profile selected.";
            return;
        }

        _dialogs.ShowProfileEditor(this);
    }

    [RelayCommand]
    private void SaveProfile()
    {
        if (_catalog.SaveCurrent() is not null)
        {
            CloseRequested?.Invoke();
        }
    }

    [RelayCommand]
    private void NewProfile() => _catalog.NewProfile();

    [RelayCommand]
    private void DeleteProfile() => _catalog.DeleteProfile();
}
