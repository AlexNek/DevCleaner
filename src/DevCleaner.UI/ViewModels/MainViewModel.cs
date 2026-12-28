using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;
using Microsoft.Extensions.Logging;
using Wpf.Ui.Controls;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Main window orchestration: profile editor, findings, history, scan/cleanup workflows with
/// progress and cancellation, broad-root warnings and opening the settings window.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly SettingsHandler _settingsHandler;
    private readonly ScanWorkflowHandler _scanWorkflow;
    private readonly CleanupHandler _cleanupHandler;
    private readonly HistoryHandler _historyHandler;
    private readonly ProfileHandler _profileHandler;
    private readonly RuleAuthoringHandler _ruleAuthoring;
    private readonly ScanSessionHandler _sessionHandler;
    private readonly IDialogService _dialogs;
    private readonly IShellService _shellService;
    private readonly ILogger<MainViewModel> _logger;
    private readonly SettingsViewModel _settingsViewModel;
    private UserSettings _settings = new();
    private string? _sessionProfileId;
    private TimeSpan _sessionElapsed;
    private bool _sessionRestored;
    private bool _suppressSessionRestore;
    private int _sessionGeneration;
    private Task? _initialization;
    private CancellationTokenSource? _scanCancellation;
    private CancellationTokenSource? _cleanupCancellation;
    private PauseGate? _cleanupPause;
    private TaskCompletionSource<bool>? _cleanupCompletion;
    private bool _cleanupPausedForLater;

    public MainViewModel(
        SettingsHandler settingsHandler,
        ScanWorkflowHandler scanWorkflow,
        CleanupHandler cleanupHandler,
        HistoryHandler historyHandler,
        DecideHandler decideHandler,
        InvestigateHandler investigateHandler,
        ProfileHandler profileHandler,
        RuleAuthoringHandler ruleAuthoring,
        ScanSessionHandler sessionHandler,
        IUpdateService updateService,
        IShellService shellService,
        IDialogService dialogs,
        ILogger<MainViewModel> logger)
    {
        _settingsHandler = settingsHandler;
        _scanWorkflow = scanWorkflow;
        _cleanupHandler = cleanupHandler;
        _historyHandler = historyHandler;
        _profileHandler = profileHandler;
        _ruleAuthoring = ruleAuthoring;
        _sessionHandler = sessionHandler;
        _dialogs = dialogs;
        _shellService = shellService;
        _logger = logger;

        Update = new UpdateInfoBarViewModel(updateService, shellService);
        ProfileEditor = new ProfileEditorViewModel(profileHandler, ruleAuthoring, dialogs);
        var coordinator = new FindingsDecisionCoordinator(
            decideHandler,
            () => ProfileEditor.CurrentProfile(),
            ProfileEditor.ApplyExternalProfile,
            message => Progress.StatusText = message);
        Findings = new FindingsViewModel(
            investigateHandler,
            dialogs,
            (finding, applyDecision) => new InvestigationViewModel(finding, investigateHandler, applyDecision),
            coordinator,
            () => EffectiveAgeThresholdDays);
        History = new HistoryViewModel(historyHandler, dialogs);
        _settingsViewModel = new SettingsViewModel(
            new GeneralSettingsViewModel(settingsHandler, dialogs),
            new TemplateVisibilityViewModel(ruleAuthoring, settingsHandler),
            new TemplateEditorViewModel(ruleAuthoring, dialogs),
            new CustomRuleEditorViewModel(ruleAuthoring, dialogs));

        ProfileEditor.ActiveProfileChanged += OnActiveProfileChanged;
        ProfileEditor.AgeThresholdChanged += () => Findings.RefreshStale();
        Findings.FindingsMutated += SaveSession;
        Findings.ViewPreferenceChanged += OnFindingsViewPreferenceChanged;
        Findings.PropertyChanged += OnFindingsPropertyChanged;
        Progress.StatusText = "Loading settings, profiles and saved session…";
    }

    /// <summary>
    /// Loads settings, profiles, rules, history and the saved discovery session on the calling
    /// thread.
    /// </summary>
    public void Initialize()
    {
        IsViewReady = true;
        ApplyStartupSnapshot(LoadStartupSnapshot());
        var profile = ProfileEditor.SelectedProfile;
        if (profile is not null
            && !string.Equals(_sessionProfileId, profile.Id, StringComparison.OrdinalIgnoreCase))
        {
            RestoreSession(profile);
        }

        ApplyInitialStatus();
    }

    /// <summary>
    /// Loads startup data off the UI thread and applies it afterward so the window is shown
    /// before the saved discovery session is restored.
    /// </summary>
    public Task InitializeAsync()
    {
        return _initialization ??= InitializeCoreAsync();
    }

    public ProfileEditorViewModel ProfileEditor { get; }

    public FindingsViewModel Findings { get; }

    public HistoryViewModel History { get; }

    public UpdateInfoBarViewModel Update { get; }

    public OperationProgressViewModel Progress { get; } = new();

    public ScanWarningsViewModel Warnings { get; } = new();

    /// <summary>
    /// Switches the main tab content from the lightweight loading placeholder to the full
    /// findings/history views once the window is visible and the startup snapshot has loaded.
    /// </summary>
    [ObservableProperty]
    private bool _isViewReady;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(CancelOperationCommand))]
    private bool _isScanning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(CancelOperationCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleCleanupPauseCommand))]
    private bool _isCleaning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PauseCleanupText))]
    [NotifyPropertyChangedFor(nameof(PauseCleanupIcon))]
    private bool _isCleanupPaused;

    public bool IsBusy => IsScanning || IsCleaning;

    public bool IsIdle => !IsBusy;

    public int EffectiveAgeThresholdDays => ProfileEditor.ParseAgeThresholdDays() ?? _settings.AgeThresholdDays;

    /// <summary>Label of the cleanup action, showing how many findings are currently marked for action.</summary>
    public string CleanupCommandText => Findings.ActionableCount > 0
        ? (_cleanupPausedForLater
            ? $"Resume cleanup ({Findings.ActionableCount:N0})…"
            : $"Clean up marked ({Findings.ActionableCount:N0})…")
        : "Clean up marked…";

    /// <summary>Label of the pause action while a cleanup run is active (Pause or Resume).</summary>
    public string PauseCleanupText => IsCleanupPaused ? "Resume" : "Pause";

    /// <summary>Icon of the pause action while a cleanup run is active.</summary>
    public SymbolRegular PauseCleanupIcon => IsCleanupPaused ? SymbolRegular.Play24 : SymbolRegular.Pause24;

    [RelayCommand]
    private async Task ScanAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var profile = ProfileEditor.SaveCurrent();
        if (profile is null)
        {
            Progress.StatusText = "Select or create a profile before scanning.";
            return;
        }

        if (profile.Roots.Count == 0)
        {
            Progress.StatusText = "Add at least one root folder to the profile before scanning.";
            return;
        }

        Warnings.Clear();
        _cleanupPausedForLater = false;
        Findings.SetFindings([]);
        _sessionHandler.Delete(profile.Id);
        _sessionProfileId = profile.Id;
        _sessionRestored = false;
        _sessionGeneration++;
        IsScanning = true;
        Progress.BeginScan();
        _scanCancellation = new CancellationTokenSource();
        var token = _scanCancellation.Token;
        var findingProgress = ProgressFactory.Create<Finding>(finding =>
        {
            if (IsScanning)
            {
                Findings.UpsertFinding(finding);
            }
        });
        var progress = ProgressFactory.Create<ScanProgress>(item =>
        {
            if (IsScanning)
            {
                Progress.ApplyScanProgress(item);
            }
        });
        try
        {
            var result = await Task.Run(
                () => _scanWorkflow.ScanAsync(profile, _settings, findingProgress, progress, token),
                token).ConfigureAwait(true);
            Findings.SetFindings(result.Findings);
            Warnings.Populate(result);
            _sessionElapsed = result.Elapsed;
            SaveSession();
            var eligible = result.Findings.Count(finding => finding.IsEligibleForBulkSelection);
            var duration = DisplayFormat.Duration(result.Elapsed);
            Progress.StatusText = result.WasCancelled
                ? $"Scan cancelled after {duration}: {result.Findings.Count} findings, {eligible} with a Recycle Bin or Archive suggestion."
                : $"Scan complete in {duration}: {result.Findings.Count} findings, {eligible} with a Recycle Bin or Archive suggestion. Review each finding before deciding.";
        }
        catch (OperationCanceledException)
        {
            Progress.StatusText = "Scan cancelled.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Scan failed");
            Progress.StatusText = $"Scan failed: {ex.Message}";
            _dialogs.ShowMessage("Scan failed", ex.Message);
        }
        finally
        {
            Progress.EndScan();
            IsScanning = false;
            _scanCancellation?.Dispose();
            _scanCancellation = null;
        }
    }

    [RelayCommand]
    private async Task CleanupAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var profile = ProfileEditor.SaveCurrent();
        if (profile is null)
        {
            Progress.StatusText = "Select or create a profile before cleaning up.";
            return;
        }

        var findings = Findings.GetFindings();
        var confirmation = _cleanupHandler.BuildConfirmation(profile, _settings, findings);
        if (!confirmation.HasActions)
        {
            Progress.StatusText = "Nothing is marked for cleanup. Mark findings as Move to Archive, Recycle Bin or Delete permanently first.";
            return;
        }

        var decision = _cleanupPausedForLater && !confirmation.RequiresPermanentAcknowledgment
            ? new CleanupConfirmationResult(true, false)
            : _dialogs.ConfirmCleanup(confirmation);
        if (!decision.Confirmed)
        {
            Progress.StatusText = "Cleanup cancelled before any change was made.";
            return;
        }

        var request = new CleanupRequest
        {
            Profile = profile,
            Settings = _settings,
            Findings = findings,
            PermanentDeletionAcknowledged = decision.PermanentAcknowledged,
        };
        IsCleaning = true;
        IsCleanupPaused = false;
        Progress.BeginCleanup(confirmation.ArchiveCount + confirmation.RecycleCount + confirmation.PermanentDeleteCount);
        _cleanupCancellation = new CancellationTokenSource();
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _cleanupCompletion = completion;
        using var pauseGate = new PauseGate();
        _cleanupPause = pauseGate;
        var token = _cleanupCancellation.Token;
        var progress = ProgressFactory.Create<CleanupProgress>(item =>
        {
            if (IsCleaning)
            {
                Progress.ApplyCleanupProgress(item);
            }
        });
        var activity = ProgressFactory.Create<CleanupActivity>(item =>
        {
            if (IsCleaning && !token.IsCancellationRequested)
            {
                Progress.ApplyCleanupActivity(item);
            }
        });
        var gatePaused = ProgressFactory.Create<bool>(_ => OnCleanupGatePaused());
        pauseGate.Paused += () => gatePaused.Report(true);
        try
        {
            var result = await Task.Run(() => _cleanupHandler.Execute(request, progress, token, pauseGate, activity), token).ConfigureAwait(true);
            _cleanupPausedForLater = result.WasPausedForLater;
            Findings.SetFindings(result.Findings);
            History.Refresh();
            SaveSession();
            Progress.StatusText = result.WasPausedForLater
                ? $"Cleanup paused: {result.RecycledCount} recycled, {result.MovedCount} archived, "
                    + $"{result.RemovedCount} permanently deleted, {result.SkippedCount} skipped, {result.FailedCount} failed; "
                    + $"{DisplayFormat.Bytes(result.ProcessedSizeBytes)} processed. Remaining marked findings stay ready for a later run."
                    + (result.RunId is null ? string.Empty : $" Run '{result.RunId}' recorded in local history.")
                : $"Cleanup complete: {result.RecycledCount} recycled, {result.MovedCount} archived, "
                    + $"{result.RemovedCount} permanently deleted, {result.SkippedCount} skipped, {result.FailedCount} failed, "
                    + $"{result.CancelledCount} cancelled; {DisplayFormat.Bytes(result.ProcessedSizeBytes)} processed."
                    + (result.RunId is null ? string.Empty : $" Run '{result.RunId}' recorded in local history.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Cleanup failed");
            Progress.StatusText = $"Cleanup failed: {ex.Message}";
            _dialogs.ShowMessage("Cleanup failed", ex.Message);
        }
        finally
        {
            _cleanupPause = null;
            Progress.EndCleanup();
            IsCleaning = false;
            IsCleanupPaused = false;
            _cleanupCancellation?.Dispose();
            _cleanupCancellation = null;
            if (ReferenceEquals(_cleanupCompletion, completion))
            {
                _cleanupCompletion = null;
            }

            completion.TrySetResult(true);
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancelOperation))]
    private void CancelOperation()
    {
        _scanCancellation?.Cancel();
        if (_cleanupPause is not null)
        {
            _cleanupPause.Resume();
            _cleanupPause = null;
            IsCleanupPaused = false;
        }

        _cleanupCancellation?.Cancel();
        Progress.StatusText = "Cancellation requested; finishing the current item…";
    }

    [RelayCommand(CanExecute = nameof(CanToggleCleanupPause))]
    private void ToggleCleanupPause()
    {
        if (_cleanupPause is null || _cleanupPause.IsStopRequested)
        {
            return;
        }

        if (IsCleanupPaused)
        {
            _cleanupPause.Resume();
            IsCleanupPaused = false;
            Progress.MarkCleanupResumed();
        }
        else
        {
            _cleanupPause.Pause();
            IsCleanupPaused = true;
            Progress.MarkCleanupPausing();
        }
    }

    /// <summary>
    /// Stops an active cleanup run after the current item without cancelling the remaining items:
    /// the processed items are saved to history and the session, the remaining marked findings stay
    /// ready for a later run, and the task completes when the run has wound down.
    /// </summary>
    public async Task StopCleanupForCloseAsync()
    {
        var completion = _cleanupCompletion;
        if (!IsCleaning || completion is null)
        {
            return;
        }

        var pauseGate = _cleanupPause;
        if (pauseGate is not null)
        {
            pauseGate.StopForLater();
            Progress.MarkCleanupStopping();
        }

        await completion.Task.ConfigureAwait(true);
    }

    private void OnCleanupGatePaused()
    {
        if (IsCleaning && IsCleanupPaused)
        {
            Progress.MarkCleanupPaused();
        }
    }

    [RelayCommand]
    private void OpenSettings()
    {
        _settingsViewModel.Load(_settings);
        _dialogs.ShowSettings(_settingsViewModel);
        _settings = _settingsHandler.Load();
        ProfileEditor.RefreshRules();
        Findings.RefreshStale();
        SaveSession();
        Progress.StatusText = "Settings reloaded.";
    }

    [RelayCommand]
    private void ShowAbout()
    {
        _dialogs.ShowAbout();
    }

    [RelayCommand]
    private void OpenDocumentation()
    {
        _shellService.OpenUrl(AppInfo.DocumentationUrl);
    }

    private bool CanCancelOperation()
    {
        return IsBusy;
    }

    private bool CanToggleCleanupPause()
    {
        return IsCleaning;
    }

    private void OnFindingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FindingsViewModel.ActionableCount))
        {
            return;
        }

        if (Findings.ActionableCount == 0)
        {
            _cleanupPausedForLater = false;
        }

        OnPropertyChanged(nameof(CleanupCommandText));
    }

    private void OnFindingsViewPreferenceChanged()
    {
        if (_settings.ShowFindingsCharts == Findings.ShowCharts)
        {
            return;
        }

        _settings = _settings with { ShowFindingsCharts = Findings.ShowCharts };
        _settingsHandler.Save(_settings);
    }

    private void OnActiveProfileChanged(Profile? profile)
    {
        if (profile is null || string.Equals(_settings.ActiveProfileId, profile.Id, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _settings = _settings with { ActiveProfileId = profile.Id };
        _settingsHandler.Save(_settings);
        _sessionGeneration++;
        if (!_suppressSessionRestore
            && !string.Equals(_sessionProfileId, profile.Id, StringComparison.OrdinalIgnoreCase))
        {
            if (!RestoreSession(profile))
            {
                Progress.StatusText = $"Switched to profile '{profile.Name}'. No saved discovery session; run Scan to discover candidates.";
            }
        }

        Findings.RefreshStale();
    }

    private bool RestoreSession(Profile? profile)
    {
        _sessionRestored = false;
        _sessionElapsed = TimeSpan.Zero;
        if (profile is null)
        {
            return false;
        }

        _sessionProfileId = profile.Id;
        return ApplyRestoredSession(_sessionHandler.Load(profile.Id));
    }

    private bool ApplyRestoredSession(RestoredScanSession? restored)
    {
        if (restored is null)
        {
            _cleanupPausedForLater = false;
            Findings.SetFindings([]);
            Warnings.Clear();
            return false;
        }

        Findings.SetFindings(restored.Result.Findings);
        _cleanupPausedForLater = restored.CleanupPausedForLater && Findings.ActionableCount > 0;
        OnPropertyChanged(nameof(CleanupCommandText));
        Warnings.Populate(restored.Result);
        _sessionElapsed = restored.Result.Elapsed;
        var eligible = restored.Result.Findings.Count(finding => finding.IsEligibleForBulkSelection);
        var took = restored.Result.Elapsed > TimeSpan.Zero
            ? $" (scan took {DisplayFormat.Duration(restored.Result.Elapsed)})"
            : string.Empty;
        Progress.StatusText = _cleanupPausedForLater
            ? $"Restored paused cleanup from {restored.SavedUtc.ToLocalTime():g}{took}: "
                + $"{Findings.ActionableCount} findings are still marked. Choose Resume cleanup to continue the remaining items, or Scan to refresh."
            : $"Restored discovery session from {restored.SavedUtc.ToLocalTime():g}{took}: "
                + $"{restored.Result.Findings.Count} findings, {eligible} eligible. Run Scan to refresh.";
        _sessionRestored = true;
        return true;
    }

    private async Task InitializeCoreAsync()
    {
        Progress.StatusText = "Loading settings, profiles and saved session…";
        try
        {
            var snapshot = await Task.Run(LoadStartupSnapshot).ConfigureAwait(true);
            ApplyStartupSnapshot(snapshot);
            IsViewReady = true;
            await RestoreStartupSessionAsync().ConfigureAwait(true);
            ApplyInitialStatus();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Startup initialization failed");
            Progress.StatusText = $"Startup loading failed: {ex.Message}";
        }
    }

    private StartupSnapshot LoadStartupSnapshot()
    {
        return new StartupSnapshot(
            _settingsHandler.Load(),
            _ruleAuthoring.LoadTemplates(),
            _ruleAuthoring.LoadCustomRules(),
            _profileHandler.LoadProfiles());
    }

    private void ApplyStartupSnapshot(StartupSnapshot snapshot)
    {
        _settings = snapshot.Settings;
        Findings.ShowCharts = snapshot.Settings.ShowFindingsCharts;
        _suppressSessionRestore = true;
        try
        {
            ProfileEditor.Initialize(_settings, snapshot.Templates, snapshot.CustomRules, snapshot.Profiles);
        }
        finally
        {
            _suppressSessionRestore = false;
        }

        History.Refresh();
    }

    private async Task RestoreStartupSessionAsync()
    {
        var profile = ProfileEditor.SelectedProfile;
        if (profile is null
            || string.Equals(_sessionProfileId, profile.Id, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _sessionRestored = false;
        _sessionElapsed = TimeSpan.Zero;
        _sessionProfileId = profile.Id;
        var generation = _sessionGeneration;
        var restored = await Task.Run(() => _sessionHandler.Load(profile.Id)).ConfigureAwait(true);
        if (generation != _sessionGeneration)
        {
            return;
        }

        ApplyRestoredSession(restored);
    }

    private void ApplyInitialStatus()
    {
        if (!_sessionRestored)
        {
            Progress.StatusText = "Configure roots and templates, then run Scan.";
        }
    }

    private void SaveSession()
    {
        var profile = ProfileEditor.SelectedProfile;
        if (profile is null || !string.Equals(_sessionProfileId, profile.Id, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _sessionHandler.Save(
            profile.Id,
            Findings.GetFindings(),
            Warnings.RootWarnings.ToList(),
            Warnings.ScanWarnings.ToList(),
            _sessionElapsed,
            _cleanupPausedForLater);
    }

    private sealed record StartupSnapshot(
        UserSettings Settings,
        IReadOnlyList<CleanupTemplate> Templates,
        IReadOnlyList<CustomRule> CustomRules,
        IReadOnlyList<Profile> Profiles);

}
