using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Findings overview state: the folder tree with rollups, global KPI totals, the selected
/// group's header and the throttled rebuild policy for incremental scan upserts.
/// </summary>
public sealed class FindingsOverviewViewModel : ObservableObject
{
    /// <summary>Title of the root node that shows every finding.</summary>
    public const string AllTitle = "All findings";

    /// <summary>At or below this row count every inserted row rebuilds the tree immediately.</summary>
    public const int AlwaysRebuildRowLimit = 200;

    /// <summary>Above the row limit the tree rebuilds after this many inserted rows.</summary>
    public const int IncrementalRebuildThreshold = 100;

    private readonly Action _selectionChanged;
    private readonly Func<int> _ageThresholdDays;
    private readonly HashSet<string> _expandedPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _knownPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<WarningCategoryViewModel> _allWarningCategories = [];
    private FindingGroupViewModel? _root;
    private string _selectedPath = string.Empty;
    private string _activeWarningFilter = string.Empty;
    private bool _syncing;
    private bool _isWarningsExpanded;
    private int _rowsSinceRebuild;

    public FindingsOverviewViewModel(Action selectionChanged, Func<int>? ageThresholdDays = null)
    {
        _selectionChanged = selectionChanged;
        _ageThresholdDays = ageThresholdDays ?? (() => 0);
    }

    public ObservableCollection<FindingGroupViewModel> Nodes { get; } = [];

    /// <summary>Warning category chips for the selected group (first two when collapsed, all when expanded).</summary>
    public ObservableCollection<WarningCategoryViewModel> WarningCategories { get; } = [];

    public FindingGroupViewModel? SelectedGroup { get; private set; }

    public string TotalCountText { get; private set; } = "0";

    public string TotalSizeText { get; private set; } = "0 B";

    public string EligibleCountText { get; private set; } = "0";

    public string EligibleSizeText { get; private set; } = "0 B";

    public string MarkedCountText { get; private set; } = "0";

    public string MarkedSizeText { get; private set; } = "0 B";

    public string StaleCountText { get; private set; } = "0";

    public string StaleSizeText { get; private set; } = "0 B";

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

    public string SelectedTitle { get; private set; } = AllTitle;

    public string SelectedSummary { get; private set; } = "No findings yet. Run Scan to discover candidates.";

    public string SelectedWarningsText { get; private set; } = string.Empty;

    public bool HasSelectedWarnings => SelectedWarningsText.Length > 0;

    public bool HasMoreWarnings { get; private set; }

    /// <summary>True when a warning category chip is filtering the findings table.</summary>
    public bool HasActiveWarningFilter => _activeWarningFilter.Length > 0;

    /// <summary>Human-readable description of the active warning filter.</summary>
    public string ActiveWarningFilterText { get; private set; } = string.Empty;

    /// <summary>True when the banner reveals every warning category chip of the group.</summary>
    public bool IsWarningsExpanded
    {
        get => _isWarningsExpanded;
        set
        {
            if (SetProperty(ref _isWarningsExpanded, value))
            {
                RefreshVisibleWarningCategories();
            }
        }
    }

    /// <summary>Highlights the chip matching the active warning filter category.</summary>
    public void SetActiveWarningFilter(string key)
    {
        var normalized = key ?? string.Empty;
        if (string.Equals(_activeWarningFilter, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _activeWarningFilter = normalized;
        UpdateActiveWarningState();
    }

    /// <summary>True when the row belongs to the selected group's subtree (or the tree has no selection).</summary>
    public bool InScope(FindingRowViewModel row)
    {
        var selected = SelectedGroup;
        if (selected is null || ReferenceEquals(selected, _root))
        {
            return true;
        }

        return selected.Contains(row);
    }

    /// <summary>Rebuilds the whole tree from the current rows, preserving selection and expansion by path.</summary>
    public void Rebuild(IReadOnlyList<FindingRowViewModel> rows)
    {
        RememberExpandedNodes();
        _rowsSinceRebuild = 0;
        _root = FindingGroupTreeBuilder.Build(rows, AllTitle, OnNodeSelected);
        Nodes.Clear();
        Nodes.Add(_root);
        var selected = FindByPath(_root, _selectedPath) ?? _root;
        _syncing = true;
        try
        {
            ApplyExpandedState(_root, depth: 0);
            ExpandAncestors(selected);
            selected.IsSelected = true;
        }
        finally
        {
            _syncing = false;
        }

        if (!selected.FullPath.Equals(_selectedPath, StringComparison.OrdinalIgnoreCase))
        {
            IsWarningsExpanded = false;
        }

        SelectedGroup = selected;
        _selectedPath = selected.FullPath;
        UpdateTotals(rows);
        UpdateHeader();
    }

    /// <summary>Called after one row was added or replaced; returns true when the tree was rebuilt.</summary>
    public bool NotifyRowsChanged(IReadOnlyList<FindingRowViewModel> rows)
    {
        _rowsSinceRebuild++;
        if (rows.Count > AlwaysRebuildRowLimit && _rowsSinceRebuild < IncrementalRebuildThreshold)
        {
            return false;
        }

        Rebuild(rows);
        return true;
    }

    /// <summary>Recomputes rollups, totals and the header without rebuilding the tree.</summary>
    public void RefreshRollups()
    {
        if (_root is null)
        {
            OnPropertyChanged(string.Empty);
            return;
        }

        _root.RefreshRollups();
        UpdateTotals(_root.AllRows);
        UpdateHeader();
    }

    private void OnNodeSelected(FindingGroupViewModel node)
    {
        if (_syncing || ReferenceEquals(SelectedGroup, node))
        {
            return;
        }

        SelectedGroup = node;
        _selectedPath = node.FullPath;
        IsWarningsExpanded = false;
        UpdateHeader();
        _selectionChanged();
    }

    private void RememberExpandedNodes()
    {
        _expandedPaths.Clear();
        _knownPaths.Clear();
        if (_root is not null)
        {
            CollectState(_root);
        }
    }

    private void CollectState(FindingGroupViewModel node)
    {
        _knownPaths.Add(node.FullPath);
        if (node.IsExpanded)
        {
            _expandedPaths.Add(node.FullPath);
        }

        foreach (var child in node.Children)
        {
            CollectState(child);
        }
    }

    private void ApplyExpandedState(FindingGroupViewModel node, int depth)
    {
        node.IsExpanded = depth == 0
            || _expandedPaths.Contains(node.FullPath)
            || (!_knownPaths.Contains(node.FullPath) && depth <= 1);
        foreach (var child in node.Children)
        {
            ApplyExpandedState(child, depth + 1);
        }
    }

    private static void ExpandAncestors(FindingGroupViewModel node)
    {
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            parent.IsExpanded = true;
        }
    }

    private static FindingGroupViewModel? FindByPath(FindingGroupViewModel node, string path)
    {
        if (node.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase))
        {
            return node;
        }

        foreach (var child in node.Children)
        {
            var found = FindByPath(child, path);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private void UpdateTotals(IReadOnlyList<FindingRowViewModel> rows)
    {
        var totalSize = 0L;
        var eligibleSize = 0L;
        var markedSize = 0L;
        var staleSize = 0L;
        var eligible = 0;
        var marked = 0;
        var stale = 0;
        foreach (var row in rows)
        {
            var size = row.Finding.SizeBytes ?? 0;
            totalSize += size;
            if (row.Finding.IsEligibleForBulkSelection)
            {
                eligible++;
                eligibleSize += size;
            }

            if (row.IsMarkedForAction)
            {
                marked++;
                markedSize += size;
            }

            if (row.IsStale)
            {
                stale++;
                staleSize += size;
            }
        }

        TotalCountText = rows.Count.ToString("N0");
        TotalSizeText = DisplayFormat.Bytes(totalSize);
        EligibleCountText = eligible.ToString("N0");
        EligibleSizeText = DisplayFormat.Bytes(eligibleSize);
        MarkedCountText = marked.ToString("N0");
        MarkedSizeText = DisplayFormat.Bytes(markedSize);
        StaleCountText = stale.ToString("N0");
        StaleSizeText = DisplayFormat.Bytes(staleSize);
        OnPropertyChanged(string.Empty);
    }

    private void UpdateHeader()
    {
        var group = SelectedGroup;
        if (group is null || group.Count == 0)
        {
            SelectedTitle = group?.Name ?? AllTitle;
            SelectedSummary = "No findings yet. Run Scan to discover candidates.";
            SelectedWarningsText = string.Empty;
            HasMoreWarnings = false;
            _isWarningsExpanded = false;
            _allWarningCategories.Clear();
            WarningCategories.Clear();
            UpdateActiveWarningState();
        }
        else
        {
            SelectedTitle = group.Name;
            SelectedSummary = $"{group.Count:N0} findings · {DisplayFormat.Bytes(group.TotalSizeBytes)} · "
                + $"{group.EligibleCount:N0} eligible · {group.MarkedCount:N0} marked for action "
                + $"({DisplayFormat.Bytes(group.MarkedSizeBytes)})";
            var categories = FindingWarningsSummary.Summarize(group.AllRows);
            _allWarningCategories.Clear();
            foreach (var category in categories)
            {
                _allWarningCategories.Add(new WarningCategoryViewModel(
                    category.Key,
                    category.Text,
                    category.FindingCount,
                    category.SampleWarning));
            }

            var findingsWithWarnings = FindingWarningsSummary.CountFindingsWithWarnings(group.AllRows);
            SelectedWarningsText = FindingWarningsSummary.Compact(findingsWithWarnings, _allWarningCategories.Count);
            HasMoreWarnings = _allWarningCategories.Count > FindingWarningsSummary.CollapsedLimit;
            if (!HasMoreWarnings)
            {
                _isWarningsExpanded = false;
            }

            UpdateActiveWarningState();
            RefreshVisibleWarningCategories();
        }

        OnPropertyChanged(string.Empty);
    }

    private void RefreshVisibleWarningCategories()
    {
        WarningCategories.Clear();
        var limit = _isWarningsExpanded
            ? _allWarningCategories.Count
            : FindingWarningsSummary.CollapsedLimit;
        for (var index = 0; index < _allWarningCategories.Count && index < limit; index++)
        {
            WarningCategories.Add(_allWarningCategories[index]);
        }
    }

    private void UpdateActiveWarningState()
    {
        foreach (var category in _allWarningCategories)
        {
            category.IsActive = _activeWarningFilter.Length > 0
                && string.Equals(category.Key, _activeWarningFilter, StringComparison.OrdinalIgnoreCase);
        }

        if (_activeWarningFilter.Length == 0)
        {
            ActiveWarningFilterText = string.Empty;
        }
        else
        {
            var match = _allWarningCategories.FirstOrDefault(category =>
                string.Equals(category.Key, _activeWarningFilter, StringComparison.OrdinalIgnoreCase));
            ActiveWarningFilterText = match is null
                ? $"Filtered by warning: {_activeWarningFilter}"
                : $"Filtered by warning: {match.Label}";
        }

        OnPropertyChanged(nameof(HasActiveWarningFilter));
        OnPropertyChanged(nameof(ActiveWarningFilterText));
    }
}
