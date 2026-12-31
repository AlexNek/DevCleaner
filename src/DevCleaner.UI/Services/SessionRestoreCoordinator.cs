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
    public void RefreshSettings()
    {
        settingsViewModel.Load(_settings);
        dialogs.ShowSettings(settingsViewModel);
        _settings = settingsHandler.Load();
        profileEditor.RefreshRules();
        findings.RefreshStale();
        Save();
        progress.StatusText = "Settings reloaded.";
    }

    /// <summary>Resets the saved session for a fresh scan of this profile and starts a new generation.</summary>
    public void BeginSessionFor(Profile profile)
    {
        sessionHandler.Delete(profile.Id);
        _sessionProfileId = profile.Id;
        _sessionRestored = false;
        _sessionGeneration++;
    }

    /// <summary>Records the scan duration carried into the next session save.</summary>
    public void RecordElapsed(TimeSpan elapsed) => _sessionElapsed = elapsed;

    /// <summary>Persists the current findings and warnings for the profile the session belongs to.</summary>
    public void Save()
    {
        var profile = profileEditor.SelectedProfile;
        if (profile is null || !string.Equals(_sessionProfileId, profile.Id, StringComparison.OrdinalIgnoreCase)) return;

        sessionHandler.Save(
            profile.Id,
            findings.GetFindings(),
            warnings.RootWarnings.ToList(),
            warnings.ScanWarnings.ToList(),
            _sessionElapsed,
            _cleanup.PausedForLater);
    }

    /// <summary>Loads and applies the saved discovery session for a profile; false when none exists.</summary>
    public bool RestoreSession(Profile? profile)
    {
        _sessionRestored = false;
        _sessionElapsed = TimeSpan.Zero;
        if (profile is null) return false;
        _sessionProfileId = profile.Id;
        return ApplyRestoredSession(sessionHandler.Load(profile.Id));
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

        history.Refresh();
    }

    /// <summary>Loads the selected profile's session off the UI thread and applies it while the generation still matches.</summary>
    public async Task RestoreStartupSessionAsync()
    {
        var profile = profileEditor.SelectedProfile;
        if (profile is null || string.Equals(_sessionProfileId, profile.Id, StringComparison.OrdinalIgnoreCase)) return;

        _sessionRestored = false;
        _sessionElapsed = TimeSpan.Zero;
        _sessionProfileId = profile.Id;
        var generation = _sessionGeneration;
        var restored = await Task.Run(() => sessionHandler.Load(profile.Id)).ConfigureAwait(true);
        if (generation != _sessionGeneration) return;

        ApplyRestoredSession(restored);
    }

    /// <summary>Shows the default ready-to-scan prompt when no discovery session was restored.</summary>
    public void ApplyInitialStatus()
    {
        if (!_sessionRestored) progress.StatusText = "Configure roots and templates, then run Scan.";
    }

    /// <summary>Persists the charts/table view choice when it differs from the stored setting.</summary>
    public void PersistShowFindingsCharts(bool show)
    {
        _settings = _settings with { ShowFindingsCharts = show };
        settingsHandler.Save(_settings);
    }

    /// <summary>Persists a changed active profile and bumps the session generation; false when nothing changed.</summary>
    public bool SwitchActiveProfile(Profile? profile)
    {
        if (profile is null || string.Equals(_settings.ActiveProfileId, profile.Id, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        _settings = _settings with { ActiveProfileId = profile.Id };
        settingsHandler.Save(_settings);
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
