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

    /// <summary>Binds the view-model context and subscribes the profile/findings handlers.</summary>
    public void Wire(IMainRunContext context)
    {
        _context = context;
        profileEditor.ActiveProfileChanged += OnActiveProfileChanged;
        profileEditor.AgeThresholdChanged += () => findings.RefreshStale();
        findings.FindingsMutated += session.Save;
        findings.ViewPreferenceChanged += OnFindingsViewPreferenceChanged;
        findings.PropertyChanged += OnFindingsPropertyChanged;
    }

    private void OnActiveProfileChanged(Profile? profile)
    {
        if (!session.SwitchActiveProfile(profile)) return;
        if (session.ShouldRestoreFor(profile!) && !session.RestoreSession(profile))
        {
            progress.StatusText = $"Switched to profile '{profile!.Name}'. No saved discovery session; run Scan to discover candidates.";
        }

        findings.RefreshStale();
    }

    private void OnFindingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FindingsViewModel.ActionableCount)) return;
        if (findings.ActionableCount == 0) cleanup.ClearPausedForLater();
        _context.RaiseCleanupCommandTextChanged();
    }

    private void OnFindingsViewPreferenceChanged()
    {
        if (session.ShowFindingsCharts == findings.ShowCharts) return;
        session.PersistShowFindingsCharts(findings.ShowCharts);
    }
}
