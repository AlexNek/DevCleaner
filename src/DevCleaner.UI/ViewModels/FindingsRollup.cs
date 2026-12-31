namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The KPI totals, selected-group header and warning-category chips of the findings overview. Computes
/// them from the current rows / selected group and writes them through the owning view model's bound
/// properties, which stay declared there.
/// </summary>
public sealed class FindingsRollup(FindingsOverviewViewModel owner)
{
    private readonly List<WarningCategoryViewModel> _allWarningCategories = [];

    /// <summary>Recomputes the global KPI totals from every row and re-announces them.</summary>
    public void UpdateTotals(IReadOnlyList<FindingRowViewModel> rows)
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

        owner.TotalCountText = rows.Count.ToString("N0");
        owner.TotalSizeText = DisplayFormat.Bytes(totalSize);
        owner.EligibleCountText = eligible.ToString("N0");
        owner.EligibleSizeText = DisplayFormat.Bytes(eligibleSize);
        owner.MarkedCountText = marked.ToString("N0");
        owner.MarkedSizeText = DisplayFormat.Bytes(markedSize);
        owner.StaleCountText = stale.ToString("N0");
        owner.StaleSizeText = DisplayFormat.Bytes(staleSize);
        owner.RaiseAll();
    }

    /// <summary>Rebuilds the selected group's title, summary, warning text and chips.</summary>
    public void UpdateHeader()
    {
        var group = owner.SelectedGroup;
        if (group is null || group.Count == 0)
        {
            owner.SelectedTitle = group?.Name ?? FindingsOverviewViewModel.AllTitle;
            owner.SelectedSummary = "No findings yet. Run Scan to discover candidates.";
            owner.SelectedWarningsText = string.Empty;
            owner.HasMoreWarnings = false;
            owner.WarningsExpandedFlag = false;
            _allWarningCategories.Clear();
            owner.WarningCategories.Clear();
            UpdateActiveWarningState();
        }
        else
        {
            owner.SelectedTitle = group.Name;
            owner.SelectedSummary = $"{group.Count:N0} findings · {DisplayFormat.Bytes(group.TotalSizeBytes)} · "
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
            owner.SelectedWarningsText = FindingWarningsSummary.Compact(findingsWithWarnings, _allWarningCategories.Count);
            owner.HasMoreWarnings = _allWarningCategories.Count > FindingWarningsSummary.CollapsedLimit;
            if (!owner.HasMoreWarnings)
            {
                owner.WarningsExpandedFlag = false;
            }

            UpdateActiveWarningState();
            RefreshVisibleWarningCategories();
        }

        owner.RaiseAll();
    }

    /// <summary>Shows the first two warning chips when collapsed, all of them when expanded.</summary>
    public void RefreshVisibleWarningCategories()
    {
        owner.WarningCategories.Clear();
        var limit = owner.WarningsExpandedFlag
            ? _allWarningCategories.Count
            : FindingWarningsSummary.CollapsedLimit;
        for (var index = 0; index < _allWarningCategories.Count && index < limit; index++)
        {
            owner.WarningCategories.Add(_allWarningCategories[index]);
        }
    }

    /// <summary>Marks the chip matching the active warning filter and refreshes the filter description.</summary>
    public void UpdateActiveWarningState()
    {
        var active = owner.ActiveWarningFilterKey;
        foreach (var category in _allWarningCategories)
        {
            category.IsActive = active.Length > 0
                && string.Equals(category.Key, active, StringComparison.OrdinalIgnoreCase);
        }

        if (active.Length == 0)
        {
            owner.ActiveWarningFilterText = string.Empty;
        }
        else
        {
            var match = _allWarningCategories.FirstOrDefault(category =>
                string.Equals(category.Key, active, StringComparison.OrdinalIgnoreCase));
            owner.ActiveWarningFilterText = match is null
                ? $"Filtered by warning: {active}"
                : $"Filtered by warning: {match.Label}";
        }

        owner.Notify(nameof(FindingsOverviewViewModel.HasActiveWarningFilter));
        owner.Notify(nameof(FindingsOverviewViewModel.ActiveWarningFilterText));
    }
}
