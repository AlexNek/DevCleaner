using DevCleaner.Application;
using DevCleaner.UI.Services;
using DevCleaner.UI.ViewModels;

namespace DevCleaner.UI.Test.Fakes;

public sealed class FakeDialogService : IDialogService
{
    public string? FolderToPick { get; set; }

    public List<string?> PickFolderInitials { get; } = [];

    public string? SaveFilePath { get; set; }

    public Queue<string?> SaveFileResults { get; } = new();

    public List<(string Title, string DefaultFileName, string Filter)> SaveFileRequests { get; } = [];

    public bool ConfirmResult { get; set; } = true;

    public List<(string Title, string Message)> Confirmations { get; } = [];

    public CleanupConfirmationResult CleanupResult { get; set; } = new(false, false);

    public List<CleanupConfirmation> CleanupConfirmations { get; } = [];

    public List<InvestigationViewModel> Investigations { get; } = [];

    public List<SettingsViewModel> SettingsWindows { get; } = [];

    public List<ProfileEditorViewModel> ProfileEditorWindows { get; } = [];

    public List<(string Title, string Message)> Messages { get; } = [];

    public int AboutShownCount { get; private set; }

    public Action<SettingsViewModel>? OnShowSettings { get; set; }

    public string? PickFolder(string? initialDirectory = null)
    {
        PickFolderInitials.Add(initialDirectory);
        return FolderToPick;
    }

    public string? PickSaveFile(string title, string defaultFileName, string filter)
    {
        SaveFileRequests.Add((title, defaultFileName, filter));
        return SaveFileResults.Count > 0 ? SaveFileResults.Dequeue() : SaveFilePath;
    }

    public bool Confirm(string title, string message)
    {
        Confirmations.Add((title, message));
        return ConfirmResult;
    }

    public CleanupConfirmationResult ConfirmCleanup(CleanupConfirmation confirmation)
    {
        CleanupConfirmations.Add(confirmation);
        return CleanupResult;
    }

    public void ShowInvestigation(InvestigationViewModel viewModel)
    {
        Investigations.Add(viewModel);
    }

    public void ShowSettings(SettingsViewModel viewModel)
    {
        SettingsWindows.Add(viewModel);
        OnShowSettings?.Invoke(viewModel);
    }

    public void ShowProfileEditor(ProfileEditorViewModel viewModel)
    {
        ProfileEditorWindows.Add(viewModel);
    }

    public void ShowMessage(string title, string message)
    {
        Messages.Add((title, message));
    }

    public void ShowAbout()
    {
        AboutShownCount++;
    }
}
