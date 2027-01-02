using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Domain;
using DevCleaner.UI.Services;
using Wpf.Ui.Controls;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Thin main-window orchestrator: it holds the bound child view models, the five observable busy flags and
/// the computed cleanup label, and delegates every workflow to a coordinator in <c>Services\</c> — scan to
/// <see cref="ScanRunCoordinator"/>, cleanup to <see cref="CleanupRunCoordinator"/>, session and settings to
/// <see cref="SessionRestoreCoordinator"/>, profile/findings sync to <see cref="ProfileSyncCoordinator"/> and
/// startup to <see cref="StartupCoordinator"/>. It owns no mutable workflow state.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IMainRunContext
{
    private readonly ScanRunCoordinator _scan;
    private readonly CleanupRunCoordinator _cleanup;
    private readonly SessionRestoreCoordinator _session;
    private readonly ProfileSyncCoordinator _profileSync;
    private readonly StartupCoordinator _startup;
    private readonly IShellService _shellService;
    private readonly IDialogService _dialogs;

    public MainViewModel(
        ProfileEditorViewModel profileEditor,
        FindingsViewModel findings,
        HistoryViewModel history,
        UpdateInfoBarViewModel update,
        OperationProgressViewModel progress,
        ScanWarningsViewModel warnings,
        ScanRunCoordinator scan,
        CleanupRunCoordinator cleanup,
        SessionRestoreCoordinator session,
        ProfileSyncCoordinator profileSync,
        StartupCoordinator startup,
        IShellService shellService,
        IDialogService dialogs)
    {
        ProfileEditor = profileEditor;
        Findings = findings;
        History = history;
        Update = update;
        Progress = progress;
        Warnings = warnings;
        _scan = scan;
        _cleanup = cleanup;
        _session = session;
        _profileSync = profileSync;
        _startup = startup;
        _shellService = shellService;
        _dialogs = dialogs;

        // Supply the threshold the findings list reads for staleness (it is built in the composition root).
        Findings.AttachAgeThreshold(() => EffectiveAgeThresholdDays);
        _scan.Attach(this);
        _cleanup.Attach(this);
        _session.Attach(_cleanup, this);
        _startup.Attach(this);
        _profileSync.Wire(this);
        Progress.StatusText = "Loading settings, profiles and saved session…";
    }

    public ProfileEditorViewModel ProfileEditor { get; }

    public FindingsViewModel Findings { get; }

    public HistoryViewModel History { get; }

    public UpdateInfoBarViewModel Update { get; }

    public OperationProgressViewModel Progress { get; }

    public ScanWarningsViewModel Warnings { get; }

    /// <summary>Switches the tab content from the loading placeholder to the full views once startup has loaded.</summary>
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
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isCleanupPending;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PauseCleanupText))]
    [NotifyPropertyChangedFor(nameof(PauseCleanupIcon))]
    private bool _isCleanupPaused;

    public bool IsBusy => IsScanning || IsCleaning || IsCleanupPending;

    public bool IsIdle => !IsBusy;

    /// <summary>How long the close sequence waits for the queued session writes before it lets the window go.</summary>
    public static readonly TimeSpan CloseFlushTimeout = TimeSpan.FromSeconds(2);

    /// <summary>True once <see cref="BeginClosing"/> has run; the run coordinators refuse new scans and cleanups while it is set.</summary>
    public bool IsClosing { get; private set; }

    /// <summary>Marks the start of the close sequence so no new run is accepted while the window settles and flushes.</summary>
    public void BeginClosing() => IsClosing = true;

    public int EffectiveAgeThresholdDays => ProfileEditor.ParseAgeThresholdDays() ?? _session.AgeThresholdDays;

    /// <summary>Label of the cleanup action, showing how many findings are currently marked for action.</summary>
    public string CleanupCommandText => Findings.ActionableCount > 0
        ? (_cleanup.PausedForLater
            ? $"Resume cleanup ({Findings.ActionableCount:N0})…"
            : $"Clean up marked ({Findings.ActionableCount:N0})…")
        : "Clean up marked…";

    /// <summary>Label of the pause action while a cleanup run is active (Pause or Resume).</summary>
    public string PauseCleanupText => IsCleanupPaused ? "Resume" : "Pause";

    /// <summary>Icon of the pause action while a cleanup run is active.</summary>
    public SymbolRegular PauseCleanupIcon => IsCleanupPaused ? SymbolRegular.Play24 : SymbolRegular.Pause24;

    /// <summary>
    /// The persistence the last profile change or view-preference change started off the UI thread: the profile
    /// editor's own chain joined with the sync coordinator's. Completed when nothing is in flight; callers that
    /// must observe the result await it.
    /// </summary>
    public Task PendingProfileSync => Task.WhenAll(ProfileEditor.PendingProfileSync, _profileSync.PendingProfileSync);

    /// <summary>Loads settings, profiles, rules, history and the saved session on the calling thread.</summary>
    public void Initialize() => _startup.Initialize();

    /// <summary>Loads startup data off the UI thread and applies it so the window shows before restore.</summary>
    public Task InitializeAsync() => _startup.InitializeAsync();

    [RelayCommand]
    private Task ScanAsync() => _scan.RunAsync();

    [RelayCommand]
    private Task CleanupAsync() => _cleanup.RunAsync();

    [RelayCommand(CanExecute = nameof(CanCancelOperation))]
    private void CancelOperation()
    {
        _scan.Cancel();
        _cleanup.Cancel();
        Progress.StatusText = "Cancellation requested; finishing the current item…";
    }

    [RelayCommand(CanExecute = nameof(CanToggleCleanupPause))]
    private void ToggleCleanupPause() => _cleanup.TogglePause();

    /// <summary>Stops an active cleanup run after the current item, leaving the remaining marked findings for later.</summary>
    public Task StopCleanupForCloseAsync() => _cleanup.StopForCloseAsync();

    /// <summary>Waits for the queued discovery-session writes to reach the store before the window closes.</summary>
    public Task FlushSessionSaveAsync() => _session.FlushSessionSaveAsync();

    /// <summary>
    /// The close sequence's wait for the profile and settings persistence a command left running. The editor and a
    /// settings tab both keep writing after their click returns, and a window that went away mid-write lost the
    /// change with nothing left to retry it. Waits at most <see cref="CloseFlushTimeout"/>, tells the user when
    /// that expires, and never faults — a write that failed on the way out has no one left to report to, and must
    /// not hold the window open (refactors/05 review pass 17).
    /// </summary>
    public async Task WaitPendingPersistenceForCloseAsync()
    {
        var pending = QuietAsync(Task.WhenAll(PendingProfileSync, _session.PendingSettingsPersistence));
        if (await Task.WhenAny(pending, Task.Delay(CloseFlushTimeout)).ConfigureAwait(true) == pending)
        {
            return;
        }

        _dialogs.ShowMessage("Closing", "A profile or settings save was still running; the last change may not have been saved.");
    }

    /// <summary>Ends when <paramref name="work"/> ends, turning any fault into a completed wait.</summary>
    private static async Task QuietAsync(Task work)
    {
        try
        {
            await work.ConfigureAwait(true);
        }
        catch
        {
            // Observed and dropped: the close waits for this either way, and the store keeps the record as it was.
        }
    }

    /// <summary>
    /// The close sequence's flush: waits for the queued session writes for at most <see cref="CloseFlushTimeout"/>
    /// so a stalled disk write cannot hold the window open forever. On a timeout the user is told the latest
    /// snapshot may not have been saved; no competing writer is started — the queue's own disposal flush still
    /// retries what it can on exit.
    /// </summary>
    public async Task FlushSessionSaveForCloseAsync()
    {
        var flush = FlushSessionSaveAsync();
        if (await Task.WhenAny(flush, Task.Delay(CloseFlushTimeout)).ConfigureAwait(true) == flush)
        {
            return;
        }

        _dialogs.ShowMessage("Closing", "The latest discovery session snapshot may not have been saved.");
    }

    [RelayCommand]
    private Task OpenSettingsAsync() => _session.RefreshSettingsAsync();

    [RelayCommand]
    private void ShowAbout() => _dialogs.ShowAbout();

    [RelayCommand]
    private void OpenDocumentation()
    {
        var result = _shellService.OpenUrl(AppInfo.DocumentationUrl);
        if (!result.Success)
        {
            Progress.StatusText = $"Could not open documentation: {result.Error}";
        }
    }

    // Cancellation needs a run that can be cancelled, so it stays tied to the executing flags and not to the
    // pending reservation, which has no cancellation token, pause gate or completion source yet.
    private bool CanCancelOperation() => IsScanning || IsCleaning;

    private bool CanToggleCleanupPause() => IsCleaning;

    void IMainRunContext.RaiseCleanupCommandTextChanged() => OnPropertyChanged(nameof(CleanupCommandText));
}
