using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// History view: runs list, selected run entries and the delete-run, clear-history and
/// HTML/CSV export actions. Everything stays local on the machine.
/// </summary>
public sealed partial class HistoryViewModel : ObservableObject
{
    private readonly HistoryHandler _historyHandler;
    private readonly IDialogService _dialogs;

    public HistoryViewModel(HistoryHandler historyHandler, IDialogService dialogs)
    {
        _historyHandler = historyHandler;
        _dialogs = dialogs;
    }

    public ObservableCollection<HistoryRunViewModel> Runs { get; } = [];

    public ObservableCollection<HistoryEntryRowViewModel> SelectedEntries { get; } = [];

    [ObservableProperty]
    private HistoryRunViewModel? _selectedRun;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>The in-flight load of the selected run's entries; completed when nothing is loading.</summary>
    public Task PendingSelectionLoad { get; private set; } = Task.CompletedTask;

    partial void OnSelectedRunChanged(HistoryRunViewModel? value)
    {
        SelectedEntries.Clear();
        PendingSelectionLoad = LoadSelectedEntriesAsync(value);
    }

    /// <summary>
    /// Reloads the run index on the calling thread. Reached only through the retained synchronous startup pair
    /// (plan D3); every other caller uses <see cref="RefreshAsync"/>.
    /// </summary>
    public void RefreshForStartup() => ApplyRuns(_historyHandler.LoadRuns());

    /// <summary>Reloads the run index from the history store off the calling thread.</summary>
    [RelayCommand]
    public async Task RefreshAsync()
    {
        var runs = await _historyHandler.LoadRunsAsync().ConfigureAwait(true);
        ApplyRuns(runs);
        await PendingSelectionLoad.ConfigureAwait(true);
    }

    private void ApplyRuns(IReadOnlyList<HistoryRunSummary> runs)
    {
        var selectedId = SelectedRun?.Run.Id;
        Runs.Clear();
        foreach (var run in runs)
        {
            Runs.Add(new HistoryRunViewModel(run));
        }

        SelectedRun = Runs.FirstOrDefault(run => string.Equals(run.Run.Id, selectedId, StringComparison.OrdinalIgnoreCase))
            ?? Runs.FirstOrDefault();
        if (SelectedRun is null)
        {
            SelectedEntries.Clear();
        }
    }

    [RelayCommand]
    private async Task DeleteSelectedRunAsync()
    {
        if (SelectedRun is null)
        {
            StatusMessage = "Select a history run to delete.";
            return;
        }

        var runId = SelectedRun.Run.Id;
        if (!_dialogs.Confirm("Delete history run", $"Delete the history record '{runId}'? Files on disk are not affected."))
        {
            return;
        }

        await _historyHandler.DeleteRunAsync(runId).ConfigureAwait(true);
        StatusMessage = $"Deleted history run '{runId}'.";
        await RefreshAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task ClearHistoryAsync()
    {
        if (Runs.Count == 0)
        {
            StatusMessage = "History is already empty.";
            return;
        }

        if (!_dialogs.Confirm("Clear history", $"Remove all {Runs.Count} cleanup runs from local history? This cannot be undone."))
        {
            return;
        }

        await _historyHandler.ClearAsync().ConfigureAwait(true);
        StatusMessage = "Local cleanup history cleared.";
        await RefreshAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private Task ExportHtmlAsync()
        => ExportAsync(ReportFormat.Html, "Export HTML report", "cleanup-history.html", "HTML report (*.html)|*.html");

    [RelayCommand]
    private Task ExportCsvAsync()
        => ExportAsync(ReportFormat.Csv, "Export CSV report", "cleanup-history.csv", "CSV report (*.csv)|*.csv");

    private async Task ExportAsync(ReportFormat format, string title, string defaultFileName, string filter)
    {
        if (SelectedRun is null)
        {
            StatusMessage = "Select a history run to export.";
            return;
        }

        var destination = _dialogs.PickSaveFile(title, defaultFileName, filter);
        if (destination is null)
        {
            return;
        }

        var runId = SelectedRun.Run.Id;
        var result = await _historyHandler.ExportRunAsync(runId, format, destination).ConfigureAwait(true);
        StatusMessage = result.Success
            ? $"Exported run to '{destination}'."
            : $"Export failed: {result.Error}";
    }

    private async Task LoadSelectedEntriesAsync(HistoryRunViewModel? value)
    {
        if (value is null)
        {
            return;
        }

        var runId = value.Run.Id;
        var run = await _historyHandler.LoadRunAsync(runId).ConfigureAwait(true);
        if (!ReferenceEquals(SelectedRun, value))
        {
            return;
        }

        if (run is null)
        {
            StatusMessage = $"Run '{runId}' was not found on disk; refresh the list.";
            return;
        }

        foreach (var entry in run.Entries)
        {
            SelectedEntries.Add(new HistoryEntryRowViewModel(entry));
        }
    }
}
