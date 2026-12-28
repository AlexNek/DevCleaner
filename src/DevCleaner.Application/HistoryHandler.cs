using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// History workflow: lists runs, deletes a single run, clears all history and exports a run
/// report as HTML or CSV to a user-selected local path.
/// </summary>
public sealed class HistoryHandler
{
    private readonly IHistoryStore _historyStore;
    private readonly IReportExporter _reportExporter;

    public HistoryHandler(IHistoryStore historyStore, IReportExporter reportExporter)
    {
        _historyStore = historyStore;
        _reportExporter = reportExporter;
    }

    /// <summary>Loads the run index, newest first.</summary>
    public IReadOnlyList<HistoryRunSummary> LoadRuns()
    {
        return _historyStore.LoadIndex();
    }

    /// <summary>Loads a full run by identifier, or null when the run no longer exists.</summary>
    public CleanupRunRecord? LoadRun(string runId)
    {
        return _historyStore.LoadRun(runId);
    }

    /// <summary>Deletes one run and its index entry.</summary>
    public void DeleteRun(string runId)
    {
        _historyStore.DeleteRun(runId);
    }

    /// <summary>Removes all history runs.</summary>
    public void Clear()
    {
        _historyStore.Clear();
    }

    /// <summary>Exports a run to a local HTML or CSV file; never uploads or syncs anything.</summary>
    public OperationResult ExportRun(string runId, ReportFormat format, string destinationPath)
    {
        var run = _historyStore.LoadRun(runId);
        if (run is null)
        {
            return OperationResult.Fail($"Run '{runId}' was not found in history.");
        }

        return _reportExporter.Export(run, format, destinationPath);
    }
}
