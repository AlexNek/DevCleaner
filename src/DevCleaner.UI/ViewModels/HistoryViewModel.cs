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

    partial void OnSelectedRunChanged(HistoryRunViewModel? value)
    {
        LoadSelectedEntries(value);
    }

    /// <summary>Reloads the run index from the history store.</summary>
    [RelayCommand]
    public void Refresh()
    {
        var selectedId = SelectedRun?.Run.Id;
        Runs.Clear();
        foreach (var run in _historyHandler.LoadRuns())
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
    private void DeleteSelectedRun()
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

        _historyHandler.DeleteRun(runId);
        StatusMessage = $"Deleted history run '{runId}'.";
        Refresh();
    }

    [RelayCommand]
    private void ClearHistory()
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

        _historyHandler.Clear();
        StatusMessage = "Local cleanup history cleared.";
        Refresh();
    }

    [RelayCommand]
    private void ExportHtml()
    {
        Export(ReportFormat.Html, "Export HTML report", "cleanup-history.html", "HTML report (*.html)|*.html");
    }

    [RelayCommand]
    private void ExportCsv()
    {
        Export(ReportFormat.Csv, "Export CSV report", "cleanup-history.csv", "CSV report (*.csv)|*.csv");
    }

    private void Export(ReportFormat format, string title, string defaultFileName, string filter)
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

        var result = _historyHandler.ExportRun(SelectedRun.Run.Id, format, destination);
        StatusMessage = result.Success
            ? $"Exported run to '{destination}'."
            : $"Export failed: {result.Error}";
    }

    private void LoadSelectedEntries(HistoryRunViewModel? value)
    {
        SelectedEntries.Clear();
        if (value is null)
        {
            return;
        }

        var run = _historyHandler.LoadRun(value.Run.Id);
        if (run is null)
        {
            StatusMessage = $"Run '{value.Run.Id}' was not found on disk; refresh the list.";
            return;
        }

        foreach (var entry in run.Entries)
        {
            SelectedEntries.Add(new HistoryEntryRowViewModel(entry));
        }
    }
}
