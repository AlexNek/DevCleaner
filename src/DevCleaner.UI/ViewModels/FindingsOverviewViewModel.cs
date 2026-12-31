using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Findings overview state: the folder tree with rollups, global KPI totals, the selected
/// group's header and the throttled rebuild policy for incremental scan upserts. The tree
/// construction lives in <see cref="FindingsGroupTree"/> and the totals/header/chips in
/// <see cref="FindingsRollup"/>; this class owns the bound surface and delegates to them.
/// </summary>
public sealed class FindingsOverviewViewModel : ObservableObject
{
    /// <summary>Title of the root node that shows every finding.</summary>
    public const string AllTitle = "All findings";

    /// <summary>At or below this row count every inserted row rebuilds the tree immediately.</summary>
    public const int AlwaysRebuildRowLimit = 200;

    /// <summary>Above the row limit the tree rebuilds after this many inserted rows.</summary>
    public const int IncrementalRebuildThreshold = 100;

    private readonly Func<int> _ageThresholdDays;
    private readonly FindingsGroupTree _tree;
    private readonly FindingsRollup _rollup;
    private bool _isWarningsExpanded;

    public FindingsOverviewViewModel(Action selectionChanged, Func<int>? ageThresholdDays = null)
    {
        _ageThresholdDays = ageThresholdDays ?? (() => 0);
        _rollup = new FindingsRollup(this);
        _tree = new FindingsGroupTree(this, selectionChanged);
    }

    public ObservableCollection<FindingGroupViewModel> Nodes { get; } = [];

    /// <summary>Warning category chips for the selected group (first two when collapsed, all when expanded).</summary>
    public ObservableCollection<WarningCategoryViewModel> WarningCategories { get; } = [];

    public FindingGroupViewModel? SelectedGroup { get; internal set; }

    public string TotalCountText { get; internal set; } = "0";

    public string TotalSizeText { get; internal set; } = "0 B";

    public string EligibleCountText { get; internal set; } = "0";

    public string EligibleSizeText { get; internal set; } = "0 B";

    public string MarkedCountText { get; internal set; } = "0";

    public string MarkedSizeText { get; internal set; } = "0 B";

    public string StaleCountText { get; internal set; } = "0";

    public string StaleSizeText { get; internal set; } = "0 B";

    /// <summary>Self-explanatory KPI label, e.g. "STALE — NOT MODIFIED 3+ YEARS".</summary>
    public string StaleLabelText
    {
        get
        {
            var days = _ageThresholdDays();
            return days > 0
                ? $"STALE — NOT MODIFIED {DisplayFormat.AgeThreshold(days).ToUpperInvariant()}"
                : "STALE — OFF";
        }
    }

    /// <summary>Tooltip explaining which findings count as eligible and what Mark all eligible does.</summary>
    public string EligibleToolTipText =>
        "Eligible: confirmed, fully measured, not blocked by protected content or a reparse point, still discovered, "
        + "and suggested for Recycle Bin or Move to Archive. 'Mark all eligible' only sets the suggested decision on "
        + "these; findings with no automatic suggestion (for example Keep-suggested NuGet packages) stay at Keep until "
        + "you decide — use the Decision filter to review them.";

    /// <summary>Tooltip explaining the marked-for-action KPI.</summary>
    public string MarkedToolTipText =>
        "Marked for action: the decision is Move to Archive, Recycle Bin or Delete permanently. "
        + "Nothing is moved or deleted until you preview and confirm 'Clean up marked…'. "
        + "Rows selected in the findings table are a separate, temporary selection.";

    /// <summary>Tooltip explaining what stale means, where the threshold comes from and how it affects suggestions.</summary>
    public string StaleToolTipText
    {
        get
        {
            var days = _ageThresholdDays();
            return days > 0
                ? $"Stale: the newest file in the folder has not been modified for {DisplayFormat.AgeThreshold(days)} "
                  + $"({days} days). The threshold is 'Age threshold (days)' "
                  + "in the profile or Settings; 0 turns staleness off. Stale non-build folders are suggested for Archive instead of Recycle."
                : "Staleness is off because the age threshold is 0. Set 'Age threshold (days)' in the profile or Settings "
                  + "to mark folders that have not been modified for a long time.";
        }
    }

    public string SelectedTitle { get; internal set; } = AllTitle;

    public string SelectedSummary { get; internal set; } = "No findings yet. Run Scan to discover candidates.";

    public string SelectedWarningsText { get; internal set; } = string.Empty;

    public bool HasSelectedWarnings => SelectedWarningsText.Length > 0;

    public bool HasMoreWarnings { get; internal set; }

    /// <summary>True when a warning category chip is filtering the findings table.</summary>
    public bool HasActiveWarningFilter => ActiveWarningFilterKey.Length > 0;

    /// <summary>Human-readable description of the active warning filter.</summary>
    public string ActiveWarningFilterText { get; internal set; } = string.Empty;

    /// <summary>True when the banner reveals every warning category chip of the group.</summary>
    public bool IsWarningsExpanded
    {
        get => _isWarningsExpanded;
        set
        {
            if (_isWarningsExpanded == value)
            {
                return;
            }

            _isWarningsExpanded = value;
            OnPropertyChanged();
            _rollup.RefreshVisibleWarningCategories();
        }
    }

    /// <summary>Highlights the chip matching the active warning filter category.</summary>
    public void SetActiveWarningFilter(string key)
    {
        var normalized = key ?? string.Empty;
        if (string.Equals(ActiveWarningFilterKey, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ActiveWarningFilterKey = normalized;
        _rollup.UpdateActiveWarningState();
    }

    public bool InScope(FindingRowViewModel row) => _tree.InScope(row);

    public void Rebuild(IReadOnlyList<FindingRowViewModel> rows) => _tree.Rebuild(rows);

    /// <summary>Called after one row was added or replaced; returns true when the tree was rebuilt.</summary>
    public bool NotifyRowsChanged(IReadOnlyList<FindingRowViewModel> rows) => _tree.NotifyRowsChanged(rows);

    /// <summary>Recomputes rollups, totals and the header without rebuilding the tree.</summary>
    public void RefreshRollups() => _tree.RefreshRollups();

    internal FindingGroupViewModel? Root { get; set; }

    internal string SelectedPath { get; set; } = string.Empty;

    internal string ActiveWarningFilterKey { get; set; } = string.Empty;

    internal bool WarningsExpandedFlag { get => _isWarningsExpanded; set => _isWarningsExpanded = value; }

    internal FindingsRollup Rollup => _rollup;

    internal void RaiseAll() => OnPropertyChanged(string.Empty);

    internal void Notify(string propertyName) => OnPropertyChanged(propertyName);
}
