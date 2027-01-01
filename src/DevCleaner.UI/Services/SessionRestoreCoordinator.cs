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

    public UserSettings Settings => _settings;

    public int AgeThresholdDays => _settings.AgeThresholdDays;

    public bool ShowFindingsCharts => _settings.ShowFindingsCharts;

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
        _settings = await settingsHandler.LoadAsync().ConfigureAwait(true);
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
        // Updated against the stored record rather than this coordinator's own copy, so a settings save that
        // landed after the copy was taken is not written back out.
        _settings = await settingsHandler.UpdateAsync(latest => latest with { ShowFindingsCharts = show }).ConfigureAwait(true);
    }

    /// <summary>Persists a changed active profile off the calling thread and bumps the session generation; false when nothing changed.</summary>
    public async Task<bool> SwitchActiveProfileAsync(Profile? profile)
    {
        if (profile is null || string.Equals(_settings.ActiveProfileId, profile.Id, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        _settings = await settingsHandler.UpdateAsync(latest => latest with { ActiveProfileId = profile.Id }).ConfigureAwait(true);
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
