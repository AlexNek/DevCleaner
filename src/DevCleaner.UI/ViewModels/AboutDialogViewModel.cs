using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Domain;
using DevCleaner.UI.Services;
using DevCleaner.UI.Threading;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// View model for the About dialog: owns the app identity texts and the update-check state that
/// <see cref="IUpdateService"/> reports, so the window only binds and closes.
/// </summary>
public sealed partial class AboutDialogViewModel : ObservableObject, IDisposable
{
    private readonly IUpdateService _updateService;
    private readonly IShellService _shellService;

    [ObservableProperty]
    private string _appNameText = AppInfo.ProductName;

    [ObservableProperty]
    private string _versionText = $"Version {AppInfo.Version}";

    [ObservableProperty]
    private string _repositoryLinkText = AppInfo.RepositoryUrl;

    [ObservableProperty]
    private string _statusText = "Checking for updates…";

    [ObservableProperty]
    private bool _isStatusVisible;

    [ObservableProperty]
    private bool _isCheckButtonVisible = true;

    [ObservableProperty]
    private bool _isUpdateNowVisible;

    /// <summary>Raised when the user asks the window to close.</summary>
    public event Action? CloseRequested;

    public AboutDialogViewModel(IUpdateService updateService, IShellService shellService)
    {
        _updateService = updateService;
        _shellService = shellService;
        _updateService.UpdateCheckCompleted += OnUpdateCheckCompleted;
        ApplyResult(_updateService.LastCheck);
    }

    [RelayCommand]
    private void CheckForUpdates()
    {
        StatusText = "Checking for updates…";
        IsStatusVisible = true;
        _updateService.CheckForUpdates(reportErrors: true);
    }

    [RelayCommand]
    private void InstallUpdate() => _updateService.InstallUpdate();

    [RelayCommand]
    private void OpenRepository() => OpenLink(AppInfo.RepositoryUrl);

    [RelayCommand]
    private void OpenDocumentation() => OpenLink(AppInfo.DocumentationUrl);

    /// <summary>
    /// Opens a link and, when the shell refuses it, writes the reason to the dialog's one status line. The visibility
    /// flag is raised with the text because the status text block is bound to it, and a dialog opened before any
    /// check has completed leaves the flag false.
    /// </summary>
    private void OpenLink(string url)
    {
        var result = _shellService.OpenUrl(url);
        if (!result.Success)
        {
            StatusText = $"Could not open link: {result.Error}";
            IsStatusVisible = true;
        }
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();

    public void Dispose() => _updateService.UpdateCheckCompleted -= OnUpdateCheckCompleted;

    private void OnUpdateCheckCompleted(object? sender, UpdateCheckCompletedEventArgs e)
    {
        _ = UiDispatcher.InvokeAsync(() => ApplyResult(e.Result));
    }

    private void ApplyResult(UpdateCheckResult? result)
    {
        if (result is null)
        {
            IsStatusVisible = false;
            return;
        }

        IsStatusVisible = true;
        if (result.ErrorMessage is { Length: > 0 } errorMessage)
        {
            // A check that never reached the feed is not an up-to-date app.
            StatusText = $"Could not check for updates: {errorMessage}";
            IsCheckButtonVisible = true;
            IsUpdateNowVisible = false;
        }
        else if (result.IsUpdateAvailable)
        {
            StatusText = result.Version is { } version
                             ? $"A new version ({version}) is available."
                             : "A new version is available.";
            IsCheckButtonVisible = false;
            IsUpdateNowVisible = true;
        }
        else
        {
            StatusText = "You're up to date.";
            IsCheckButtonVisible = true;
            IsUpdateNowVisible = false;
        }
    }
}
