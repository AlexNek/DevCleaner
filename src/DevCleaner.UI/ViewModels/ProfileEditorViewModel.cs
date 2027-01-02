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

    /// <summary>
    /// How many times the modal editor has been opened. A save captured the count when its dialog started, so the
    /// completion can tell whether the dialog it was clicked in is still the current one (pass 17).
    /// </summary>
    private int _editorSessions;

    public ProfileEditorViewModel(
        ProfileHandler profileHandler,
        RuleAuthoringHandler ruleAuthoring,
        IDialogService dialogs,
        ISessionSaveQueue sessionSaveQueue)
    {
        _dialogs = dialogs;
        _catalog = new ProfileCatalog(this, profileHandler, ruleAuthoring, dialogs, sessionSaveQueue);
        _rootOps = new ProfileRootOps(this, dialogs);
        Fields.AgeThresholdChanged += () => AgeThresholdChanged?.Invoke();
    }

    /// <summary>Raised when the selected profile changes or is saved.</summary>
    public event Action<Profile?>? ActiveProfileChanged;

    /// <summary>Raised when the age-threshold text changes so staleness can be re-evaluated.</summary>
    public event Action? AgeThresholdChanged;

    /// <summary>Raised after the dialog save persists the profile so the editor window can close.</summary>
    public event Action? CloseRequested;

    /// <summary>
    /// Set by the profile-sync coordinator: returns the off-thread work its active-profile handler started, so a
    /// profile change raised from the catalog's async chain is folded into <see cref="PendingProfileSync"/>.
    /// </summary>
    internal Func<Task>? PendingProfileSyncObserver { get; set; }

    /// <summary>The in-flight profile load, selection-change or command persistence; completed when idle.</summary>
    public Task PendingProfileSync => _catalog.PendingProfileSync;

    /// <summary>Editable fields of the selected profile.</summary>
    public ProfileFieldsViewModel Fields { get; } = new();

    public ObservableCollection<Profile> Profiles { get; } = [];

    [ObservableProperty]
    private Profile? _selectedProfile;

    partial void OnSelectedProfileChanged(Profile? value) => _catalog.HandleSelectedProfileChanged(value);

    /// <summary>Loads templates, rules and profiles off the UI thread and selects the last active profile.</summary>
    public Task InitializeAsync(UserSettings settings) => _catalog.InitializeAsync(settings);

    /// <summary>Applies preloaded templates, rules and profiles and selects the last active profile.</summary>
    public void Initialize(
        UserSettings settings,
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyList<CustomRule> customRules,
        IReadOnlyList<Profile> profiles) => _catalog.Initialize(settings, templates, customRules, profiles);

    /// <summary>Reloads templates and custom rules off the UI thread after the settings window changed them.</summary>
    public Task RefreshRulesAsync() => _catalog.RefreshRulesAsync();

    /// <summary>Builds the profile from the current editor fields, or null when none is selected.</summary>
    public Profile? CurrentProfile() => _catalog.CurrentProfile();

    /// <summary>Parses the age threshold in days; null means use the settings default.</summary>
    public int? ParseAgeThresholdDays() => Fields.ParseAgeThresholdDays();

    /// <summary>Persists the current profile off the UI thread and returns the saved record.</summary>
    public Task<Profile?> SaveCurrentAsync() => _catalog.SaveCurrentAsync();

    /// <summary>Queues a sidebar root mutation together with the profile save that persists it.</summary>
    internal Task MutateRootsAndSaveAsync(string profileId, Func<(bool Changed, string? Message)> mutate)
        => _catalog.MutateRootsAndSaveAsync(profileId, mutate);

    /// <summary>Adopts a profile persisted by another workflow (for example an added exclusion).</summary>
    public void ApplyExternalProfile(Profile profile) => _catalog.ApplyExternalProfile(profile);

    internal void RaiseActiveProfileChanged(Profile? profile) => ActiveProfileChanged?.Invoke(profile);

    [RelayCommand]
    private async Task AddRootAsync() => await _rootOps.AddRootAsync().ConfigureAwait(true);

    [RelayCommand]
    private async Task RemoveRootAsync(RootItemViewModel? root) => await _rootOps.RemoveRootAsync(root).ConfigureAwait(true);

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

        // A switch still running loads its profile's fields over whatever is on screen, so opening the dialog now
        // would show the outgoing profile and then have the incoming one written under the user's cursor.
        if (_catalog.IsSwitchingProfile)
        {
            Fields.StatusMessage = "Waiting for the profile switch to finish; try again.";
            return;
        }

        _editorSessions++;
        _dialogs.ShowProfileEditor(this);
    }

    [RelayCommand]
    private async Task SaveProfileAsync()
    {
        // The dialog this click came from, and whether the write ended up covering everything on screen. A newer
        // dialog has to be left alone, and a save that the user typed over has to stay open so the unsaved text
        // remains visible instead of disappearing behind a closed window (refactors/05 review pass 17).
        var session = _editorSessions;
        if (await _catalog.SaveCurrentAsync().ConfigureAwait(true) is null) return;
        if (session != _editorSessions || _catalog.LastWriteWasSuperseded) return;
        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private Task NewProfileAsync() => _catalog.NewProfileAsync();

    [RelayCommand]
    private Task DeleteProfileAsync() => _catalog.DeleteProfileAsync();
}
