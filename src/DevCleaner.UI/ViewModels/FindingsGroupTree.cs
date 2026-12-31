namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The folder-group tree of the findings overview: builds it from the current rows, preserves expansion
/// and selection across incremental rebuilds, and answers whether a row falls in the selected group's
/// subtree. The bound nodes live on the owning view model; this class drives their construction.
/// </summary>
public sealed class FindingsGroupTree(FindingsOverviewViewModel owner, Action selectionChanged)
{
    private readonly HashSet<string> _expandedPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _knownPaths = new(StringComparer.OrdinalIgnoreCase);
    private int _rowsSinceRebuild;
    private bool _syncing;

    /// <summary>Rebuilds the whole tree from the current rows, preserving selection and expansion by path.</summary>
    public void Rebuild(IReadOnlyList<FindingRowViewModel> rows)
    {
        RememberExpandedNodes();
        _rowsSinceRebuild = 0;
        owner.Root = FindingGroupTreeBuilder.Build(rows, FindingsOverviewViewModel.AllTitle, OnNodeSelected);
        owner.Nodes.Clear();
        owner.Nodes.Add(owner.Root);
        var selected = FindByPath(owner.Root, owner.SelectedPath) ?? owner.Root;
        _syncing = true;
        try
        {
            ApplyExpandedState(owner.Root, depth: 0);
            ExpandAncestors(selected);
            selected.IsSelected = true;
        }
        finally
        {
            _syncing = false;
        }

        if (!selected.FullPath.Equals(owner.SelectedPath, StringComparison.OrdinalIgnoreCase))
        {
            owner.IsWarningsExpanded = false;
        }

        owner.SelectedGroup = selected;
        owner.SelectedPath = selected.FullPath;
        owner.Rollup.UpdateTotals(rows);
        owner.Rollup.UpdateHeader();
    }

    /// <summary>Called after one row was added or replaced; returns true when the tree was rebuilt.</summary>
    public bool NotifyRowsChanged(IReadOnlyList<FindingRowViewModel> rows)
    {
        _rowsSinceRebuild++;
        if (rows.Count > FindingsOverviewViewModel.AlwaysRebuildRowLimit && _rowsSinceRebuild < FindingsOverviewViewModel.IncrementalRebuildThreshold)
        {
            return false;
        }

        Rebuild(rows);
        return true;
    }

    /// <summary>True when the row belongs to the selected group's subtree (or the tree has no selection).</summary>
    public bool InScope(FindingRowViewModel row)
    {
        var selected = owner.SelectedGroup;
        if (selected is null || ReferenceEquals(selected, owner.Root))
        {
            return true;
        }

        return selected.Contains(row);
    }

    /// <summary>Recomputes rollups, totals and the header without rebuilding the tree.</summary>
    public void RefreshRollups()
    {
        if (owner.Root is null)
        {
            owner.RaiseAll();
            return;
        }

        owner.Root.RefreshRollups();
        owner.Rollup.UpdateTotals(owner.Root.AllRows);
        owner.Rollup.UpdateHeader();
    }

    private void OnNodeSelected(FindingGroupViewModel node)
    {
        if (_syncing || ReferenceEquals(owner.SelectedGroup, node))
        {
            return;
        }

        owner.SelectedGroup = node;
        owner.SelectedPath = node.FullPath;
        owner.IsWarningsExpanded = false;
        owner.Rollup.UpdateHeader();
        selectionChanged();
    }

    private void RememberExpandedNodes()
    {
        _expandedPaths.Clear();
        _knownPaths.Clear();
        if (owner.Root is not null)
        {
            CollectState(owner.Root);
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
}
