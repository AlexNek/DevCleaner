using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>Display row for one recorded history entry.</summary>
public sealed class HistoryEntryRowViewModel
{
    public HistoryEntryRowViewModel(HistoryEntry entry)
    {
        Entry = entry;
    }

    /// <summary>The underlying history entry.</summary>
    public HistoryEntry Entry { get; }

    public string TimeText => DisplayFormat.LocalTime(Entry.TimestampUtc);

    public string RootPath => Entry.RootPath;

    public string CandidatePath => Entry.CandidatePath;

    public string SourceName => Entry.SourceName;

    public string DecisionText => DisplayFormat.DecisionLabel(Entry.Decision);

    public string OutcomeText => DisplayFormat.OutcomeLabel(Entry.Outcome);

    public string SizeText => DisplayFormat.Bytes(Entry.SizeBytes);

    public string FileCountText => Entry.FileCount.ToString();

    public string NotesText
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Entry.ArchiveDestination))
            {
                return $"→ {Entry.ArchiveDestination}";
            }

            return Entry.FailureReason ?? string.Empty;
        }
    }
}
