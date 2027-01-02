using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI;
using DevCleaner.UI.Services;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using DevCleaner.UI.Views;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.UI.Test;

/// <summary>
/// A hosted <see cref="System.Windows.Application"/> is visible to every thread through
/// <see cref="System.Windows.Application.Current"/>, and <c>UiDispatcher</c> posts work to it whenever it exists — so
/// the window facts must not overlap any other test collection.
/// </summary>
[CollectionDefinition("WPF window host", DisableParallelization = true)]
public sealed class WpfWindowHostCollection
{
}

/// <summary>
/// Window-level close behaviour (refactors/05 review r05): the Closing handler cancels the first close,
/// settles the cleanup and the session flush, and re-issues <see cref="Window.Close"/> deferred through the
/// dispatcher — an await on an already-complete task resumes the handler synchronously, and a synchronous
/// Close() re-entered the Closing event from inside itself, so an idle window with an empty queue never went
/// away. These facts run the real window on an STA thread to pin that the idle path now closes.
/// </summary>
[Collection("WPF window host")]
public sealed class MainWindowCloseTests
{
    private static readonly TimeSpan ScenarioTimeout = TimeSpan.FromSeconds(20);

    [Fact]
    public void Closing_an_idle_window_with_an_empty_queue_closes_it()
    {
        var closed = false;
        var watchdogFired = false;
        var dialogs = new FakeDialogService();

        RunOnStaThread((dispatcher, app) =>
        {
            var window = new MainWindow(CreateIdleMain(dialogs));
            window.Closed += (_, _) => closed = true;

            // A close that never lands must not hang the run: the watchdog ends the message loop and the assertion
            // on closed reports the missed close. Start it after attaching the handler and before the window is
            // shown so a stuck close is bounded from the moment the loop begins to run.
            var watchdog = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = ScenarioTimeout };
            watchdog.Tick += (_, _) =>
            {
                watchdogFired = true;
                watchdog.Stop();
                app.Shutdown();
            };
            watchdog.Start();

            window.Show();
            window.Close();
            app.Run(window);
        });

        watchdogFired.Should().BeFalse("the idle close sequence must finish inside the scenario window");
        closed.Should().BeTrue("the idle close sequence re-issues Close through the dispatcher and the window goes away");
        dialogs.Messages.Should().BeEmpty("an idle flush lands inside the bound, so no lost-snapshot notice is shown");
    }

    /// <summary>
    /// Runs <paramref name="action"/> on a dedicated STA thread whose <see cref="System.Windows.Application"/> carries
    /// the same resource merges App.xaml makes, so the window's StaticResource lookups resolve. The loop is the
    /// application's own <see cref="System.Windows.Application.Run(Window)"/> so the hosted application stops being
    /// <see cref="System.Windows.Application.Current"/> for the rest of the run when the scenario ends. Exceptions on
    /// the thread are captured and reported on the test thread.
    /// </summary>
    private static void RunOnStaThread(Action<Dispatcher, System.Windows.Application> action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            System.Windows.Application? app = null;
            try
            {
                // MainWindow.xaml asks for pack://application:,,,/Assets/DevCleaner.ico with no assembly part, so the
                // load needs WPF's resource lookup pointed at the UI assembly before the window is constructed.
                RouteWpfResourcesToUiAssembly();
                app = new System.Windows.Application();
                app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ThemesDictionary { Theme = Wpf.Ui.Appearance.ApplicationTheme.Light });
                app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ControlsDictionary());
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    // The UI project's assembly name is DevCleaner (DevCleaner.UI.csproj), which is what the pack URI keys on.
                    Source = new Uri("pack://application:,,,/DevCleaner;component/Themes/DevCleanerTheme.xaml"),
                });
                action(app.Dispatcher, app);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                if (app is not null)
                {
                    try
                    {
                        app.Shutdown();
                    }
                    catch (Exception)
                    {
                        // The scenario's own outcome is what the test reports.
                    }
                }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join(ScenarioTimeout + TimeSpan.FromSeconds(10)).Should().BeTrue("the STA thread must finish the scenario");
        failure.Should().BeNull(failure is null ? "the STA scenario completed" : $"the STA scenario failed: {failure}");
    }

    /// <summary>
    /// Points WPF's assembly-less <c>pack://application:,,,/…</c> resource lookup at the UI assembly. The public
    /// <see cref="System.Windows.Application.ResourceAssembly"/> setter refuses once a value is latched, and the test
    /// host has already latched it to testhost.dll — which carries no WPF resources — by the time a test runs, so the
    /// field behind it is the only handle. Nothing else in this suite reads WPF pack resources.
    /// </summary>
    private static void RouteWpfResourcesToUiAssembly()
    {
        var field = typeof(System.Windows.Application).GetField("_resourceAssembly", BindingFlags.Static | BindingFlags.NonPublic);
        field.Should().NotBeNull("WPF latches the resource assembly in this internal field");
        field!.SetValue(null, typeof(App).Assembly);
    }

    /// <summary>The same fake graph MainHarness builds, over an idle profile — no scan has been run, the queue is empty.</summary>
    private static MainViewModel CreateIdleMain(IDialogService dialogs)
    {
        var disk = new FakeFileSystem();
        disk.AddFile(@"C:\test\root\app\App.csproj", 10);
        disk.AddFile(@"C:\test\root\app\bin\x.dll", 100);
        var environment = new FakeEnvironment();
        var clock = new FakeClock();
        var settingsStore = new InMemorySettingsStore
        {
            Settings = new UserSettings
            {
                AgeThresholdDays = 30,
                ActiveProfileId = "p1",
                HistoryRetentionRuns = 50,
            },
        };
        var profiles = new InMemoryProfileStore();
        profiles.SaveProfile(new Profile
        {
            Id = "p1",
            Name = "Work",
            Roots = [new RootConfiguration { Path = @"C:\test\root", EnabledTemplateIds = ["dotnet"] }],
        });
        var sessions = new InMemoryScanSessionStore();
        var rules = InMemoryRuleStore.WithDotnetAndRules();
        var historyStore = new InMemoryHistoryStore();
        var shell = new FakeShellService();
        var saveQueue = new SessionSaveQueue(new ScanSessionHandler(sessions, clock), NullLogger.Instance);
        var main = App.CreateMainViewModel(
            new SettingsHandler(settingsStore),
            new ScanWorkflowHandler(
                rules,
                disk,
                new BroadRootAnalyzer(disk, environment),
                new ScanEngine(disk, NullLogger<ScanWorkflowHandler>.Instance),
                clock,
                NullLogger<ScanWorkflowHandler>.Instance),
            new CleanupHandler(
                disk,
                new FakeRecycleBin(),
                new FakePermanentDeletion(),
                new FakeArchiveService(),
                historyStore,
                new ArchiveHandler(environment),
                clock,
                NullLogger<CleanupHandler>.Instance),
            new HistoryHandler(historyStore, new FakeReportExporter()),
            new DecideHandler(profiles),
            new InvestigateHandler(disk, shell, rules),
            new ProfileHandler(profiles, sessions),
            new RuleAuthoringHandler(rules),
            new ScanSessionHandler(sessions, clock),
            saveQueue,
            new FakeUpdateService(),
            shell,
            dialogs,
            NullLogger<MainViewModel>.Instance);
        main.Initialize();
        return main;
    }
}
