using System.IO;
using System.Windows;
using System.Windows.Threading;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.Infrastructure;
using DevCleaner.UI.Services;
using DevCleaner.UI.ViewModels;
using DevCleaner.UI.Views;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;

namespace DevCleaner.UI;

public partial class App : System.Windows.Application
{
    private ServiceProvider? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        try
        {
            var paths = ResolveStoragePaths(e.Args);
            paths.EnsureDirectories();
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.File(paths.LogFilePath, rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14)
                .CreateLogger();
            var configuration = BuildConfiguration();
            var services = new ServiceCollection();
            services.AddLogging(builder => builder.AddSerilog(Log.Logger, dispose: false));
            ConfigureServices(services, paths, configuration);
            _services = services.BuildServiceProvider();
            var window = _services.GetRequiredService<MainWindow>();
            MainWindow = window;
            window.Show();
            ScheduleStartupUpdateCheck(_services.GetRequiredService<IUpdateService>());
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Application startup failed");
            MessageBox.Show($"DevCleaner could not start: {ex.Message}", "DevCleaner", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        try
        {
            _services?.Dispose();
        }
        finally
        {
            Log.CloseAndFlush();
        }

        base.OnExit(e);
    }

    /// <summary>
    /// Resolves the data layout: <c>--data-dir &lt;path&gt;</c> keeps settings, profiles, sessions,
    /// history and logs in the given directory for an isolated or portable run; otherwise the
    /// per-user local application data layout is used.
    /// </summary>
    private static StoragePaths ResolveStoragePaths(string[] args)
    {
        var index = Array.FindIndex(args, arg => string.Equals(arg, "--data-dir", StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return StoragePaths.CreateDefault();
        }

        if (index + 1 >= args.Length || string.IsNullOrWhiteSpace(args[index + 1]))
        {
            throw new ArgumentException("--data-dir requires a directory path.");
        }

        return new StoragePaths(Path.GetFullPath(args[index + 1]));
    }

    /// <summary>
    /// Loads application settings shipped beside the executable. <c>Update:Url</c> in
    /// <c>appsettings.json</c> points at the GitHub Releases feed and can be overridden per
    /// machine with the <c>Update__Url</c> environment variable; an empty value disables checks.
    /// </summary>
    private static IConfiguration BuildConfiguration()
    {
        return new ConfigurationBuilder()
               .SetBasePath(AppContext.BaseDirectory)
               .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
               .AddEnvironmentVariables()
               .Build();
    }

    private static void ConfigureServices(IServiceCollection services, StoragePaths paths, IConfiguration configuration)
    {
        RegisterFoundations(services, paths, configuration);
        RegisterFileSystemServices(services);
        RegisterStores(services, paths);
        RegisterHandlers(services);
        RegisterUserInterface(services);
    }

    /// <summary>The values everything else reads, the clock, and the update service over its feed URL.</summary>
    private static void RegisterFoundations(IServiceCollection services, StoragePaths paths, IConfiguration configuration)
    {
        services.AddSingleton(paths);
        services.AddSingleton(configuration);
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IApplicationLifetime, WpfApplicationLifetime>();
        services.AddSingleton<IUpdateService>(provider => new UpdateService(
            provider.GetRequiredService<ILogger<UpdateService>>(),
            configuration["Update:Url"] ?? string.Empty,
            provider.GetRequiredService<IApplicationLifetime>()));
    }

    /// <summary>Everything that reaches the disk or the shell on the user's behalf.</summary>
    private static void RegisterFileSystemServices(IServiceCollection services)
    {
        services.AddSingleton<IFileSystemEnumerator, FileSystemEnumerator>();
        services.AddSingleton<ISystemEnvironment, SystemEnvironment>();
        services.AddSingleton<IShellService, ShellService>();
        services.AddSingleton<IRecycleBin, WindowsRecycleBin>();
        services.AddSingleton<IPermanentDeletionService, PermanentDeletionService>();
        services.AddSingleton<IArchiveService, ArchiveService>();
        services.AddSingleton<IReportExporter, ReportExporter>();
    }

    /// <summary>JSON-backed stores over the shipped <see cref="StoragePaths"/> folders.</summary>
    private static void RegisterStores(IServiceCollection services, StoragePaths paths)
    {
        services.AddSingleton<IRuleStore>(provider => new JsonRuleStore(
            paths.TemplatesDirectory,
            paths.RulesDirectory,
            provider.GetRequiredService<ILoggerFactory>().CreateLogger("Rules")));
        services.AddSingleton<IProfileStore>(provider => new JsonProfileStore(
            paths.ProfilesDirectory,
            provider.GetRequiredService<ILoggerFactory>().CreateLogger("Profiles")));
        // Cached so that the session/index stores, which resolve their directory from settings on every
        // call, do not pay a file read per operation (refactors/05 D4).
        services.AddSingleton<ISettingsStore>(provider => new CachingSettingsStore(new JsonSettingsStore(
            paths.SettingsFilePath,
            provider.GetRequiredService<ILoggerFactory>().CreateLogger("Settings"))));
        services.AddSingleton<IHistoryStore>(provider => new JsonHistoryStore(
            paths.HistoryDirectory,
            provider.GetRequiredService<ILoggerFactory>().CreateLogger("History")));
        services.AddSingleton<IScanSessionStore>(provider =>
        {
            var settingsStore = provider.GetRequiredService<ISettingsStore>();
            return new JsonScanSessionStore(
                () => ResolveSessionsDirectory(settingsStore.Load(), paths),
                provider.GetRequiredService<ILoggerFactory>().CreateLogger("Sessions"));
        });
        services.AddSingleton<IScanIndexStore>(provider =>
        {
            var settingsStore = provider.GetRequiredService<ISettingsStore>();
            return new GzipJsonScanIndexStore(
                () => ResolveSessionsDirectory(settingsStore.Load(), paths),
                provider.GetRequiredService<ILoggerFactory>().CreateLogger("ScanIndex"));
        });
    }

    /// <summary>One handler per workflow, resolved by the view models that orchestrate it.</summary>
    private static void RegisterHandlers(IServiceCollection services)
    {
        services.AddSingleton<IArchiveHandler, ArchiveHandler>();
        services.AddSingleton<BroadRootAnalyzer>();
        // ScanEngine takes a bare ILogger, which AddLogging never registers; the factory hands it the
        // handler's own logger category, exactly as the handler did before injection.
        services.AddSingleton<IScanEngine>(provider => new ScanEngine(
            provider.GetRequiredService<IFileSystemEnumerator>(),
            provider.GetRequiredService<ILogger<ScanWorkflowHandler>>()));
        services.AddSingleton<ScanWorkflowHandler>();
        services.AddSingleton<InvestigateHandler>();
        services.AddSingleton<DecideHandler>();
        services.AddSingleton<CleanupHandler>();
        services.AddSingleton<HistoryHandler>();
        services.AddSingleton<ProfileHandler>();
        services.AddSingleton<RuleAuthoringHandler>();
        services.AddSingleton<SettingsHandler>();
        services.AddSingleton<ScanSessionHandler>();
    }

    /// <summary>The dialog seam, the main window and its view model.</summary>
    private static void RegisterUserInterface(IServiceCollection services)
    {
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<ISessionSaveQueue>(provider => new SessionSaveQueue(
            provider.GetRequiredService<ScanSessionHandler>(),
            provider.GetRequiredService<ILoggerFactory>().CreateLogger("SessionSaveQueue")));
        services.AddSingleton<MainViewModel>(provider => CreateMainViewModel(
            provider.GetRequiredService<SettingsHandler>(),
            provider.GetRequiredService<ScanWorkflowHandler>(),
            provider.GetRequiredService<CleanupHandler>(),
            provider.GetRequiredService<HistoryHandler>(),
            provider.GetRequiredService<DecideHandler>(),
            provider.GetRequiredService<InvestigateHandler>(),
            provider.GetRequiredService<ProfileHandler>(),
            provider.GetRequiredService<RuleAuthoringHandler>(),
            provider.GetRequiredService<ScanSessionHandler>(),
            provider.GetRequiredService<ISessionSaveQueue>(),
            provider.GetRequiredService<IUpdateService>(),
            provider.GetRequiredService<IShellService>(),
            provider.GetRequiredService<IDialogService>(),
            provider.GetRequiredService<ILogger<MainViewModel>>()));
        services.AddSingleton<MainWindow>();
    }

    /// <summary>
    /// Builds the main window's view-model graph — the child view models, the findings decision coordinator and
    /// the five workflow coordinators — so composition lives in the root instead of the view-model constructor.
    /// The bound busy flags stay on <see cref="MainViewModel"/>, which binds itself as the run context after
    /// construction.
    /// </summary>
    public static MainViewModel CreateMainViewModel(
        SettingsHandler settingsHandler,
        ScanWorkflowHandler scanWorkflow,
        CleanupHandler cleanupHandler,
        HistoryHandler historyHandler,
        DecideHandler decideHandler,
        InvestigateHandler investigateHandler,
        ProfileHandler profileHandler,
        RuleAuthoringHandler ruleAuthoring,
        ScanSessionHandler sessionHandler,
        ISessionSaveQueue sessionSaveQueue,
        IUpdateService updateService,
        IShellService shellService,
        IDialogService dialogs,
        ILogger<MainViewModel> logger)
    {
        var progress = new OperationProgressViewModel();
        var warnings = new ScanWarningsViewModel();
        var profileEditor = new ProfileEditorViewModel(profileHandler, ruleAuthoring, dialogs, sessionSaveQueue);
        var findings = CreateFindings(investigateHandler, dialogs, decideHandler, profileEditor, progress);
        var history = new HistoryViewModel(historyHandler, dialogs);
        var settingsViewModel = CreateSettingsViewModel(settingsHandler, ruleAuthoring, dialogs);
        var session = new SessionRestoreCoordinator(
            settingsHandler, sessionHandler, sessionSaveQueue, profileEditor, findings, warnings, history, progress, settingsViewModel, dialogs);
        var cleanup = new CleanupRunCoordinator(cleanupHandler, session, profileEditor, findings, history, progress, dialogs, logger);
        var scan = new ScanRunCoordinator(scanWorkflow, session, cleanup, profileEditor, findings, warnings, progress, dialogs, logger);
        var profileSync = new ProfileSyncCoordinator(session, cleanup, findings, profileEditor, progress);
        var startup = new StartupCoordinator(settingsHandler, ruleAuthoring, profileHandler, session, profileEditor, progress, logger);
        return new MainViewModel(
            profileEditor, findings, history, new UpdateInfoBarViewModel(updateService, shellService),
            progress, warnings, scan, cleanup, session, profileSync, startup, shellService, dialogs);
    }

    /// <summary>The findings view model with its decision coordinator and the factories D2 registers here.</summary>
    private static FindingsViewModel CreateFindings(
        InvestigateHandler investigateHandler,
        IDialogService dialogs,
        DecideHandler decideHandler,
        ProfileEditorViewModel profileEditor,
        OperationProgressViewModel progress)
    {
        var decisions = new FindingsDecisionCoordinator(
            decideHandler,
            () => profileEditor.CurrentProfile(),
            profileEditor.ApplyExternalProfile,
            message => progress.StatusText = message);
        var investigationFactory = new Func<Finding, Func<Finding, CleanupDecision, Finding>, InvestigationViewModel>(
            (finding, applyDecision) => new InvestigationViewModel(finding, investigateHandler, applyDecision));
        var overviewFactory = new Func<Action, Func<int>?, FindingsOverviewViewModel>(
            (selectionChanged, ageThresholdDays) => new FindingsOverviewViewModel(selectionChanged, ageThresholdDays));
        var charts = new FindingsChartsViewModel(ThemeChartPaletteProvider.FromApplicationResources().GetPalette());
        return new FindingsViewModel(
            investigateHandler, dialogs, investigationFactory, overviewFactory, decisions, () => 0, charts);
    }

    /// <summary>The settings window's tabs, each over the handler that owns its persistence.</summary>
    private static SettingsViewModel CreateSettingsViewModel(
        SettingsHandler settingsHandler,
        RuleAuthoringHandler ruleAuthoring,
        IDialogService dialogs)
    {
        return new SettingsViewModel(
            new GeneralSettingsViewModel(settingsHandler, dialogs),
            new TemplateVisibilityViewModel(ruleAuthoring, settingsHandler),
            new TemplateEditorViewModel(ruleAuthoring, dialogs),
            new CustomRuleEditorViewModel(ruleAuthoring, dialogs));
    }

    /// <summary>
    /// Runs one silent update check shortly after startup so a check never competes with the
    /// window coming up. Errors are logged and never shown — the banner reports a found update.
    /// </summary>
    private static void ScheduleStartupUpdateCheck(IUpdateService updateService)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
                updateService.CheckForUpdates(reportErrors: false);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Startup update check failed");
            }
        });
    }

    private static string ResolveSessionsDirectory(UserSettings settings, StoragePaths paths)
    {
        return string.IsNullOrWhiteSpace(settings.DiscoverySessionDirectory)
            ? paths.SessionsDirectory
            : settings.DiscoverySessionDirectory;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unhandled UI exception");
        MessageBox.Show(
            $"An unexpected error occurred: {e.Exception.Message}",
            "DevCleaner",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
