using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Installer.Services;

namespace DevCleaner.Installer.ViewModels;

/// <summary>
/// Main view model for the installer: the state machine that controls page flow. The engine is driven
/// through <see cref="IBurnEngineGateway"/>, prompts come from <see cref="IInstallerDialogs"/> and every
/// machine read through a service, so no WPF, Burn, registry or filesystem type is named here.
/// </summary>
public sealed partial class InstallerViewModel : ObservableObject
{
    private readonly IBurnEngineGateway _gateway;
    private readonly IInstallerDialogs _dialogs;
    private readonly IMaintenanceService _maintenance;
    private readonly IInstallLocationService _location;
    private readonly ISystemLauncher _launcher;
    private readonly WizardFlow _flow = new();
    private readonly DetectionSummaryFactory _detection = new();
    private readonly MaintenanceWorkflow _workflow;
    private bool _bundleInstalled;          // this bundle itself is registered
    private string? _relatedMsiProductCode; // related MSI product sharing the upgrade code
    private string? _relatedBundleId;       // related bundle registration, keyed into ARP
    private InstallerAction _currentAction = InstallerAction.Install; // action of the current pass
    private string? _pendingDetectMessage;  // line to show after the next detection

    public InstallerViewModel(
        IBurnEngineGateway gateway, IInstallerDialogs dialogs, IMaintenanceService maintenance,
        ILeftoverCleanupService cleanup, ISystemLauncher launcher, IInstallLocationService location)
    {
        _gateway = gateway;
        _dialogs = dialogs;
        _maintenance = maintenance;
        _location = location;
        _launcher = launcher;
        _workflow = new MaintenanceWorkflow(dialogs, maintenance, cleanup);

        gateway.DetectComplete += OnDetectComplete;
        gateway.DetectRelatedBundle += OnDetectRelatedBundle;
        gateway.DetectRelatedMsiPackage += OnDetectRelatedMsiPackage;
        gateway.PlanComplete += OnPlanComplete;
        gateway.ApplyBegin += OnApplyBegin;
        gateway.ApplyComplete += OnApplyComplete;
        gateway.ExecuteProgress += OnExecuteProgress;

        InstallFolder = location.GetDefaultInstallFolder();
        WindowTitle = MaintenanceMessages.WindowTitle(gateway.GetVariableString("WixBundleVersion"));
        CurrentState = InstallerState.Initializing;
    }

    /// <summary>The wizard pages; Views\InstallerWindow.xaml binds the type name and its eight members.</summary>
    public enum InstallerState
    {
        Initializing, Welcome, License, Directory, Progress, Maintenance, Finish, Failed
    }

    /// <summary>Raised when a command wants the wizard window closed; the bootstrapper owns the window.</summary>
    public event Action? CloseRequested;

    [ObservableProperty] private InstallerState _currentState;
    [ObservableProperty] private string _windowTitle = "DevCleaner Setup"; // caption, e.g. "DevCleaner 2.1.0 Setup"
    [ObservableProperty] private string _installFolder;
    [ObservableProperty] private int _progressPercent;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasStatusMessage))] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isExistingInstall;
    [ObservableProperty] private bool _isAppPresent; // false for a registration-only (broken) install
    [ObservableProperty] private string _installedVersion = string.Empty;
    [ObservableProperty] private bool _canRepair; // this bundle registered or a related MSI detected
    [ObservableProperty] private bool _canUninstall; // something removable was detected
    [ObservableProperty] private string _maintenanceNotice = string.Empty; // broken-install explanation
    [ObservableProperty] private bool _licenseAccepted;
    [ObservableProperty] private bool _createDesktopShortcut;
    [ObservableProperty] private bool _launchAfterInstall = true;
    [ObservableProperty] private string _finishMessage = "DevCleaner has been successfully installed.";
    [ObservableProperty] private bool _showLaunchOption = true; // only an install offers to launch

    public bool HasStatusMessage => !string.IsNullOrEmpty(StatusMessage); // drives the welcome page's notice line

    public int ExitCode { get; private set; } = 1602; // ERROR_INSTALL_USEREXIT until install succeeds

    [RelayCommand] private void NavigateNext() => CurrentState = CurrentState switch
    {
        InstallerState.Directory => StartInstall(),
        InstallerState.Finish => CloseInstaller(),
        _ => _flow.Next(CurrentState, LicenseAccepted),
    };

    [RelayCommand] private void NavigateBack() => CurrentState = _flow.Back(CurrentState, IsExistingInstall);

    [RelayCommand]
    private void Cancel()
    {
        if (!_dialogs.ConfirmCancel())
            return;
        ExitCode = 1602; // ERROR_INSTALL_USEREXIT
        CloseRequested?.Invoke();
    }

    [RelayCommand] private void Close() => CloseRequested?.Invoke(); // failure page: nothing ran, nothing to confirm

    [RelayCommand]
    private void BrowseFolder()
    {
        var picked = _dialogs.BrowseFolder("Select install location", InstallFolder);
        if (picked is not null)
            InstallFolder = picked;
    }

    [RelayCommand] private void Update() => PlanAction(InstallerAction.Install); // Burn's major upgrade replaces the MSI

    [RelayCommand] private void FreshInstall() => CurrentState = InstallerState.Welcome; // a new wizard, e.g. another folder

    [RelayCommand]
    private async Task Repair()
    {
        var intent = _flow.ChooseRepair(_bundleInstalled, HasRelatedMsiProductCode);
        if (intent == WizardFlow.Intent.PlanBundle)
            PlanAction(InstallerAction.Repair);
        else if (intent == WizardFlow.Intent.RelatedMsi)
            ApplyOutcome(await _workflow.RepairRelatedMsiAsync(_relatedMsiProductCode));
    }

    [RelayCommand]
    private async Task Uninstall()
    {
        if (!_dialogs.ConfirmUninstall())
            return;

        var intent = _flow.ChooseUninstall(_bundleInstalled, HasRelatedBundleId, HasRelatedMsiProductCode);
        if (intent == WizardFlow.Intent.PlanBundle)
            PlanAction(InstallerAction.Uninstall);
        else if (intent != WizardFlow.Intent.None)
        {
            // Both headless routes need a UAC consent, so the progress page shows while they run (a
            // leftover bundle's quiet uninstaller, an orphan MSI through msiexec) - else it looks frozen.
            _currentAction = InstallerAction.Uninstall;
            CurrentState = InstallerState.Progress;
            ProgressPercent = 0;
            StatusMessage = MaintenanceMessages.UninstallProgress;
            ApplyOutcome(intent == WizardFlow.Intent.RelatedBundle
                ? await _workflow.RemoveRelatedBundleAsync(_relatedBundleId, InstallFolder)
                : await _workflow.RemoveRelatedMsiAsync(_relatedMsiProductCode, InstallFolder));
        }
    }

    /// <summary>Applies how a maintenance route ended: re-detect, or go back after a failed start.</summary>
    private void ApplyOutcome(MaintenanceWorkflow.Outcome outcome)
    {
        _pendingDetectMessage = outcome.PendingDetectMessage;
        if (outcome.Refresh)
            _gateway.Detect();
        else
            CurrentState = InstallerState.Maintenance;
    }

    private void OnDetectComplete(DetectionResult result)
    {
        if (!result.Succeeded)
        {
            StatusMessage = MaintenanceMessages.DetectFailure(result.Status);
            CurrentState = InstallerState.Failed;
            return;
        }

        // The bundle resolves InstallFolder during detection (recorded folder, else Program Files); use it.
        var resolved = _gateway.ReadVariable("InstallFolder");
        var folder = resolved is null ? InstallFolder : _location.NormalizeFolder(resolved);
        var appPresent = _location.IsApplicationPresent(folder);
        var installed = (_gateway.GetVariableNumeric("WixBundleInstalled") ?? 0) != 0;
        var exeVersion = appPresent ? _maintenance.ReadExeVersion(_location.ApplicationExePath(folder)) : null;
        var summary = _detection.Build(new DetectionFacts(folder, installed, exeVersion, appPresent,
            _location.FolderExists(folder), _location.GetDefaultInstallFolder()));

        // Commit the summary's conditions and this pass's related-item findings so a re-detect shows no stale state.
        _bundleInstalled = summary.BundleInstalled;
        _relatedMsiProductCode = summary.RelatedMsiProductCode;
        _relatedBundleId = summary.RelatedBundleId;
        IsAppPresent = summary.IsAppPresent;
        CanRepair = summary.CanRepair;
        CanUninstall = summary.CanUninstall;
        InstalledVersion = summary.InstalledVersion;
        MaintenanceNotice = summary.MaintenanceNotice;
        IsExistingInstall = summary.IsExistingInstall;
        InstallFolder = summary.InstallFolder;

        if (summary.PublishInstallFolder)
            _gateway.SetVariableString("InstallFolder", summary.InstallFolder);

        // An existing install gets the maintenance page instead of a wizard run into the occupied folder.
        CurrentState = summary.State;

        if (_pendingDetectMessage is not null)
            (StatusMessage, _pendingDetectMessage) = (_pendingDetectMessage, null);
    }

    private void OnDetectRelatedBundle(RelatedBundleDetected detected) => _detection.Collect(detected);

    private void OnDetectRelatedMsiPackage(RelatedMsiPackageDetected detected) => _detection.Collect(detected);

    private void OnPlanComplete(PlanCompleted result)
    {
        if (!result.Succeeded)
        {
            StatusMessage = MaintenanceMessages.PlanFailure(result.Status);
            CurrentState = InstallerState.Failed;
            return;
        }

        try
        {
            // Burn v5 requires a real parent window handle for interactive runs (Apply with IntPtr.Zero fails).
            _gateway.Apply(_dialogs.MainWindowHandle);
        }
        catch (Exception ex)
        {
            // Apply never started - show the failure instead of hanging on a progress bar.
            StatusMessage = $"Installation could not start: {ex.Message}";
            CurrentState = InstallerState.Failed;
        }
    }

    private void OnApplyBegin(ApplyStarted started)
    {
        CurrentState = InstallerState.Progress;
        ProgressPercent = 0;
        StatusMessage = MaintenanceMessages.ApplyBeginText(_currentAction);
    }

    private void OnApplyComplete(ApplyCompleted result)
    {
        var action = _currentAction;

        if (!result.Succeeded)
        {
            StatusMessage = MaintenanceMessages.ApplyFailure(action, result.Status);
            CurrentState = InstallerState.Failed;
            ExitCode = result.Status;
            return;
        }

        ExitCode = 0;

        if (action == InstallerAction.Uninstall)
        {
            // Re-detect so the wizard reflects the post-uninstall state: registration gone -> Welcome
            // with the removal notice, leftovers on disk -> maintenance. Cleanup is prompted first.
            var removal = _workflow.FinishUninstall(InstallFolder);
            StatusMessage = MaintenanceMessages.UninstallCompleted;
            _pendingDetectMessage = removal;
            _gateway.Detect();
            return;
        }

        StatusMessage = MaintenanceMessages.ApplySuccessText(action);
        FinishMessage = MaintenanceMessages.FinishText(action);
        ShowLaunchOption = action != InstallerAction.Repair;
        CurrentState = InstallerState.Finish;
    }

    private void OnExecuteProgress(ExecuteProgress progress) => ProgressPercent = progress.OverallPercentage;

    private InstallerState StartInstall()
    {
        // The folder is absolute before it reaches the engine, so the page, the prompts and the
        // MSI property all agree on one value.
        var folder = _location.NormalizeFolder(InstallFolder);
        InstallFolder = folder;

        // A whole drive or share is refused: the product would sit beside everything else on the
        // volume, and the leftover cleanup after an uninstall would aim at the volume itself.
        if (_location.IsRootFolder(folder))
        {
            _dialogs.NotifyInstallFolderIsRoot(folder);
            return InstallerState.Directory;
        }

        // Warn when the chosen folder already contains files, so the user can pick another location.
        var occupied = _location.FolderExistsAndNonEmpty(folder);
        var answer = occupied ? _dialogs.ConfirmOverwriteInstallFolder(folder) : InstallerPromptChoice.None;
        var next = _flow.StartInstall(occupied, answer);
        if (next == InstallerState.Directory)
            return next;

        _gateway.SetVariableString("InstallFolder", folder);
        _gateway.SetVariableNumeric("InstallDesktopShortcut", CreateDesktopShortcut ? 1 : 0);
        _gateway.SetVariableNumeric("LaunchAfterInstall", LaunchAfterInstall ? 1 : 0);
        PlanAction(InstallerAction.Install);
        return next;
    }

    private void PlanAction(InstallerAction action)
    {
        _currentAction = action;
        CurrentState = InstallerState.Progress;
        StatusMessage = MaintenanceMessages.PlanStartedText(action);
        _gateway.Plan(action);
    }

    private InstallerState CloseInstaller()
    {
        // Only an install leaves an application to launch - never after a repair or uninstall pass.
        if (_flow.LaunchesApplication(LaunchAfterInstall, _currentAction) && _location.IsApplicationPresent(InstallFolder))
            _launcher.LaunchInstalledApplication(_location.ApplicationExePath(InstallFolder));

        CloseRequested?.Invoke();
        return InstallerState.Finish;
    }

    private bool HasRelatedBundleId => !string.IsNullOrEmpty(_relatedBundleId);

    private bool HasRelatedMsiProductCode => !string.IsNullOrEmpty(_relatedMsiProductCode);
}
