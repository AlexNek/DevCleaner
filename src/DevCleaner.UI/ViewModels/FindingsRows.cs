using System.Collections.ObjectModel;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Row storage for the findings list: the full row set, the path index, the visible subset and the
/// multi-selection, plus the upsert/rebuild/visibility bookkeeping. Reached through the view model's
/// kept public names; the counters and reactivity live in their owners.
/// </summary>
public sealed class FindingsRows(FindingsViewModel owner)
{
    private readonly Dictionary<string, FindingRowViewModel> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<FindingRowViewModel> _visible = [];
    private List<FindingRowViewModel> _selected = [];

    public List<FindingRowViewModel> All { get; } = [];

    public ObservableCollection<FindingRowViewModel> Visible { get; } = [];

    public IReadOnlyList<FindingRowViewModel> Selected => _selected;

    public int SelectedCount => _selected.Count;

    /// <summary>Replaces the list with the final scan or cleanup findings.</summary>
    public void SetFindings(IEnumerable<Finding> findings)
    {
        All.Clear();
        _byPath.Clear();
        owner.DecisionEditing.ResetActionable();
        _selected = [];
        owner.NotifyBulkCanExecute();
        owner.NotifyRowActionsCanExecuteChanged();
        owner.SelectedFinding = null;
        Visible.Clear();
        _visible.Clear();
        foreach (var finding in findings)
        {
            var row = CreateRow(finding);
            All.Add(row);
            _byPath[finding.Path] = row;
            owner.DecisionEditing.AdjustActionable(finding, 1);
        }

        owner.Filter.RebuildOptions(findings);
        owner.Overview.Rebuild(All);
        owner.RefreshFilter();
    }

    /// <summary>Adds a new finding row or updates an existing row while a scan is running.</summary>
    public void UpsertFinding(Finding finding)
    {
        if (_byPath.TryGetValue(finding.Path, out var existing))
        {
            ReplaceFinding(existing, finding);
            RefreshAfterChange(existing);
            return;
        }

        var row = CreateRow(finding);
        All.Add(row);
        _byPath[finding.Path] = row;
        owner.DecisionEditing.AdjustActionable(finding, 1);
        owner.Filter.EnsureOption(finding);
        RefreshAfterChange(row);
    }

    private void RefreshAfterChange(FindingRowViewModel row)
    {
        if (owner.Overview.NotifyRowsChanged(All))
        {
            owner.RefreshFilter();
            return;
        }

        SyncVisible(row);
        owner.RaiseSummaryChanged();
    }

    /// <summary>Returns the findings in current source order.</summary>
    public IReadOnlyList<Finding> GetFindings() => All.Select(row => row.Finding).ToList();

    /// <summary>Updates the multi-selection used for bulk decisions.</summary>
    public void SetSelection(IEnumerable<FindingRowViewModel> rows)
    {
        _selected = rows.ToList();
        owner.NotifyBulkCanExecute();
        owner.NotifyRowActionsCanExecuteChanged();
        owner.RaiseSummaryChanged();
    }

    /// <summary>Re-evaluates age-based filtering after the threshold changed.</summary>
    public void RefreshStale()
    {
        owner.Overview.RefreshRollups();
        owner.RefreshFilter();
    }

    public FindingRowViewModel CreateRow(Finding finding)
        => new(finding, owner.DecisionEditing.IsStale, owner.DecisionEditing.OnDecisionChanged);

    public void ReplaceFinding(FindingRowViewModel row, Finding finding)
    {
        owner.DecisionEditing.AdjustActionable(row.Finding, -1);
        row.UpdateFinding(finding);
        owner.DecisionEditing.AdjustActionable(finding, 1);
    }

    private void SyncVisible(FindingRowViewModel row)
    {
        var shown = _visible.Contains(row);
        var matches = owner.Overview.InScope(row) && owner.Filter.Matches(row);
        if (shown && !matches)
        {
            _visible.Remove(row);
            Visible.Remove(row);
        }
        else if (!shown && matches)
        {
            _visible.Add(row);
            Visible.Add(row);
        }
    }

    /// <summary>Rebuilds the visible set from the current rows, scope and filter, then refreshes dependents.</summary>
    public void Refresh()
    {
        owner.Overview.SetActiveWarningFilter(owner.Filter.WarningFilter);
        var selected = owner.SelectedFinding;
        Visible.Clear();
        _visible.Clear();
        foreach (var row in All)
        {
            if (owner.Overview.InScope(row) && owner.Filter.Matches(row))
            {
                _visible.Add(row);
                Visible.Add(row);
            }
        }

        if (selected is not null && !Visible.Contains(selected))
        {
            owner.SelectedFinding = null;
        }

        PruneSelection();
        owner.Charts.Update(Visible);
        owner.RaiseSummaryChanged();
    }

    /// <summary>Drops selected rows that are no longer listed so bulk decisions only target visible rows.</summary>
    public void PruneSelection()
    {
        var kept = _selected.Where(_visible.Contains).ToList();
        if (kept.Count == _selected.Count)
        {
            return;
        }

        _selected = kept;
        owner.NotifyBulkCanExecute();
        owner.NotifyRowActionsCanExecuteChanged();
    }
}
