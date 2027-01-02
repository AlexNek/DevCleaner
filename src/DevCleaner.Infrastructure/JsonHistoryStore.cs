using System.IO;
using System.Text;
using System.Text.Json;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Local cleanup history: one JSON-lines file per run (a header line followed by one line
/// per entry) plus a companion index.json. Retention prunes the oldest runs first. All files
/// stay local; I/O errors are logged, never thrown.
/// </summary>
public sealed class JsonHistoryStore : IHistoryStore
{
    private const string IndexFileName = "index.json";
    private const int DefaultRetentionRuns = 200;

    /// <summary>
    /// Held across every operation that reads the index and writes it back (an append, a single-run
    /// delete, a clear). The store is one singleton and the history workflows reach it on pool threads,
    /// so two mutations could otherwise interleave their read and their write: the older index snapshot
    /// then lands last and lists runs whose files the other mutation has already removed — rows that
    /// cannot be opened or exported and that survive a restart (refactors/05 review pass 10).
    /// Index reads take the same gate: a read holds index.json open for reading only, which refuses the delete
    /// access the atomic replacement needs, so a write that lands beside an open read fails and is dropped —
    /// leaving the row the gate exists to prevent (refactors/05 review pass 17). The lock is reentrant, so the
    /// reads the mutations below make from inside it cost nothing extra.
    /// </summary>
    private readonly object _indexGate = new();

    private readonly string _historyDirectory;
    private readonly ILogger _logger;

    public JsonHistoryStore(string historyDirectory, ILogger logger)
    {
        _historyDirectory = historyDirectory;
        _logger = logger;
    }

    private string IndexPath => Path.Combine(_historyDirectory, IndexFileName);

    public void AppendRun(CleanupRunRecord run, int retentionRuns)
    {
        ArgumentNullException.ThrowIfNull(run);
        lock (_indexGate)
        {
            try
            {
                Directory.CreateDirectory(_historyDirectory);
                WriteRunFile(run);
                var index = LoadIndex().ToList();
                index.RemoveAll(summary => string.Equals(summary.Id, run.Id, StringComparison.OrdinalIgnoreCase));
                index.Insert(0, Summarize(run));
                index = index.OrderByDescending(summary => summary.StartedUtc).ToList();
                var retention = retentionRuns <= 0 ? DefaultRetentionRuns : retentionRuns;
                while (index.Count > retention)
                {
                    var oldest = index[^1];
                    index.RemoveAt(index.Count - 1);
                    DeleteRunFile(oldest.Id);
                }

                JsonFileHelper.TryWrite(IndexPath, index, _logger);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Could not append cleanup run {RunId} to history", run.Id);
            }
        }
    }

    public IReadOnlyList<HistoryRunSummary> LoadIndex()
    {
        lock (_indexGate)
        {
            var index = JsonFileHelper.TryRead<List<HistoryRunSummary>>(IndexPath, _logger) ?? [];
            return index.OrderByDescending(summary => summary.StartedUtc).ToList();
        }
    }

    public CleanupRunRecord? LoadRun(string runId)
    {
        var path = RunFilePath(runId);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            var headerLine = lines.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line));
            if (headerLine is null)
            {
                _logger.LogWarning("History run file {FilePath} is empty", path);
                return null;
            }

            var header = JsonSerializer.Deserialize<HistoryRunHeader>(headerLine, JsonFileHelper.ReadOptions);
            if (header is null)
            {
                return null;
            }

            return ToRecord(header, ReadEntries(lines, path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex, "Could not read history run {RunId}", runId);
            return null;
        }
    }

    /// <summary>Reads every entry line after the header, skipping blank lines and malformed JSON.</summary>
    private List<HistoryEntry> ReadEntries(string[] lines, string path)
    {
        var entries = new List<HistoryEntry>();
        foreach (var line in lines.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                var entry = JsonSerializer.Deserialize<HistoryEntry>(line, JsonFileHelper.ReadOptions);
                if (entry is not null)
                {
                    entries.Add(entry);
                }
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Skipping malformed history entry in {FilePath}", path);
            }
        }

        return entries;
    }

    private static CleanupRunRecord ToRecord(HistoryRunHeader header, List<HistoryEntry> entries)
    {
        return new CleanupRunRecord
        {
            Id = header.Id,
            StartedUtc = header.StartedUtc,
            CompletedUtc = header.CompletedUtc,
            ProfileName = header.ProfileName,
            Entries = entries,
        };
    }

    public void DeleteRun(string runId)
    {
        lock (_indexGate)
        {
            var index = LoadIndex().Where(summary => !string.Equals(summary.Id, runId, StringComparison.OrdinalIgnoreCase)).ToList();
            DeleteRunFile(runId);
            JsonFileHelper.TryWrite(IndexPath, index, _logger);
        }
    }

    public void Clear()
    {
        lock (_indexGate)
        {
            try
            {
                if (Directory.Exists(_historyDirectory))
                {
                    foreach (var file in Directory.EnumerateFiles(_historyDirectory, "*.jsonl"))
                    {
                        File.Delete(file);
                    }
                }

                if (File.Exists(IndexPath))
                {
                    File.Delete(IndexPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Could not clear history directory {Directory}", _historyDirectory);
            }
        }
    }

    private void WriteRunFile(CleanupRunRecord run)
    {
        var path = RunFilePath(run.Id);
        var lines = new List<string>(run.Entries.Count + 1);
        var header = new HistoryRunHeader
        {
            Kind = "run",
            Id = run.Id,
            StartedUtc = run.StartedUtc,
            CompletedUtc = run.CompletedUtc,
            ProfileName = run.ProfileName,
        };
        lines.Add(JsonSerializer.Serialize(header, JsonFileHelper.CompactWriteOptions));
        foreach (var entry in run.Entries)
        {
            lines.Add(JsonSerializer.Serialize(entry, JsonFileHelper.CompactWriteOptions));
        }

        // Same bytes as before, staged through a temp file so a crash or a full disk mid-write cannot
        // leave a truncated run whose header or entries LoadRun would silently drop (refactors/05 D5).
        var tempPath = path + ".tmp";
        try
        {
            File.WriteAllLines(tempPath, lines, Encoding.UTF8);
            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    /// <summary>Best-effort removal of a staged run file so a failed write leaves no litter.</summary>
    private void TryDeleteTempFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not delete staged history run file {FilePath}", tempPath);
        }
    }

    private void DeleteRunFile(string runId)
    {
        try
        {
            var path = RunFilePath(runId);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not delete history run file for {RunId}", runId);
        }
    }

    private string RunFilePath(string runId)
    {
        return Path.Combine(_historyDirectory, JsonFileHelper.GetSafeFileStem(runId) + ".jsonl");
    }

    private static HistoryRunSummary Summarize(CleanupRunRecord run)
    {
        return new HistoryRunSummary
        {
            Id = run.Id,
            StartedUtc = run.StartedUtc,
            CompletedUtc = run.CompletedUtc,
            ProfileName = run.ProfileName,
            EntryCount = run.Entries.Count,
            RecycledCount = run.Entries.Count(entry => entry.Outcome == ActionOutcome.Recycled),
            MovedCount = run.Entries.Count(entry => entry.Outcome == ActionOutcome.Moved),
            RemovedCount = run.Entries.Count(entry => entry.Outcome == ActionOutcome.Removed),
            SkippedCount = run.Entries.Count(entry => entry.Outcome == ActionOutcome.Skipped),
            FailedCount = run.Entries.Count(entry => entry.Outcome == ActionOutcome.Failed),
            CancelledCount = run.Entries.Count(entry => entry.Outcome == ActionOutcome.Cancelled),
            TotalSizeBytes = run.Entries.Sum(entry => entry.SizeBytes),
        };
    }
}
