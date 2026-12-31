using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Findings list state: incremental scan upserts, filters, multi-selection summary,
/// decision application through the coordinator, investigation and shell actions.
/// Row storage, decision editing, bulk commands and review navigation are delegated to collaborators.
/// </summary>
public sealed partial class FindingsViewModel : ObservableObject
{
    private const string SelectRowFirstMessage = "Select a finding row in the findings table first — Investigate and Open containing folder act on the selected row.";
    private readonly InvestigateHandler _investigateHandler;
    private readonly IDialogService _dialogs;
    private readonly Func<Finding, Func<Finding, CleanupDecision, Finding>, InvestigationViewModel> _investigationFactory;
    private readonly FindingsDecisionCoordinator _decisions;
    private readonly FindingsBulkActions _bulk;
    private readonly FindingsViewNavigation _navigation;
    private FindingRowViewModel? _selectedFinding;
    private Func<int> _ageThresholdDays;
    private bool _showCharts = true;

    public FindingsViewModel(
        InvestigateHandler investigateHandler,
        IDialogService dialogs,
        Func<Finding, Func<Finding, CleanupDecision, Finding>, InvestigationViewModel> investigationFactory,
        Func<Action, Func<int>?, FindingsOverviewViewModel> overviewFactory,
        FindingsDecisionCoordinator decisions,
        Func<int> ageThresholdDays,
        FindingsChartsViewModel charts)
    {
        _investigateHandler = investigateHandler;
        _dialogs = dialogs;
        _investigationFactory = investigationFactory;
        _decisions = decisions;
        _ageThresholdDays = ageThresholdDays;
        Charts = charts;
        Rows = new FindingsRows(this);
        DecisionEditing = new FindingsDecisionEditing(this, decisions, () => _ageThresholdDays());
        _bulk = new FindingsBulkActions(this, decisions, DecisionEditing);
        _navigation = new FindingsViewNavigation(this, decisions);
        Overview = overviewFactory(RefreshFilter, () => _ageThresholdDays());
        Filter = new FindingsFilter();
        Filter.Changed += RefreshFilter;
        Filter.PropertyChanged += (_, e) => _navigation.OnFilterPropertyChanged(e.PropertyName);
    }

    /// <summary>
    /// Re-points the staleness accessor after construction. The main view model supplies this once it
    /// exists, so the findings view model can be built in the composition root without a forward reference.
    /// </summary>
    public void AttachAgeThreshold(Func<int> accessor) => _ageThresholdDays = accessor;

    /// <summary>Raised after decisions changed findings so the session can be persisted.</summary>
    public event Action? FindingsMutated;

    /// <summary>Raised when the user activates the Charts or Table toggle so the view preference can be saved.</summary>
    public event Action? ViewPreferenceChanged;

    /// <summary>Raised when the user asks to select every row currently listed in the findings table.</summary>
    public event Action? SelectAllShownRequested;

    /// <summary>Grouped overview state bound by the findings view.</summary>
    public FindingsOverviewViewModel Overview { get; }

    /// <summary>Chart overview of the rows currently shown in the findings table.</summary>
    public FindingsChartsViewModel Charts { get; }

    /// <summary>Filter state bound by the findings view.</summary>
    public FindingsFilter Filter { get; }

    internal FindingsRows Rows { get; }

    internal FindingsDecisionEditing DecisionEditing { get; }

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
                _navigation.EndDecisionReview();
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

    public ObservableCollection<FindingRowViewModel> VisibleFindings => Rows.Visible;

    public int TotalCount => Rows.All.Count;

    /// <summary>Number of findings currently marked Move to Archive, Recycle Bin or Delete permanently.</summary>
    public int ActionableCount => DecisionEditing.ActionableCount;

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
        Rows.All.Count, VisibleFindings.Count, Rows.SelectedCount, DecisionEditing.ActionableCount, DecisionEditing.ActionableSizeBytes);

    /// <summary>Replaces the list with the final scan or cleanup findings.</summary>
    public void SetFindings(IEnumerable<Finding> findings) => Rows.SetFindings(findings);

    /// <summary>Adds a new finding row or updates an existing row while a scan is running.</summary>
    public void UpsertFinding(Finding finding) => Rows.UpsertFinding(finding);

    /// <summary>Returns the findings in current source order.</summary>
    public IReadOnlyList<Finding> GetFindings() => Rows.GetFindings();

    /// <summary>Updates the multi-selection used for bulk decisions.</summary>
    public void SetSelection(IEnumerable<FindingRowViewModel> rows) => Rows.SetSelection(rows);

    /// <summary>Re-evaluates age-based filtering after the threshold changed.</summary>
    public void RefreshStale() => Rows.RefreshStale();

    [RelayCommand]
    private void ToggleWarningFilter(string? key) => _bulk.ToggleWarningFilter(key);

    [RelayCommand]
    private void ClearWarningFilter() => _bulk.ClearWarningFilter();

    [RelayCommand(CanExecute = nameof(CanApplyBulk))]
    private void ApplyBulk(CleanupDecision decision) => _bulk.ApplyBulk(decision);

    /// <summary>Bulk decisions act on selected rows, so the command is enabled only while rows are selected.</summary>
    private bool CanApplyBulk(CleanupDecision decision) => _bulk.CanApplyBulk();

    [RelayCommand]
    private void SelectAllEligible() => _bulk.SelectAllEligible();

    [RelayCommand]
    private void DeselectAll() => _bulk.DeselectAll();

    /// <summary>Asks the view to select every row currently listed so a bulk decision applies to them.</summary>
    [RelayCommand(CanExecute = nameof(CanSelectAllShown))]
    private void SelectAllShown() => _bulk.SelectAllShown();

    private bool CanSelectAllShown() => _bulk.CanSelectAllShown();

    /// <summary>Shows the findings at one decision in the table so they can be reviewed or corrected.</summary>
    [RelayCommand]
    private void ReviewDecision(string? decisionLabel) => _navigation.ReviewDecision(decisionLabel);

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
            (finding, decision) => DecisionEditing.ApplyDecision(target, finding, decision)));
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
    private bool CanRunRowAction(FindingRowViewModel? row) => ResolveTarget(row) is not null;

    private FindingRowViewModel? ResolveTarget(FindingRowViewModel? row)
        => row ?? SelectedFinding ?? Rows.Selected.FirstOrDefault();

    internal void NotifyRowActionsCanExecuteChanged()
    {
        InvestigateCommand.NotifyCanExecuteChanged();
        OpenContainingFolderCommand.NotifyCanExecuteChanged();
    }

    internal void NotifyBulkCanExecute() => ApplyBulkCommand.NotifyCanExecuteChanged();

    internal void RaiseFindingsMutated() => FindingsMutated?.Invoke();

    internal void RaiseSelectAllShown() => SelectAllShownRequested?.Invoke();

    internal void RaiseSummaryChanged()
    {
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(ActionableCount));
        SelectAllShownCommand.NotifyCanExecuteChanged();
    }

    internal void RefreshFilter() => Rows.Refresh();

    internal bool ShowChartsFlag
    {
        get => _showCharts;
        set => _showCharts = value;
    }

    internal void NotifyShowChartsChanged()
    {
        OnPropertyChanged(nameof(ShowCharts));
        OnPropertyChanged(nameof(ShowTableView));
    }
}
