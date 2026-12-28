using DevCleaner.Application;
using DevCleaner.UI.ViewModels;

namespace DevCleaner.UI.Services;

/// <summary>UI dialog boundary: pickers, confirmations, message boxes and modal windows.</summary>
public interface IDialogService
{
    /// <summary>Prompts for a folder path; returns null when cancelled.</summary>
    string? PickFolder(string? initialDirectory = null);

    /// <summary>Prompts for a save file path; returns null when cancelled.</summary>
    string? PickSaveFile(string title, string defaultFileName, string filter);

    /// <summary>Asks a yes/no confirmation question.</summary>
    bool Confirm(string title, string message);

    /// <summary>Shows the single cleanup confirmation with action breakdown and permanent-deletion acknowledgment.</summary>
    CleanupConfirmationResult ConfirmCleanup(CleanupConfirmation confirmation);

    /// <summary>Shows the investigation window for a finding.</summary>
    void ShowInvestigation(InvestigationViewModel viewModel);

    /// <summary>Shows the settings window (general settings, templates and custom rules).</summary>
    void ShowSettings(SettingsViewModel viewModel);

    /// <summary>Shows the modal profile editor (name, roots, templates, custom rules, exclusions and archive).</summary>
    void ShowProfileEditor(ProfileEditorViewModel viewModel);

    /// <summary>Shows the About dialog with version, project link and update check.</summary>
    void ShowAbout();

    /// <summary>Shows an informational message.</summary>
    void ShowMessage(string title, string message);
}
