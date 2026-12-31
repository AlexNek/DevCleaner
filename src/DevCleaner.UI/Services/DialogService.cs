using System.Windows;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.ViewModels;
using DevCleaner.UI.Views;
using Microsoft.Win32;

namespace DevCleaner.UI.Services;

/// <summary>WPF implementation of the dialog boundary: pickers, confirmations, message boxes and modal windows.</summary>
public sealed class DialogService : IDialogService
{
    private readonly IUpdateService _updateService;
    private readonly IShellService _shellService;

    public DialogService(IUpdateService updateService, IShellService shellService)
    {
        _updateService = updateService;
        _shellService = shellService;
    }

    private static Window? MainWindowOwner => System.Windows.Application.Current?.MainWindow;

    public string? PickFolder(string? initialDirectory = null)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select folder",
        };
        if (!string.IsNullOrWhiteSpace(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        var owner = MainWindowOwner;
        var result = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return result == true ? dialog.FolderName : null;
    }

    public string? PickSaveFile(string title, string defaultFileName, string filter)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = defaultFileName,
            Filter = filter,
            OverwritePrompt = true,
        };
        var owner = MainWindowOwner;
        var result = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return result == true ? dialog.FileName : null;
    }

    public bool Confirm(string title, string message)
    {
        return ShowMessageBox(title, message, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    public CleanupConfirmationResult ConfirmCleanup(CleanupConfirmation confirmation)
    {
        var window = new CleanupConfirmationWindow
        {
            DataContext = new CleanupConfirmationViewModel(confirmation),
            Owner = MainWindowOwner,
        };
        window.ShowDialog();
        return window.Result;
    }

    public void ShowInvestigation(InvestigationViewModel viewModel)
    {
        var window = new InvestigationWindow
        {
            DataContext = viewModel,
            Owner = MainWindowOwner,
        };
        window.ShowDialog();
    }

    public void ShowSettings(SettingsViewModel viewModel)
    {
        var window = new SettingsWindow
        {
            DataContext = viewModel,
            Owner = MainWindowOwner,
        };
        window.ShowDialog();
    }

    public void ShowProfileEditor(ProfileEditorViewModel viewModel)
    {
        var window = new ProfileEditorWindow
        {
            DataContext = viewModel,
            Owner = MainWindowOwner,
        };
        void OnCloseRequested() => window.Close();
        viewModel.CloseRequested += OnCloseRequested;
        try
        {
            window.ShowDialog();
        }
        finally
        {
            viewModel.CloseRequested -= OnCloseRequested;
        }
    }

    public void ShowAbout()
    {
        var window = new AboutDialog(new AboutDialogViewModel(_updateService, _shellService))
        {
            Owner = MainWindowOwner,
        };
        window.ShowDialog();
    }

    public void ShowMessage(string title, string message)
    {
        ShowMessageBox(title, message, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static MessageBoxResult ShowMessageBox(string title, string message, MessageBoxButton button, MessageBoxImage image)
    {
        var owner = MainWindowOwner;
        return owner is null
            ? MessageBox.Show(message, title, button, image)
            : MessageBox.Show(owner, message, title, button, image);
    }
}
