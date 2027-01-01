using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>General application settings: default age threshold, default archive directory, discovery session directory and history retention.</summary>
public sealed partial class GeneralSettingsViewModel : ObservableObject
{
    private readonly SettingsHandler _settingsHandler;
    private readonly IDialogService _dialogs;
    private UserSettings _loadedSettings = new();

    public GeneralSettingsViewModel(SettingsHandler settingsHandler, IDialogService dialogs)
    {
        _settingsHandler = settingsHandler;
        _dialogs = dialogs;
    }

    [ObservableProperty]
    private string _ageThresholdDaysText = string.Empty;

    [ObservableProperty]
    private string _defaultArchiveDirectory = string.Empty;

    [ObservableProperty]
    private string _historyRetentionRunsText = string.Empty;

    [ObservableProperty]
    private string _discoverySessionDirectory = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>
    /// The settings write the last Save started, or a completed task when nothing is pending. Closing the settings
    /// dialog does not wait on persistence, but the caller that reloads the settings right after it does have to:
    /// reading them before this write lands shows the values the user just changed as unchanged. Completion only —
    /// a write that fails is reported by the Save command that ran it.
    /// </summary>
    public Task PendingSave { get; private set; } = Task.CompletedTask;

    /// <summary>Copies settings into the editable fields.</summary>
    public void Load(UserSettings settings)
    {
        _loadedSettings = settings;
        AgeThresholdDaysText = settings.AgeThresholdDays.ToString(CultureInfo.CurrentCulture);
        DefaultArchiveDirectory = settings.DefaultArchiveDirectory ?? string.Empty;
        HistoryRetentionRunsText = settings.HistoryRetentionRuns.ToString(CultureInfo.CurrentCulture);
        DiscoverySessionDirectory = settings.DiscoverySessionDirectory ?? string.Empty;
        StatusMessage = string.Empty;
    }

    [RelayCommand]
    private void BrowseArchive()
    {
        var picked = _dialogs.PickFolder(string.IsNullOrWhiteSpace(DefaultArchiveDirectory) ? null : DefaultArchiveDirectory);
        if (picked is not null)
        {
            DefaultArchiveDirectory = picked;
        }
    }

    [RelayCommand]
    private void BrowseSessions()
    {
        var picked = _dialogs.PickFolder(string.IsNullOrWhiteSpace(DiscoverySessionDirectory) ? null : DiscoverySessionDirectory);
        if (picked is not null)
        {
            DiscoverySessionDirectory = picked;
        }
    }

    [RelayCommand]
    private Task SaveAsync()
    {
        var write = SaveCoreAsync();
        PendingSave = write.ContinueWith(static _ => { }, TaskScheduler.Default);
        return write;
    }

    private async Task SaveCoreAsync()
    {
        if (!int.TryParse(AgeThresholdDaysText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var age) || age < 0)
        {
            StatusMessage = "Age threshold must be a whole number of days (0 disables staleness).";
            return;
        }

        if (!int.TryParse(HistoryRetentionRunsText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var retention)
            || retention < 1)
        {
            StatusMessage = "History retention must be at least 1 run.";
            return;
        }

        var archive = string.IsNullOrWhiteSpace(DefaultArchiveDirectory) ? null : PathText.Normalize(DefaultArchiveDirectory);
        if (archive is not null && !PathText.IsAbsolute(archive))
        {
            StatusMessage = "Default archive directory must be an absolute path.";
            return;
        }

        var sessions = string.IsNullOrWhiteSpace(DiscoverySessionDirectory) ? null : PathText.Normalize(DiscoverySessionDirectory);
        if (sessions is not null && !PathText.IsAbsolute(sessions))
        {
            StatusMessage = "Discovery session directory must be an absolute path.";
            return;
        }

        // One read-modify-write under the handler's update gate: the template-visibility tab writes the same
        // record, and reading it ourselves here would let the two saves each start from the pre-save record and
        // drop the other tab's fields.
        _loadedSettings = await _settingsHandler.UpdateAsync(latest => latest with
        {
            AgeThresholdDays = age,
            DefaultArchiveDirectory = archive,
            HistoryRetentionRuns = retention,
            DiscoverySessionDirectory = sessions,
        }).ConfigureAwait(true);
        StatusMessage = "Settings saved.";
    }
}
