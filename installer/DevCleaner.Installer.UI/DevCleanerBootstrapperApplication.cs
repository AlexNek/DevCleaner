using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using DevCleaner.Installer.Services;
using DevCleaner.Installer.ViewModels;
using DevCleaner.Installer.Views;
using WixToolset.BootstrapperApplicationApi;

namespace DevCleaner.Installer;

/// <summary>
/// Custom WPF bootstrapper application for the DevCleaner installer. It inherits from
/// BootstrapperApplication and overrides Run() to show the wizard, owns both thread models (the STA
/// wizard pump and the silent owner pump) and the engine exit codes, and forwards Burn's callbacks to
/// the composed services through the inbound seam below.
/// </summary>
public sealed class DevCleanerBootstrapperApplication : BootstrapperApplication, IBurnEventSource
{
    private Dispatcher? _dispatcher;
    private IBootstrapperCommand? _command;
    private bool _relaunchAfterInstall;

    // The seam's events hide BootstrapperApplication's same-named ones on purpose: what leaves this
    // type is a plain record, never a Burn event arg. Burn's own callbacks are reached through
    // BurnEvents, which is typed as the base class.

    public new event Action<DetectionResult>? DetectComplete;
    public new event Action<RelatedBundleDetected>? DetectRelatedBundle;
    public new event Action<RelatedMsiPackageDetected>? DetectRelatedMsiPackage;
    public new event Action<PlanCompleted>? PlanComplete;
    public new event Action<ApplyStarted>? ApplyBegin;
    public new event Action<ApplyCompleted>? ApplyComplete;
    public new event Action<ExecuteProgress>? ExecuteProgress;

    private BootstrapperApplication BurnEvents => this;

    /// <summary>
    /// True when the installer was launched with /relaunch (used by the app's
    /// auto-update flow); the app is restarted after a successful install.
    /// </summary>
    protected override void OnCreate(CreateEventArgs args)
    {
        _command = args.Command;

        // Detect /relaunch (used by the app's autoupdate flow). Burn surfaces
        // the user-supplied switches it did not consume via
        // Command.CommandLine; the raw Environment process args are lost when
        // Burn relaunches itself elevated, so check both sources.
        _relaunchAfterInstall =
            ContainsRelaunch(args.Command?.CommandLine)
            || ContainsRelaunch(string.Join(" ", Environment.GetCommandLineArgs()));

        base.OnCreate(args);
    }

    private static bool ContainsRelaunch(string? text) =>
        text is not null
        && text.IndexOf("/relaunch", StringComparison.OrdinalIgnoreCase) >= 0;

    protected override void Run()
    {
        // Silent/unattended launches (autoupdate with /passive or /quiet) and
        // maintenance actions from Add/Remove Programs (uninstall/repair):
        // drive the engine directly without showing the wizard.
        var requestedAction = _command?.Action ?? LaunchAction.Install;
        var isInstallAction = requestedAction == LaunchAction.Unknown
            || requestedAction == LaunchAction.Install
            || requestedAction == LaunchAction.UpdateReplace
            || requestedAction == LaunchAction.Help;

        if (_command is null || _command.Display != Display.Full || !isInstallAction)
        {
            RunSilent(requestedAction);
            return;
        }

        RunWizard();
    }

    /// <summary>
    /// Shows the WPF wizard. Burn hosts <see cref="Run"/> on an MTA thread,
    /// but WPF requires an STA thread, so the entire UI lives on a
    /// dedicated STA thread; the calling thread blocks until it exits.
    /// </summary>
    private void RunWizard()
    {
        var uiDone = new ManualResetEventSlim(false);
        var uiThread = new Thread(() =>
        {
            try
            {
                _dispatcher = Dispatcher.CurrentDispatcher;
                ShowWizard(_dispatcher);
            }
            finally
            {
                uiDone.Set();
            }
        })
        {
            Name = "DevCleanerInstallerUI",
            IsBackground = false,
        };
        uiThread.SetApartmentState(ApartmentState.STA);
        uiThread.Start();
        uiDone.Wait();
    }

    /// <summary>Builds the wizard and its services on the UI thread, then runs the message loop.</summary>
    private void ShowWizard(Dispatcher dispatcher)
    {
        // Create WPF Application to load theme resources
        var app = new App();
        app.InitializeComponent();

        var viewModel = InstallerComposition.Create(engine, this, _relaunchAfterInstall).ViewModel!;
        WireEngineEvents();

        var window = new InstallerWindow { DataContext = viewModel };

        // MainWindow must be set manually (no Application.Run);
        // its hwnd is passed to engine.Apply as the parent window.
        app.MainWindow = window;

        window.Closed += (_, _) =>
        {
            engine.Quit(viewModel.ExitCode);
            dispatcher.InvokeShutdown();
        };

        // The view model never reaches a window: it asks for the close, this owns it.
        viewModel.CloseRequested += () => app.MainWindow?.Close();

        window.Show();

        // Kick off detection to determine installed state
        engine.Detect();

        // Run WPF message loop (blocks until shutdown)
        Dispatcher.Run();
    }

    /// <summary>
    /// Subscribes Burn's callbacks and hands them to the seam as plain records. Delivery keeps the
    /// thread each path has always used: the wizard's hop onto its dispatcher, the silent path's
    /// run on Burn's own callback thread (where no dispatcher exists to hop to).
    /// </summary>
    private void WireEngineEvents()
    {
        BurnEvents.DetectComplete += (_, args) => Push(() => DetectComplete?.Invoke(new DetectionResult(args.Status)));
        BurnEvents.DetectRelatedBundle += (_, args) => Push(() => DetectRelatedBundle?.Invoke(
            new RelatedBundleDetected(args.ProductCode, args.Version?.ToString())));
        BurnEvents.DetectRelatedMsiPackage += (_, args) => Push(() => DetectRelatedMsiPackage?.Invoke(
            new RelatedMsiPackageDetected(args.ProductCode)));
        BurnEvents.PlanComplete += (_, args) => Push(() => PlanComplete?.Invoke(new PlanCompleted(args.Status)));
        BurnEvents.ApplyBegin += (_, _) => Push(() => ApplyBegin?.Invoke(new ApplyStarted()));
        BurnEvents.ApplyComplete += (_, args) => Push(() => ApplyComplete?.Invoke(new ApplyCompleted(args.Status)));
        BurnEvents.ExecuteProgress += (_, args) => Push(() => ExecuteProgress?.Invoke(new ExecuteProgress(args.OverallPercentage)));
    }

    /// <summary>Runs a callback on the wizard's dispatcher when there is one, inline when there is none.</summary>
    private void Push(Action callback)
    {
        if (_dispatcher is null)
            callback();
        else
            _dispatcher.Invoke(callback);
    }

    /// <summary>
    /// Headless flow for passive/quiet/silent command lines. Detects, plans the requested action
    /// (install by default) and applies, then quits with the engine result. No wizard is shown, but an
    /// invisible owner window is created because engine.Apply rejects a NULL parent hwnd even in quiet
    /// mode.
    /// </summary>
    private void RunSilent(LaunchAction requestedAction)
    {
        var pump = StartSilentPump();

        // No view model on this path: nothing shows a wizard, and a view model answering
        // PlanComplete would apply the engine a second time.
        var flow = InstallerComposition.Create(engine, this, _relaunchAfterInstall, withViewModel: false).SilentFlow;
        flow.Completed += status =>
        {
            pump.Dispatcher.InvokeShutdown();
            engine.Quit(status);
        };

        WireEngineEvents();
        flow.Start(pump.Handle, ToInstallerAction(requestedAction));
        pump.Thread.Join(); // Block Run() until the silent pump finishes.
    }

    /// <summary>One silent run: its message pump, the dispatcher to shut it down with, and the owner hwnd.</summary>
    private sealed record SilentPump(Dispatcher Dispatcher, IntPtr Handle, Thread Thread);

    /// <summary>
    /// Invisible owner window on a dedicated STA thread: WPF windows need STA, and Burn hosts Run() on
    /// an MTA thread. Its hwnd is the parent engine.Apply needs, even for a quiet run.
    /// </summary>
    private SilentPump StartSilentPump()
    {
        Dispatcher? silentDispatcher = null;
        var hwnd = IntPtr.Zero;
        var ready = new ManualResetEventSlim(false);

        var staThread = new Thread(() =>
        {
            silentDispatcher = Dispatcher.CurrentDispatcher;

            var owner = new Window
            {
                Width = 1,
                Height = 1,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                ShowActivated = false
            };
            owner.Show();
            owner.Hide(); // stays invisible, but the hwnd remains valid

            hwnd = new WindowInteropHelper(owner).Handle;
            ready.Set();

            Dispatcher.Run();
            owner.Close();
        })
        {
            Name = "DevCleanerInstallerSilent",
            IsBackground = false
        };
        staThread.SetApartmentState(ApartmentState.STA);
        staThread.Start();
        ready.Wait();

        return new SilentPump(silentDispatcher!, hwnd, staThread);
    }

    /// <summary>
    /// Maps the command line's Burn action onto the installer's own vocabulary. Unknown and Help
    /// install, exactly as this type planned them before the seam existed.
    /// </summary>
    private static InstallerAction ToInstallerAction(LaunchAction action) => action switch
    {
        LaunchAction.Repair => InstallerAction.Repair,
        LaunchAction.Uninstall => InstallerAction.Uninstall,
        LaunchAction.Modify => InstallerAction.Modify,
        LaunchAction.Layout => InstallerAction.Layout,
        LaunchAction.Cache => InstallerAction.Cache,
        LaunchAction.UnsafeUninstall => InstallerAction.UnsafeUninstall,
        LaunchAction.UpdateReplace => InstallerAction.UpdateReplace,
        LaunchAction.UpdateReplaceEmbedded => InstallerAction.UpdateReplaceEmbedded,
        _ => InstallerAction.Install,
    };
}
