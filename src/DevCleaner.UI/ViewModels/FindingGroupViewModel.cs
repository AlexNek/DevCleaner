using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// One node of the findings overview tree (a folder, compressed folder chain or the
/// "All findings" root) with rollup statistics for its subtree and expand/select state.
/// </summary>
public sealed partial class FindingGroupViewModel : ObservableObject
{
    private readonly Action<FindingGroupViewModel> _onSelected;
    private readonly HashSet<FindingRowViewModel> _rowSet = [];
    private readonly List<FindingRowViewModel> _allRows = [];
    private bool _isSelected;
    private bool _isExpanded;

    public FindingGroupViewModel(string name, string fullPath, Action<FindingGroupViewModel> onSelected)
    {
        Name = name;
        FullPath = fullPath;
        _onSelected = onSelected;
    }

    public string Name { get; }

    /// <summary>Full folder path (or root path) that identifies the node across rebuilds.</summary>
    public string FullPath { get; }

    public FindingGroupViewModel? Parent { get; internal set; }

    public ObservableCollection<FindingGroupViewModel> Children { get; } = [];

    /// <summary>Rows that sit exactly at this folder.</summary>
    public List<FindingRowViewModel> DirectRows { get; } = [];

    /// <summary>All rows in this node's subtree (refreshed by <see cref="RefreshRollups"/>).</summary>
    public IReadOnlyList<FindingRowViewModel> AllRows => _allRows;

    public int Count { get; private set; }

    public long TotalSizeBytes { get; private set; }

    public int EligibleCount { get; private set; }

    public int MarkedCount { get; private set; }

    public long MarkedSizeBytes { get; private set; }

    public string SummaryText =>
        $"{Count:N0} findings · {DisplayFormat.Bytes(TotalSizeBytes)} · {EligibleCount:N0} eligible"
        + (MarkedCount > 0 ? $" · {MarkedCount:N0} marked" : string.Empty);

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value) && value)
            {
                _onSelected(this);
            }
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    /// <summary>True when the row belongs to this node's subtree.</summary>
    public bool Contains(FindingRowViewModel row)
    {
        return _rowSet.Contains(row);
    }

    /// <summary>Recomputes subtree rows and rollups from the current row state, children first.</summary>
    public void RefreshRollups()
    {
        _rowSet.Clear();
        _allRows.Clear();
        Count = DirectRows.Count;
        TotalSizeBytes = 0;
        EligibleCount = 0;
        MarkedCount = 0;
        MarkedSizeBytes = 0;
        foreach (var row in DirectRows)
        {
            _rowSet.Add(row);
            _allRows.Add(row);
            AddRowStats(row);
        }

        foreach (var child in Children)
        {
            child.RefreshRollups();
            Count += child.Count;
            TotalSizeBytes += child.TotalSizeBytes;
            EligibleCount += child.EligibleCount;
            MarkedCount += child.MarkedCount;
            MarkedSizeBytes += child.MarkedSizeBytes;
            _rowSet.UnionWith(child._rowSet);
            _allRows.AddRange(child._allRows);
        }

        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(TotalSizeBytes));
        OnPropertyChanged(nameof(EligibleCount));
        OnPropertyChanged(nameof(MarkedCount));
        OnPropertyChanged(nameof(MarkedSizeBytes));
        OnPropertyChanged(nameof(SummaryText));
    }

    private void AddRowStats(FindingRowViewModel row)
    {
        var size = row.Finding.SizeBytes ?? 0;
        TotalSizeBytes += size;
        if (row.Finding.IsEligibleForBulkSelection)
        {
            EligibleCount++;
        }

        if (row.IsMarkedForAction)
        {
            MarkedCount++;
            MarkedSizeBytes += size;
        }
    }
}
