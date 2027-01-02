using System.ComponentModel;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.ViewModels;

namespace DevCleaner.UI.Services;

/// <summary>
/// Keeps the persisted settings and the session in step with the profile editor and the findings list:
/// an active-profile change persists the selection and restores its session, an actionable-count change
/// clears the paused-for-later marker and refreshes the cleanup label, and a view-preference change
/// persists the charts/table choice. Owns no state and wires the subscriptions it handles.
/// </summary>
public sealed class ProfileSyncCoordinator(
    SessionRestoreCoordinator session,
    CleanupRunCoordinator cleanup,
    FindingsViewModel findings,
    ProfileEditorViewModel profileEditor,
    OperationProgressViewModel progress)
{
    private IMainRunContext _context = null!;

    /// <summary>
    /// The persistence the last profile change or view-preference change started, off the calling thread;
    /// <see cref="Task.CompletedTask"/> when nothing is in flight. Callers that must observe the result await it.
    /// </summary>
    public Task PendingProfileSync { get; private set; } = Task.CompletedTask;

    /// <summary>Binds the view-model context and subscribes the profile/findings handlers.</summary>
    public void Wire(IMainRunContext context)
    {
        _context = context;
        profileEditor.ActiveProfileChanged += profile => PendingProfileSync = OnActiveProfileChangedAsync(profile);
        // The profile catalog raises the change from inside its own async chain; handing it this accessor lets one
        // await on the editor's recorded task cover the profile persist as well as the work started here.
        profileEditor.PendingProfileSyncObserver = () => PendingProfileSync;
        profileEditor.AgeThresholdChanged += () => findings.RefreshStale();
        findings.FindingsMutated += session.Save;
        findings.ViewPreferenceChanged += () => PendingProfileSync = PersistViewPreferenceAsync();
        findings.PropertyChanged += OnFindingsPropertyChanged;
    }

    private async Task OnActiveProfileChangedAsync(Profile? profile)
    {
        if (!await session.SwitchActiveProfileAsync(profile).ConfigureAwait(true)) return;
        if (profile is not null && session.ShouldRestoreFor(profile) && !await session.RestoreSessionAsync(profile).ConfigureAwait(true))
        {
            // The user may have picked another profile while this restore was loading; the generation check inside
            // RestoreSessionAsync has already stopped the stale findings from being applied, and the newer switch's
            // own completion will report its status. Writing the "no saved session" line here would overwrite that.
            if (!string.Equals(profile.Id, session.LatestRequestedActiveProfileId, StringComparison.OrdinalIgnoreCase)) return;
            progress.StatusText = $"Switched to profile '{profile.Name}'. No saved discovery session; run Scan to discover candidates.";
        }

        findings.RefreshStale();
    }

    private Task PersistViewPreferenceAsync()
        // Compared against the value the last save was started for rather than the record on disk: while a write is
        // still running the persisted copy still shows the previous choice, so a re-select of that previous choice
        // would be mistaken for a no-op and dropped.
        => session.LatestRequestedShowFindingsCharts == findings.ShowCharts
            ? Task.CompletedTask
            : session.PersistShowFindingsChartsAsync(findings.ShowCharts);

    private void OnFindingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FindingsViewModel.ActionableCount)) return;
        if (findings.ActionableCount == 0) cleanup.ClearPausedForLater();
        _context.RaiseCleanupCommandTextChanged();
    }
}
