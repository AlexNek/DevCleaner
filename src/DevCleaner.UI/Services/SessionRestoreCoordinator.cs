using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.ViewModels;

namespace DevCleaner.UI.Services;

/// <summary>
/// The single owner of the settings record and the discovery-session bookkeeping (session profile, elapsed,
/// restored flag, restore suppression and session generation). Reloads settings after the settings dialog,
/// persists/restores the saved session, applies the startup snapshot, and carries the profile-change and
/// chart-preference persistence the sync coordinator drives.
/// </summary>
public sealed class SessionRestoreCoordinator(
    SettingsHandler settingsHandler,
    ScanSessionHandler sessionHandler,
    ISessionSaveQueue sessionSaveQueue,
    ProfileEditorViewModel profileEditor,
    FindingsViewModel findings,
    ScanWarningsViewModel warnings,
    HistoryViewModel history,
    OperationProgressViewModel progress,
    SettingsViewModel settingsViewModel,
    IDialogService dialogs)
{
    private UserSettings _settings = new();
    private string? _sessionProfileId;
    private TimeSpan _sessionElapsed;
    private bool _sessionRestored;
    private bool _suppressSessionRestore;
    private int _sessionGeneration;
    private CleanupRunCoordinator _cleanup = null!;
    private IMainRunContext _context = null!;

    // The value the user last asked for, independently of what the settings file has taken. A save can be pending,
    // or a write can be refused and leave the persisted record where it was; comparing the UI's next change against
    // the persisted field would then read as "nothing to do" and drop the newer selection or let a stale restore
    // overwrite the current profile. These fields carry the intent the writers actually honour.
    private bool _latestRequestedShowFindingsCharts;
    private string? _latestRequestedActiveProfileId;

    public UserSettings Settings => _settings;

    /// <summary>
    /// The settings writes the last settings dialog started and that have not reached the store yet. The dialog
    /// closes without waiting for them, so the close sequence has to (refactors/05 review pass 17).
    /// </summary>
    public Task PendingSettingsPersistence => settingsViewModel.PendingPersistence;

    public int AgeThresholdDays => _settings.AgeThresholdDays;

    public bool ShowFindingsCharts => _settings.ShowFindingsCharts;

    /// <summary>The chart visibility the user last asked for, regardless of whether that save has landed yet.</summary>
    public bool LatestRequestedShowFindingsCharts => _latestRequestedShowFindingsCharts;

    /// <summary>The active profile the user last asked for, regardless of whether that save has landed yet.</summary>
    public string? LatestRequestedActiveProfileId => _latestRequestedActiveProfileId;

    /// <summary>Binds the cleanup coordinator (for the paused-for-later hand-off) and the view-model context.</summary>
    public void Attach(CleanupRunCoordinator cleanup, IMainRunContext context)
    {
        _cleanup = cleanup;
        _context = context;
    }

    /// <summary>Reloads settings from disk after the settings window closes, refreshing rules and findings.</summary>
    public async Task RefreshSettingsAsync()
    {
        await settingsViewModel.LoadAsync(_settings).ConfigureAwait(true);
        dialogs.ShowSettings(settingsViewModel);
        // The dialog lets a tab's write keep running after it closes, and the read below would otherwise be the
        // record as it looked before that write: the user's change would vanish from the app until the next start.
        await settingsViewModel.PendingPersistence.ConfigureAwait(true);
        _settings = await settingsHandler.LoadAsync().ConfigureAwait(true);
        _latestRequestedShowFindingsCharts = _settings.ShowFindingsCharts;
        _latestRequestedActiveProfileId = _settings.ActiveProfileId;
        await profileEditor.RefreshRulesAsync().ConfigureAwait(true);
        findings.RefreshStale();
        Save();
        progress.StatusText = "Settings reloaded.";
    }

    /// <summary>Resets the saved session for a fresh scan of this profile and starts a new generation.</summary>
    public async Task BeginSessionForAsync(Profile profile)
    {
        // A snapshot queued by an earlier decision must not land after the delete and re-show the previous run.
        await sessionSaveQueue.VoidAsync(profile.Id).ConfigureAwait(true);
        await sessionHandler.DeleteAsync(profile.Id).ConfigureAwait(true);
        _sessionProfileId = profile.Id;
        _sessionRestored = false;
        _sessionGeneration++;
    }

    /// <summary>Records the scan duration carried into the next session save.</summary>
    public void RecordElapsed(TimeSpan elapsed) => _sessionElapsed = elapsed;

    /// <summary>Hands the current findings and warnings to the save queue for the profile the session belongs to.</summary>
    public void Save()
    {
        var profile = profileEditor.SelectedProfile;
        if (profile is null || !string.Equals(_sessionProfileId, profile.Id, StringComparison.OrdinalIgnoreCase)) return;

        sessionSaveQueue.Schedule(
            profile.Id,
            new SessionSnapshot(
                findings.GetFindings(),
                warnings.RootWarnings.ToList(),
                warnings.ScanWarnings.ToList(),
                _sessionElapsed,
                _cleanup.PausedForLater));
    }

    /// <summary>Awaits the queue so every scheduled session write has reached the store before the window closes.</summary>
    public Task FlushSessionSaveAsync() => sessionSaveQueue.FlushAsync();

    /// <summary>
    /// Loads and applies the saved discovery session for a profile on the calling thread. Used only by the
    /// retained synchronous startup pair (<see cref="StartupCoordinator.Initialize"/>), which cannot await.
    /// </summary>
    public bool RestoreSessionForStartup(Profile? profile)
    {
        _sessionRestored = false;
        _sessionElapsed = TimeSpan.Zero;
        if (profile is null) return false;
        _sessionProfileId = profile.Id;
        return ApplyRestoredSession(sessionHandler.Load(profile.Id));
    }

    /// <summary>Loads and applies the saved session off the calling thread; false when none exists or a newer run started.</summary>
    public async Task<bool> RestoreSessionAsync(Profile? profile)
    {
        _sessionRestored = false;
        _sessionElapsed = TimeSpan.Zero;
        if (profile is null) return false;
        var generation = _sessionGeneration;
        var restored = await sessionHandler.LoadAsync(profile.Id).ConfigureAwait(true);
        if (generation != _sessionGeneration) return false;

        // The session owner advances only together with the findings it names. The picker has already moved
        // SelectedProfile, so naming this profile while its load is still in flight would let a decision made on a
        // still-visible finding of the previous profile pass Save()'s guard and queue that finding under this id.
        _sessionProfileId = profile.Id;
        return ApplyRestoredSession(restored);
    }

    private bool ApplyRestoredSession(RestoredScanSession? restored)
    {
        if (restored is null)
        {
            _cleanup.ClearPausedForLater();
            findings.SetFindings([]);
            warnings.Clear();
            return false;
        }

        findings.SetFindings(restored.Result.Findings);
        _cleanup.ReportRestoredPaused(restored.CleanupPausedForLater && findings.ActionableCount > 0);
        _context.RaiseCleanupCommandTextChanged();
        warnings.Populate(restored.Result);
        _sessionElapsed = restored.Result.Elapsed;
        progress.StatusText = BuildRestoredStatus(restored);
        _sessionRestored = true;
        return true;
    }

    private string BuildRestoredStatus(RestoredScanSession restored)
    {
        var eligible = restored.Result.Findings.Count(finding => finding.IsEligibleForBulkSelection);
        var took = restored.Result.Elapsed > TimeSpan.Zero
            ? $" (scan took {DisplayFormat.Duration(restored.Result.Elapsed)})"
            : string.Empty;
        return _cleanup.PausedForLater
            ? $"Restored paused cleanup from {restored.SavedUtc.ToLocalTime():g}{took}: "
                + $"{findings.ActionableCount} findings are still marked. Choose Resume cleanup to continue the remaining items, or Scan to refresh."
            : $"Restored discovery session from {restored.SavedUtc.ToLocalTime():g}{took}: "
                + $"{restored.Result.Findings.Count} findings, {eligible} eligible. Run Scan to refresh.";
    }

    /// <summary>Applies the loaded startup snapshot and selects the last active profile without restoring its session.</summary>
    public void ApplyStartupSnapshot(StartupSnapshot snapshot)
    {
        _settings = snapshot.Settings;
        _latestRequestedShowFindingsCharts = snapshot.Settings.ShowFindingsCharts;
        _latestRequestedActiveProfileId = snapshot.Settings.ActiveProfileId;
        findings.ShowCharts = snapshot.Settings.ShowFindingsCharts;
        _suppressSessionRestore = true;
        try
        {
            profileEditor.Initialize(_settings, snapshot.Templates, snapshot.CustomRules, snapshot.Profiles);
        }
        finally
        {
            _suppressSessionRestore = false;
        }
    }

    /// <summary>Loads the history list on the calling thread; used only by the retained synchronous startup pair.</summary>
    public void RefreshHistoryForStartup() => history.RefreshForStartup();

    /// <summary>Loads the history list off the calling thread.</summary>
    public Task RefreshHistoryAsync() => history.RefreshAsync();

    /// <summary>Loads the selected profile's session off the UI thread and applies it while the generation still matches.</summary>
    public async Task RestoreStartupSessionAsync()
    {
        var profile = profileEditor.SelectedProfile;
        if (profile is null || string.Equals(_sessionProfileId, profile.Id, StringComparison.OrdinalIgnoreCase)) return;

        _sessionRestored = false;
        _sessionElapsed = TimeSpan.Zero;
        var generation = _sessionGeneration;
        var restored = await sessionHandler.LoadAsync(profile.Id).ConfigureAwait(true);
        if (generation != _sessionGeneration) return;

        // Advances with the findings it names, for the same reason as RestoreSessionAsync.
        _sessionProfileId = profile.Id;
        ApplyRestoredSession(restored);
    }

    /// <summary>Shows the default ready-to-scan prompt when no discovery session was restored.</summary>
    public void ApplyInitialStatus()
    {
        if (!_sessionRestored) progress.StatusText = "Configure roots and templates, then run Scan.";
    }

    /// <summary>Persists the charts/table view choice off the calling thread when it differs from the stored setting.</summary>
    public async Task PersistShowFindingsChartsAsync(bool show)
    {
        // Record the intent before the await: the caller may flip the choice again while this save is still in
        // flight, and the ProfileSync check must see the newer request rather than the record still on disk.
        _latestRequestedShowFindingsCharts = show;
        // Updated against the stored record rather than this coordinator's own copy, so a settings save that
        // landed after the copy was taken is not written back out.
        _settings = await settingsHandler.UpdateAsync(latest => latest with { ShowFindingsCharts = show }).ConfigureAwait(true);
        // A refused write leaves the store on its previous record; rewind the marker so a later change back to
        // that value is not mistaken for a no-op against a value the file never accepted.
        if (_settings.ShowFindingsCharts != show) _latestRequestedShowFindingsCharts = _settings.ShowFindingsCharts;
    }

    /// <summary>Persists a changed active profile off the calling thread and bumps the session generation; false when nothing changed.</summary>
    public async Task<bool> SwitchActiveProfileAsync(Profile? profile)
    {
        // Compared against the latest request rather than the persisted record: the user picking profile B and
        // then back to profile A while B's save still runs must still be treated as a change (so the pending
        // restore of B is superseded) rather than dropped as "already active".
        if (profile is null || string.Equals(_latestRequestedActiveProfileId, profile.Id, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        _latestRequestedActiveProfileId = profile.Id;
        _settings = await settingsHandler.UpdateAsync(latest => latest with { ActiveProfileId = profile.Id }).ConfigureAwait(true);
        // Rewind if the write never landed so a re-selection of the abandoned profile is not skipped.
        if (!string.Equals(_settings.ActiveProfileId, profile.Id, StringComparison.OrdinalIgnoreCase))
        {
            _latestRequestedActiveProfileId = _settings.ActiveProfileId;
        }
        _sessionGeneration++;
        return true;
    }

    /// <summary>True when an active-profile change should restore a session (not suppressed, different profile).</summary>
    public bool ShouldRestoreFor(Profile profile)
        => !_suppressSessionRestore && !string.Equals(_sessionProfileId, profile.Id, StringComparison.OrdinalIgnoreCase);

    /// <summary>True at startup when the selected profile differs from the one already restored.</summary>
    public bool NeedsRestoreFor(Profile profile)
        => !string.Equals(_sessionProfileId, profile.Id, StringComparison.OrdinalIgnoreCase);
}
