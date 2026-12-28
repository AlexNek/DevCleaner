using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Findings list state: incremental scan upserts, filters, multi-selection summary,
/// decision application through the coordinator, investigation and shell actions.
/// </summary>
public sealed partial class FindingsViewModel : ObservableObject
{
    private const string SelectRowFirstMessage = "Select a finding row in the findings table first — Investigate and Open containing folder act on the selected row.";
    private readonly InvestigateHandler _investigateHandler;
    private readonly IDialogService _dialogs;
    private readonly Func<Finding, Func<Finding, CleanupDecision, Finding>, InvestigationViewModel> _investigationFactory;
    private readonly FindingsDecisionCoordinator _decisions;
    private readonly Dictionary<string, FindingRowViewModel> _rowsByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<FindingRowViewModel> _rows = [];
    private readonly HashSet<FindingRowViewModel> _visibleRows = [];
    private List<FindingRowViewModel> _selectedRows = [];
    private FindingRowViewModel? _selectedFinding;
    private bool _isReviewingDecision;
    private bool _showCharts = true;
    private int _actionableCount;
    private long _actionableSizeBytes;

    public FindingsViewModel(
        InvestigateHandler investigateHandler,
        IDialogService dialogs,
        Func<Finding, Func<Finding, CleanupDecision, Finding>, InvestigationViewModel> investigationFactory,
        FindingsDecisionCoordinator decisions,
        Func<int> ageThresholdDays)
    {
        _investigateHandler = investigateHandler;
        _dialogs = dialogs;
        _investigationFactory = investigationFactory;
        _decisions = decisions;
        AgeThresholdDays = ageThresholdDays;
        Overview = new FindingsOverviewViewModel(RefreshFilter, ageThresholdDays);
        Filter = new FindingsFilter();
        Filter.Changed += RefreshFilter;
        Filter.PropertyChanged += OnFilterPropertyChanged;
    }

    /// <summary>Raised after decisions changed findings so the session can be persisted.</summary>
    public event Action? FindingsMutated;

    /// <summary>Raised when the user activates the Charts or Table toggle so the view preference can be saved.</summary>
    public event Action? ViewPreferenceChanged;

    /// <summary>Raised when the user asks to select every row currently listed in the findings table.</summary>
    public event Action? SelectAllShownRequested;

    /// <summary>Grouped overview state bound by the findings view.</summary>
    public FindingsOverviewViewModel Overview { get; }

    /// <summary>Chart overview of the rows currently shown in the findings table.</summary>
    public FindingsChartsViewModel Charts { get; } = new();

    /// <summary>
    /// True shows the chart overview; false shows the folder tree and findings table. A direct change
    /// records the user's view choice; navigation such as a decision review changes the view without
    /// recording a preference.
    /// </summary>
    public bool ShowCharts
    {
        get => _showCharts;
        set
        {
            if (!SetProperty(ref _showCharts, value))
            {
                return;
            }

            if (value)
            {
                EndDecisionReview();
            }

            OnPropertyChanged(nameof(ShowTableView));
            ViewPreferenceChanged?.Invoke();
        }
    }

    /// <summary>True shows the folder tree and findings table instead of the chart overview.</summary>
    public bool ShowTableView
    {
        get => !_showCharts;
        set
        {
            if (value)
            {
                ShowCharts = false;
            }
        }
    }

    /// <summary>Filter state bound by the findings view.</summary>
    public FindingsFilter Filter { get; }

    public ObservableCollection<FindingRowViewModel> VisibleFindings { get; } = [];

    public int TotalCount => _rows.Count;

    /// <summary>Number of findings currently marked Move to Archive, Recycle Bin or Delete permanently.</summary>
    public int ActionableCount => _actionableCount;

    private Func<int> AgeThresholdDays { get; }

    public FindingRowViewModel? SelectedFinding
    {
        get => _selectedFinding;
        set
        {
            if (SetProperty(ref _selectedFinding, value))
            {
                NotifyRowActionsCanExecuteChanged();
            }
        }
    }

    public string SummaryText => DisplayFormat.FindingsSummary(
        _rows.Count, VisibleFindings.Count, _selectedRows.Count, _actionableCount, _actionableSizeBytes);

    /// <summary>Replaces the list with the final scan or cleanup findings.</summary>
    public void SetFindings(IEnumerable<Finding> findings)
    {
        _rows.Clear();
        _rowsByPath.Clear();
        _actionableCount = 0;
        _actionableSizeBytes = 0;
        _selectedRows = [];
        ApplyBulkCommand.NotifyCanExecuteChanged();
        NotifyRowActionsCanExecuteChanged();
        SelectedFinding = null;
        VisibleFindings.Clear();
        _visibleRows.Clear();
        foreach (var finding in findings)
        {
            var row = CreateRow(finding);
            _rows.Add(row);
            _rowsByPath[finding.Path] = row;
            AdjustActionable(finding, 1);
        }

        Filter.RebuildOptions(findings);
        Overview.Rebuild(_rows);
        RefreshFilter();
    }

    /// <summary>Adds a new finding row or updates an existing row while a scan is running.</summary>
    public void UpsertFinding(Finding finding)
    {
        if (_rowsByPath.TryGetValue(finding.Path, out var existing))
        {
            ReplaceFinding(existing, finding);
            RefreshAfterChange(existing);
            return;
        }

        var row = CreateRow(finding);
        _rows.Add(row);
        _rowsByPath[finding.Path] = row;
        AdjustActionable(finding, 1);
        Filter.EnsureOption(finding);
        RefreshAfterChange(row);
    }

    private void RefreshAfterChange(FindingRowViewModel row)
    {
        if (Overview.NotifyRowsChanged(_rows))
        {
            RefreshFilter();
            return;
        }

        SyncVisible(row);
        UpdateSummary();
    }

    /// <summary>Returns the findings in current source order.</summary>
    public IReadOnlyList<Finding> GetFindings()
    {
        return _rows.Select(row => row.Finding).ToList();
    }

    /// <summary>Updates the multi-selection used for bulk decisions.</summary>
    public void SetSelection(IEnumerable<FindingRowViewModel> rows)
    {
        _selectedRows = rows.ToList();
        ApplyBulkCommand.NotifyCanExecuteChanged();
        NotifyRowActionsCanExecuteChanged();
        UpdateSummary();
    }

    /// <summary>Re-evaluates age-based filtering after the threshold changed.</summary>
    public void RefreshStale()
    {
        Overview.RefreshRollups();
        RefreshFilter();
    }

    [RelayCommand]
    private void ToggleWarningFilter(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        var trimmed = key.Trim();
        Filter.WarningFilter = string.Equals(Filter.WarningFilter, trimmed, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : trimmed;
    }

    [RelayCommand]
    private void ClearWarningFilter()
    {
        Filter.WarningFilter = string.Empty;
    }

    [RelayCommand(CanExecute = nameof(CanApplyBulk))]
    private void ApplyBulk(CleanupDecision decision)
    {
        var targets = _selectedRows.ToList();
        var updated = _decisions.ApplyBulk(targets.Select(row => row.Finding).ToList(), decision);
        ApplyUpdatedFindings(updated);
    }

    /// <summary>Bulk decisions act on selected rows, so the command is enabled only while rows are selected.</summary>
    private bool CanApplyBulk(CleanupDecision decision)
    {
        return _selectedRows.Count > 0;
    }

    [RelayCommand]
    private void SelectAllEligible()
    {
        ApplyUpdatedFindings(_decisions.SelectAllEligible(VisibleFindings.Select(row => row.Finding).ToList()));
    }

    [RelayCommand]
    private void DeselectAll()
    {
        ApplyUpdatedFindings(_decisions.DeselectAll(VisibleFindings.Select(row => row.Finding).ToList()));
    }

    /// <summary>Asks the view to select every row currently listed so a bulk decision applies to them.</summary>
    [RelayCommand(CanExecute = nameof(CanSelectAllShown))]
    private void SelectAllShown()
    {
        SelectAllShownRequested?.Invoke();
    }

    private bool CanSelectAllShown()
    {
        return VisibleFindings.Count > 0;
    }

    /// <summary>Shows the findings at one decision in the table so they can be reviewed or corrected.</summary>
    [RelayCommand]
    private void ReviewDecision(string? decisionLabel)
    {
        if (string.IsNullOrWhiteSpace(decisionLabel))
        {
            return;
        }

        Filter.DecisionFilter = decisionLabel;
        _isReviewingDecision = true;
        NavigateToView(charts: false);
        var keepLabel = DisplayFormat.DecisionLabel(CleanupDecision.Keep);
        _decisions.ReportStatus(string.Equals(decisionLabel, keepLabel, StringComparison.OrdinalIgnoreCase)
            ? $"Showing {VisibleFindings.Count:N0} findings at Keep — a Keep mark is never changed to Recycle Bin or Delete permanently in bulk; change each finding's Decision individually."
            : $"Showing {VisibleFindings.Count:N0} findings at {decisionLabel} — select them and apply a decision to change them.");
    }

    /// <summary>Changes the active view without recording a view preference, for navigation such as a decision review.</summary>
    private void NavigateToView(bool charts)
    {
        if (_showCharts == charts)
        {
            return;
        }

        _showCharts = charts;
        OnPropertyChanged(nameof(ShowCharts));
        OnPropertyChanged(nameof(ShowTableView));
    }

    /// <summary>Ends the decision review as soon as the Decision filter is changed from outside the review.</summary>
    private void OnFilterPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FindingsFilter.DecisionFilter))
        {
            _isReviewingDecision = false;
        }
    }

    /// <summary>Leaves the decision review and restores the unfiltered overview before the chart is shown.</summary>
    private void EndDecisionReview()
    {
        if (!_isReviewingDecision)
        {
            return;
        }

        _isReviewingDecision = false;
        Filter.DecisionFilter = FindingsFilter.AllDecisions;
        _decisions.ReportStatus("Back to the chart overview; Decision filter reset to all decisions.");
    }

    [RelayCommand(CanExecute = nameof(CanRunRowAction))]
    private void Investigate(FindingRowViewModel? row)
    {
        var target = ResolveTarget(row);
        if (target is null)
        {
            _decisions.ReportStatus(SelectRowFirstMessage);
            return;
        }

        _dialogs.ShowInvestigation(_investigationFactory(
            target.Finding,
            (finding, decision) => ApplyDecision(target, finding, decision)));
    }

    [RelayCommand(CanExecute = nameof(CanRunRowAction))]
    private void OpenContainingFolder(FindingRowViewModel? row)
    {
        var target = ResolveTarget(row);
        if (target is null)
        {
            _decisions.ReportStatus(SelectRowFirstMessage);
            return;
        }

        try
        {
            _investigateHandler.OpenContainingFolder(target.Path);
        }
        catch (Exception ex)
        {
            _decisions.ReportStatus($"Could not open folder: {ex.Message}");
        }
    }

    /// <summary>Investigate and Open containing folder act on a target row, so they are enabled only while one resolves.</summary>
    private bool CanRunRowAction(FindingRowViewModel? row)
    {
        return ResolveTarget(row) is not null;
    }

    private void NotifyRowActionsCanExecuteChanged()
    {
        InvestigateCommand.NotifyCanExecuteChanged();
        OpenContainingFolderCommand.NotifyCanExecuteChanged();
    }

    private FindingRowViewModel? ResolveTarget(FindingRowViewModel? row)
    {
        return row ?? SelectedFinding ?? _selectedRows.FirstOrDefault();
    }

    private FindingRowViewModel CreateRow(Finding finding)
    {
        return new FindingRowViewModel(finding, IsStale, OnDecisionChanged);
    }

    private bool IsStale(Finding finding)
    {
        return SuggestionPolicy.IsStale(finding.LastWriteUtc, DateTime.UtcNow, AgeThresholdDays());
    }

    private void OnDecisionChanged(FindingRowViewModel row, CleanupDecision decision)
    {
        ApplyDecision(row, row.Finding, decision);
    }

    private Finding ApplyDecision(FindingRowViewModel row, Finding finding, CleanupDecision decision)
    {
        var updated = _decisions.Apply(finding, decision);
        ReplaceFinding(row, updated);
        Overview.RefreshRollups();
        RefreshFilter();
        FindingsMutated?.Invoke();
        return updated;
    }

    private void ApplyUpdatedFindings(IReadOnlyList<Finding> updated)
    {
        var byPath = updated.ToDictionary(finding => finding.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var row in _rows)
        {
            if (byPath.TryGetValue(row.Path, out var finding))
            {
                ReplaceFinding(row, finding);
            }
        }

        Overview.RefreshRollups();
        RefreshFilter();
        FindingsMutated?.Invoke();
    }

    private void ReplaceFinding(FindingRowViewModel row, Finding finding)
    {
        AdjustActionable(row.Finding, -1);
        row.UpdateFinding(finding);
        AdjustActionable(finding, 1);
    }

    private void AdjustActionable(Finding finding, int sign)
    {
        if (IsActionable(finding))
        {
            _actionableCount += sign;
            _actionableSizeBytes += sign * (finding.SizeBytes ?? 0);
        }
    }

    private static bool IsActionable(Finding finding)
    {
        return DecisionPolicy.IsActDecision(finding.Decision) && finding.Status == FindingStatus.Discovered;
    }

    private void SyncVisible(FindingRowViewModel row)
    {
        var visible = _visibleRows.Contains(row);
        var matches = Overview.InScope(row) && Filter.Matches(row);
        if (visible && !matches)
        {
            _visibleRows.Remove(row);
            VisibleFindings.Remove(row);
        }
        else if (!visible && matches)
        {
            _visibleRows.Add(row);
            VisibleFindings.Add(row);
        }
    }

    private void RefreshFilter()
    {
        Overview.SetActiveWarningFilter(Filter.WarningFilter);
        var selected = SelectedFinding;
        VisibleFindings.Clear();
        _visibleRows.Clear();
        foreach (var row in _rows)
        {
            if (Overview.InScope(row) && Filter.Matches(row))
            {
                _visibleRows.Add(row);
                VisibleFindings.Add(row);
            }
        }

        if (selected is not null && !VisibleFindings.Contains(selected))
        {
            SelectedFinding = null;
        }

        PruneSelection();
        Charts.Update(VisibleFindings);
        UpdateSummary();
    }

    /// <summary>Drops selected rows that are no longer listed so bulk decisions only target visible rows.</summary>
    private void PruneSelection()
    {
        var visible = _selectedRows.Where(_visibleRows.Contains).ToList();
        if (visible.Count == _selectedRows.Count)
        {
            return;
        }

        _selectedRows = visible;
        ApplyBulkCommand.NotifyCanExecuteChanged();
        NotifyRowActionsCanExecuteChanged();
    }

    private void UpdateSummary()
    {
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(ActionableCount));
        SelectAllShownCommand.NotifyCanExecuteChanged();
    }
}
