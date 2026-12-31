using DevCleaner.Application;
using DevCleaner.UI.ViewModels;
using Microsoft.Extensions.Logging;

namespace DevCleaner.UI.Services;

/// <summary>
/// Drives startup: reads the settings/rules/profiles snapshot (on a worker thread for the async path),
/// applies it through the session coordinator, restores the selected profile's discovery session and
/// shows the initial status. Owns the memoized initialization task and the bound view-ready flag.
/// </summary>
public sealed class StartupCoordinator(
    SettingsHandler settingsHandler,
    RuleAuthoringHandler ruleAuthoring,
    ProfileHandler profileHandler,
    SessionRestoreCoordinator session,
    ProfileEditorViewModel profileEditor,
    OperationProgressViewModel progress,
    ILogger logger)
{
    private Task? _initialization;
    private IMainRunContext _context = null!;

    /// <summary>Binds the view model that owns the bound view-ready flag once it is constructed.</summary>
    public void Attach(IMainRunContext context) => _context = context;

    /// <summary>
    /// Loads settings, profiles, rules, history and the saved session on the calling thread. Kept for the UI
    /// test harness (plan D3 and its rejected alternative R6); the window takes <see cref="InitializeAsync"/> instead.
    /// </summary>
    public void Initialize()
    {
        _context.IsViewReady = true;
        session.ApplyStartupSnapshot(LoadStartupSnapshot());
        session.RefreshHistoryForStartup();
        var profile = profileEditor.SelectedProfile;
        if (profile is not null && session.NeedsRestoreFor(profile))
        {
            session.RestoreSessionForStartup(profile);
        }

        session.ApplyInitialStatus();
    }

    /// <summary>Loads startup data off the UI thread once and applies it so the window shows before restore.</summary>
    public Task InitializeAsync() => _initialization ??= InitializeCoreAsync();

    private async Task InitializeCoreAsync()
    {
        progress.StatusText = "Loading settings, profiles and saved session…";
        try
        {
            var snapshot = await Task.Run(LoadStartupSnapshot).ConfigureAwait(true);
            session.ApplyStartupSnapshot(snapshot);
            // Activating the profile can persist the active-profile id off the calling thread; settle it before restore.
            await profileEditor.PendingProfileSync.ConfigureAwait(true);
            _context.IsViewReady = true;
            await session.RefreshHistoryAsync().ConfigureAwait(true);
            await session.RestoreStartupSessionAsync().ConfigureAwait(true);
            session.ApplyInitialStatus();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Startup initialization failed");
            progress.StatusText = $"Startup loading failed: {ex.Message}";
        }
    }

    private StartupSnapshot LoadStartupSnapshot()
        => new(
            settingsHandler.Load(),
            ruleAuthoring.LoadTemplates(),
            ruleAuthoring.LoadCustomRules(),
            profileHandler.LoadProfiles());
}
