using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>Display row for a cleanup run in the history index.</summary>
public sealed class HistoryRunViewModel
{
    public HistoryRunViewModel(HistoryRunSummary run)
    {
        Run = run;
    }

    /// <summary>The underlying run summary.</summary>
    public HistoryRunSummary Run { get; }

    public string StartedText => DisplayFormat.LocalTime(Run.StartedUtc);

    public string CompletedText => DisplayFormat.LocalTime(Run.CompletedUtc);

    public string ProfileText => Run.ProfileName ?? "—";

    public int EntryCount => Run.EntryCount;

    public string SizeText => DisplayFormat.Bytes(Run.TotalSizeBytes);

    public string OutcomeText =>
        $"Recycled {Run.RecycledCount}, Archived {Run.MovedCount}, Removed {Run.RemovedCount}, "
        + $"Skipped {Run.SkippedCount}, Failed {Run.FailedCount}, Cancelled {Run.CancelledCount}";
}
