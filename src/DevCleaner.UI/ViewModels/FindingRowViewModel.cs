using CommunityToolkit.Mvvm.ComponentModel;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>Display row for one finding, with formatted fields and an editable decision.</summary>
public sealed class FindingRowViewModel : ObservableObject
{
    private readonly Action<FindingRowViewModel, CleanupDecision> _onDecisionChanged;
    private readonly Func<Finding, bool> _isStale;

    public FindingRowViewModel(
        Finding finding,
        Func<Finding, bool> isStale,
        Action<FindingRowViewModel, CleanupDecision> onDecisionChanged)
    {
        Finding = finding;
        _isStale = isStale;
        _onDecisionChanged = onDecisionChanged;
    }

    /// <summary>The underlying domain finding.</summary>
    public Finding Finding { get; private set; }

    public string Path => Finding.Path;

    public string RootPath => Finding.RootPath;

    public string ProjectText => Finding.ProjectPath ?? "—";

    public string TemplateName => Finding.TemplateName;

    public string MatchText => Finding.IsConfirmed
        ? Finding.MarkerMatched is null ? "Self-confirming" : $"Confirmed ({Finding.MarkerMatched})"
        : "Unconfirmed";

    public long? SizeBytes => Finding.SizeBytes;

    public string SizeText
    {
        get
        {
            var size = DisplayFormat.Bytes(Finding.SizeBytes);
            if (!Finding.IsFullyAnalyzed)
            {
                size += " (measuring…)";
            }

            if (Finding.SizeIsIncomplete)
            {
                size += " (lower bound)";
            }

            return size;
        }
    }

    public int? FileCount => Finding.FileCount;

    public string FileCountText => Finding.FileCount?.ToString("N0") ?? "—";

    public DateTime? LastWriteUtc => Finding.LastWriteUtc;

    public string AgeText => DisplayFormat.Age(Finding.LastWriteUtc, DateTime.UtcNow);

    public bool IsStale => _isStale(Finding);

    public string WarningsText => Finding.Warnings.Count == 0 ? string.Empty : string.Join(" | ", Finding.Warnings);

    /// <summary>Number of warnings on this finding, shown as a row indicator.</summary>
    public int WarningCount => Finding.Warnings.Count(warning => !string.IsNullOrWhiteSpace(warning));

    /// <summary>Compact row warning indicator text; empty when the finding has no warnings.</summary>
    public string WarningsBadgeText => WarningCount switch
    {
        0 => string.Empty,
        1 => "1 warning",
        _ => $"{WarningCount} warnings",
    };

    public string NotesText
    {
        get
        {
            var parts = new List<string>();
            if (Finding.IsNested)
            {
                parts.Add($"Nested inside '{Finding.ParentCandidatePath}'.");
            }

            if (!string.IsNullOrWhiteSpace(Finding.FailureReason))
            {
                parts.Add(Finding.FailureReason);
            }

            return string.Join(" ", parts);
        }
    }

    public CleanupDecision SuggestedDecision => Finding.SuggestedDecision;

    public string DecisionText => DisplayFormat.DecisionLabel(Finding.Decision);

    public string SuggestedText => DisplayFormat.DecisionLabel(Finding.SuggestedDecision);

    public FindingStatus Status => Finding.Status;

    /// <summary>True when the row is counted as marked for action in summaries and rollups.</summary>
    public bool IsMarkedForAction =>
        DecisionPolicy.IsActDecision(Finding.Decision) && Finding.Status == FindingStatus.Discovered;

    public string StatusText => Finding.Status == FindingStatus.Inaccessible && Finding.FailureReason is not null
        ? $"{DisplayFormat.StatusLabel(Finding.Status)} ({Finding.FailureReason})"
        : DisplayFormat.StatusLabel(Finding.Status);

    /// <summary>User-selected decision; the change is routed through the findings view model.</summary>
    public CleanupDecision Decision
    {
        get => Finding.Decision;
        set
        {
            if (value == Finding.Decision)
            {
                return;
            }

            _onDecisionChanged(this, value);
            OnPropertyChanged();
        }
    }

    /// <summary>Replaces the finding and refreshes every bound property.</summary>
    public void UpdateFinding(Finding finding)
    {
        Finding = finding;
        OnPropertyChanged(string.Empty);
    }

    /// <summary>Refreshes bindings without changing the finding.</summary>
    public void NotifyChanged()
    {
        OnPropertyChanged(string.Empty);
    }
}
