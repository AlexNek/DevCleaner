namespace DevCleaner.Domain;

/// <summary>
/// Stores cleanup history: one JSON-lines file per run and a companion index.
/// </summary>
public interface IHistoryStore
{
    /// <summary>Appends a run and prunes the oldest runs beyond the retention count.</summary>
    void AppendRun(CleanupRunRecord run, int retentionRuns);

    /// <summary>Loads the run index, newest first.</summary>
    IReadOnlyList<HistoryRunSummary> LoadIndex();

    /// <summary>Loads a full run by identifier, or null when missing.</summary>
    CleanupRunRecord? LoadRun(string runId);

    /// <summary>Deletes a single run file and its index entry.</summary>
    void DeleteRun(string runId);

    /// <summary>Deletes all runs and the index.</summary>
    void Clear();
}
