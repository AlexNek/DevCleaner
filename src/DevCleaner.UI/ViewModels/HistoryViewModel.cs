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

    /// <summary>
    /// Bumped on every selection change. An entry load carries the value it started with and applies its result
    /// only while that value is still current, so a load that came back from a run the user has clicked past
    /// cannot append its entries a second time into the newer selection. Touched only on the UI thread.
    /// </summary>
    private int _selectionGeneration;

    /// <summary>
    /// Bumped when a refresh starts and as soon as a deletion or a clear starts. The refresh that read the index
    /// before the mutation then stands down instead of writing the deleted run back into the list. Touched only on
    /// the UI thread.
    /// </summary>
    private int _refreshGeneration;

    partial void OnSelectedRunChanged(HistoryRunViewModel? value)
    {
        var generation = ++_selectionGeneration;
        SelectedEntries.Clear();
        PendingSelectionLoad = LoadSelectedEntriesAsync(value, generation);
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
        var generation = ++_refreshGeneration;
        var runs = await _historyHandler.LoadRunsAsync().ConfigureAwait(true);
        if (generation != _refreshGeneration) return;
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

        // Invalidated before the write rather than after it: a refresh that read the index while this was running
        // holds a summary of a run that is about to stop existing, and applying it would put that run back.
        _refreshGeneration++;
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

        _refreshGeneration++;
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

    private async Task LoadSelectedEntriesAsync(HistoryRunViewModel? value, int generation)
    {
        if (value is null)
        {
            return;
        }

        var runId = value.Run.Id;
        var run = await _historyHandler.LoadRunAsync(runId).ConfigureAwait(true);
        // Compared by generation and not by reference: clicking away and back leaves SelectedRun holding the same
        // object, so a reference check let the abandoned first load append its entries beside the newer one's.
        if (generation != _selectionGeneration)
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
