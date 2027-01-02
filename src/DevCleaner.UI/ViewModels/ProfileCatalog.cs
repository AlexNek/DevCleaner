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
    /// The selection the user last asked for, whether or not its transition has run yet. A transition that is
    /// still queued behind another one checks this against its own profile and stands down when they differ.
    /// </summary>
    private Profile? _pendingTransition;

    /// <summary>The transition queued last; the next one waits for it, so at most one profile switch runs at a time.</summary>
    private Task _transitions = Task.CompletedTask;

    /// <summary>
    /// Bumped by every selection the user asks for. A command that picks a profile of its own after an await
    /// compares this against the value it started with, so a profile the user picked while the command was still
    /// working stays the winner instead of being pulled back by that command's default (pass 17).
    /// </summary>
    private int _selectionRequests;

    /// <summary>
    /// Catalog steps that are running and still have another profile's fields to load. The values on screen belong
    /// to the profile they are leaving until they finish, so the edit dialog must not open on top of them (pass 17).
    /// </summary>
    private int _fieldSwitchesInFlight;

    /// <summary>True while a running switch or command has yet to load the selected profile's fields.</summary>
    public bool IsSwitchingProfile => _fieldSwitchesInFlight > 0;

    /// <summary>
    /// Set by the save that ran last when the user edited the fields while its write was in flight: the record that
    /// reached the store is older than the screen, so a dialog that saves and closes has to stay open (pass 17).
    /// </summary>
    public bool LastWriteWasSuperseded { get; private set; }

    /// <summary>
    /// The in-flight work the last selection change or catalog command started (persist the outgoing profile, load
    /// the new fields, then await what the raise set in motion); <see cref="Task.CompletedTask"/> when nothing is
    /// running.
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
    public Task<Profile?> SaveCurrentAsync()
    {
        var queued = QueueOperation(SaveCurrentCoreAsync);
        PendingProfileSync = queued;
        return queued;
    }

    private async Task<Profile?> SaveCurrentCoreAsync()
    {
        if (_loadedProfile is null)
        {
            owner.Fields.StatusMessage = "No profile selected.";
            return null;
        }

        var saved = owner.Fields.BuildProfile(_loadedProfile.Id);
        var stamp = owner.Fields.ValueStamp();
        await profileHandler.SaveProfileAsync(saved).ConfigureAwait(true);
        // The dialog keeps taking input while that write runs, so the user can have edited after this snapshot was
        // taken. The record on disk is then older than the screen, and whoever asked to close on a finished save
        // must not treat it as final.
        LastWriteWasSuperseded = !string.Equals(stamp, owner.Fields.ValueStamp(), StringComparison.Ordinal);
        _loadedProfile = saved;
        var index = IndexOf(saved.Id);
        if (index >= 0)
        {
            _isLoading = true;
            try
            {
                owner.Profiles[index] = saved;
                // Only sync the ComboBox to the fresh record while it is still showing this profile; a newer
                // selection the user has already made must not be pulled back by an older save landing after it.
                if (_pendingTransition is null
                    || string.Equals(_pendingTransition.Id, saved.Id, StringComparison.OrdinalIgnoreCase))
                {
                    owner.SelectedProfile = saved;
                }
            }
            finally
            {
                _isLoading = false;
            }
        }

        owner.Fields.StatusMessage = LastWriteWasSuperseded
            ? $"Saved profile '{saved.Name}'; what you changed while it saved is not saved yet."
            : $"Saved profile '{saved.Name}'.";
        owner.RaiseActiveProfileChanged(saved);
        await AwaitRaisedProfileSyncAsync().ConfigureAwait(true);
        return saved;
    }

    /// <summary>
    /// Queues a sidebar root mutation and its persistence together so a switch that starts between the two
    /// cannot reload <see cref="ProfileFieldsViewModel"/> onto a different profile before the write lands and
    /// silently drop the change. The mutation runs only if the profile captured at click time is still the
    /// loaded one when the queued body reaches the head of the chain.
    /// </summary>
    public Task MutateRootsAndSaveAsync(string profileId, Func<(bool Changed, string? Message)> mutate)
    {
        var queued = QueueOperation(() => MutateRootsAndSaveCoreAsync(profileId, mutate));
        PendingProfileSync = queued;
        return queued;
    }

    private async Task MutateRootsAndSaveCoreAsync(string profileId, Func<(bool Changed, string? Message)> mutate)
    {
        if (_loadedProfile is null
            || !string.Equals(_loadedProfile.Id, profileId, StringComparison.OrdinalIgnoreCase))
        {
            owner.Fields.StatusMessage = "The selected profile changed before the update could be saved.";
            return;
        }

        var (changed, message) = mutate();
        if (!changed) return;
        if (message is not null) owner.Fields.StatusMessage = message;

        var preservedMessage = owner.Fields.StatusMessage;
        if (await SaveCurrentCoreAsync().ConfigureAwait(true) is not null)
        {
            owner.Fields.StatusMessage = preservedMessage;
        }
    }

    /// <summary>Adopts a profile persisted by another workflow (for example an added exclusion).</summary>
    public void ApplyExternalProfile(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        // Ordered with the catalog's own writes. The switch or save that captured this profile before the decision
        // was made writes on a pool thread, and its older snapshot would otherwise be the last write the profile
        // file sees — the decision surviving only in the exclusion text while the row, the loaded record and the
        // store lost it (refactors/05 review pass 17).
        var selectionRequests = _selectionRequests;
        PendingProfileSync = QueueOperation(() => ApplyExternalProfileCoreAsync(profile, selectionRequests));
    }

    private async Task ApplyExternalProfileCoreAsync(Profile external, int selectionRequests)
    {
        // The exclusions come from the decision, everything else from the record that is current by then: a catalog
        // write that ran while this adoption waited may have landed newer values for the same profile.
        var latest = owner.Profiles.FirstOrDefault(item =>
                string.Equals(item.Id, external.Id, StringComparison.OrdinalIgnoreCase))
            ?? external;
        var merged = ReferenceEquals(latest, external) ? latest : latest with { Exclusions = external.Exclusions };

        // The fields and the selection belong to this profile only while nothing has moved on to another one.
        var isLoaded = string.Equals(_loadedProfile?.Id, merged.Id, StringComparison.OrdinalIgnoreCase);
        if (isLoaded)
        {
            _loadedProfile = merged;
        }

        var index = IndexOf(merged.Id);
        _isLoading = true;
        try
        {
            if (index >= 0)
            {
                owner.Profiles[index] = merged;
            }

            if (isLoaded && selectionRequests == _selectionRequests)
            {
                _pendingTransition = merged;
                owner.SelectedProfile = owner.Profiles.FirstOrDefault(item => ReferenceEquals(item, merged));
                owner.Fields.UpdateExclusions(merged);
            }
        }
        finally
        {
            _isLoading = false;
        }

        await profileHandler.SaveProfileAsync(merged).ConfigureAwait(true);
    }

    /// <summary>Handles a user-driven selection change: persist the previous profile and load the new fields.</summary>
    public void HandleSelectedProfileChanged(Profile? value)
    {
        if (_isLoading || value is null) return;

        // The pending request counts as the current profile here: selecting the profile a queued transition is
        // already heading to must not queue a second one, and selecting it back again must be recorded as the
        // newest request so the queued one stands down.
        if ((_pendingTransition ?? _loadedProfile) is { } current && string.Equals(current.Id, value.Id, StringComparison.OrdinalIgnoreCase)) return;

        _pendingTransition = value;
        _selectionRequests++;
        PendingProfileSync = QueueTransition(value);
    }

    public Task NewProfileAsync()
    {
        // Counted at the click, not when the step reaches the head of the chain: a profile the user picks while
        // this command still waits behind it is newer than the one the command will create.
        var selectionRequests = _selectionRequests;
        var queued = QueueOperation(() => WithFieldSwitchPendingAsync(() => NewProfileCoreAsync(selectionRequests)));
        PendingProfileSync = queued;
        return queued;
    }

    private async Task NewProfileCoreAsync(int selectionRequests)
    {
        await PersistLoadedAsync().ConfigureAwait(true);
        var profile = ProfileHandler.CreateProfile("New profile");
        await profileHandler.SaveProfileAsync(profile).ConfigureAwait(true);
        owner.Profiles.Add(profile);
        Activate(CommandSelection(profile, selectionRequests));
        owner.Fields.StatusMessage = "Created a new profile. Add roots and templates, then save.";
        await AwaitRaisedProfileSyncAsync().ConfigureAwait(true);
    }

    public Task DeleteProfileAsync()
    {
        // The target and the confirmation are taken at request time, as before: the dialog runs a nested message
        // frame, so asking inside the queued core would prompt after later commands had already moved the selection.
        var target = owner.SelectedProfile;
        if (target is null) return Task.CompletedTask;

        if (!dialogs.Confirm("Delete profile", $"Delete profile '{target.Name}'? This cannot be undone."))
        {
            return Task.CompletedTask;
        }

        var selectionRequests = _selectionRequests;
        var queued = QueueOperation(() => WithFieldSwitchPendingAsync(() => DeleteProfileCoreAsync(target, selectionRequests)));
        PendingProfileSync = queued;
        return queued;
    }

    private async Task DeleteProfileCoreAsync(Profile target, int selectionRequests)
    {
        // Suspending before the first await closes the window between the drain below and the selection move: a
        // snapshot raised in that window (the mutation flush inside VoidAsync, or an edit during the file delete)
        // would otherwise re-queue the deleted profile's session behind the drain and resurrect its file.
        using var suspension = sessionSaveQueue.Suspend(target.Id);
        await sessionSaveQueue.VoidAsync(target.Id).ConfigureAwait(true);
        await profileHandler.DeleteProfileAsync(target.Id).ConfigureAwait(true);
        _isLoading = true;
        try
        {
            // Removed by id: a command queued ahead of this one may have replaced the entry, so the object
            // captured at request time is not necessarily the row still on screen.
            for (var i = owner.Profiles.Count - 1; i >= 0; i--)
            {
                if (string.Equals(owner.Profiles[i].Id, target.Id, StringComparison.OrdinalIgnoreCase))
                {
                    owner.Profiles.RemoveAt(i);
                }
            }
        }
        finally
        {
            _isLoading = false;
        }

        _loadedProfile = null;
        if (owner.Profiles.Count == 0)
        {
            var fallback = ProfileHandler.CreateProfile("Default");
            await profileHandler.SaveProfileAsync(fallback).ConfigureAwait(true);
            owner.Profiles.Add(fallback);
        }

        Activate(CommandSelection(owner.Profiles[0], selectionRequests));
        owner.Fields.StatusMessage = $"Deleted profile '{target.Name}'.";
        await AwaitRaisedProfileSyncAsync().ConfigureAwait(true);
    }

    private void Activate(Profile profile)
    {
        _pendingTransition = profile;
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

    /// <summary>
    /// Queues a profile switch behind the one already running. Two rapid selections used to start two switches at
    /// once: each persisted the fields as the profile it thought was outgoing, and the first one to come back loaded
    /// its own profile over the editor and reported it as the active one, leaving the selection, the fields and the
    /// persisted active profile disagreeing.
    /// </summary>
    private Task QueueTransition(Profile requested)
    {
        var queued = WithFieldSwitchPendingAsync(() => RunTransitionAsync(requested, _transitions));
        _transitions = queued;
        return queued;
    }

    /// <summary>
    /// Marks the span in which the wrapped step still has another profile's fields to load: from the moment it is
    /// asked for, so a switch waiting behind the chain covers the editor too, until its fields have landed.
    /// </summary>
    private async Task WithFieldSwitchPendingAsync(Func<Task> step)
    {
        _fieldSwitchesInFlight++;
        try
        {
            await step().ConfigureAwait(true);
        }
        finally
        {
            _fieldSwitchesInFlight--;
        }
    }

    /// <summary>
    /// The profile a command activates: the one the user picked while the command was still working when that
    /// profile is still listed, and the command's own default otherwise. Without it, a create or delete that
    /// finished after the user had moved on pulled the selection back to its own profile and reloaded the fields
    /// the user was already looking at elsewhere (refactors/05 review pass 17).
    /// </summary>
    private Profile CommandSelection(Profile fallback, int selectionRequestsAtStart)
    {
        if (selectionRequestsAtStart == _selectionRequests) return fallback;
        return _pendingTransition is { } requested && IndexOf(requested.Id) >= 0 ? requested : fallback;
    }

    /// <summary>
    /// Queues a catalog command (create, save, delete) behind the transitions and commands already running, so an
    /// older save cannot flip the loaded profile or a list entry after a newer switch activated another one.
    /// </summary>
    private Task QueueOperation(Func<Task> operation)
    {
        var queued = RunQueuedAsync(operation, _transitions);
        _transitions = queued;
        return queued;
    }

    private Task<TResult> QueueOperation<TResult>(Func<Task<TResult>> operation)
    {
        var queued = RunQueuedAsync(operation, _transitions);
        _transitions = queued;
        return queued;
    }

    private static async Task RunQueuedAsync(Func<Task> operation, Task previous)
    {
        await AwaitPreviousAsync(previous).ConfigureAwait(true);
        await operation().ConfigureAwait(true);
    }

    private static async Task<TResult> RunQueuedAsync<TResult>(Func<Task<TResult>> operation, Task previous)
    {
        await AwaitPreviousAsync(previous).ConfigureAwait(true);
        return await operation().ConfigureAwait(true);
    }

    /// <summary>Waits for the operation queued before this one; a fault there must not strand this one.</summary>
    private static async Task AwaitPreviousAsync(Task previous)
    {
        if (previous.IsCompleted) return;
        try
        {
            await previous.ConfigureAwait(true);
        }
        catch
        {
            // An operation that faulted must not strand the ones queued behind it: the store still has to be
            // written for whichever profile the user settles on.
        }
    }

    /// <summary>
    /// One profile switch, started on the UI thread and resumed on it. It waits for the switch queued before it so
    /// the two never persist over each other, and stands down if the user has since asked for another profile.
    /// </summary>
    private async Task RunTransitionAsync(Profile requested, Task previous)
    {
        await AwaitPreviousAsync(previous).ConfigureAwait(true);

        if (!string.Equals(_pendingTransition?.Id, requested.Id, StringComparison.OrdinalIgnoreCase)) return;

        await PersistLoadedAsync().ConfigureAwait(true);
        // Checked again after the write: the user may have moved on while it ran, and applying a switch they have
        // already undone is what puts the editor and the persisted selection out of step.
        if (!string.Equals(_pendingTransition?.Id, requested.Id, StringComparison.OrdinalIgnoreCase)) return;

        // The persist above (or a command that ran while this switch waited) may have replaced the captured entry
        // with a newer record of the same id, so the selection is resolved against the latest record; when that
        // record is already the loaded one, its fields stay as they are instead of being reloaded from the capture.
        var latest = string.Equals(_loadedProfile?.Id, requested.Id, StringComparison.OrdinalIgnoreCase)
            ? _loadedProfile!
            : owner.Profiles.FirstOrDefault(profile =>
                string.Equals(profile.Id, requested.Id, StringComparison.OrdinalIgnoreCase)) ?? requested;
        if (!ReferenceEquals(latest, _loadedProfile))
        {
            LoadProfileFields(latest);
        }

        // A save that finished between the click and this point may have replaced the row the ComboBox was
        // showing with a fresh record; re-point the selection at the resolved profile so the visible row and
        // the loaded fields agree, inside the loading guard so no second transition is queued for the same target.
        if (!ReferenceEquals(owner.SelectedProfile, latest))
        {
            _isLoading = true;
            try
            {
                owner.SelectedProfile = latest;
            }
            finally
            {
                _isLoading = false;
            }
        }

        owner.RaiseActiveProfileChanged(latest);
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
