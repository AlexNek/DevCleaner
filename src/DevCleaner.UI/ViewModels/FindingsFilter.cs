using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Filter state for the findings list: root, template, decision, status, age, minimum size and text
/// search, with option lists that follow the scanned findings.
/// </summary>
public sealed partial class FindingsFilter : ObservableObject
{
    public const string AllRoots = "All roots";
    public const string AllTemplates = "All templates";
    public const string AllDecisions = "All decisions";
    public const string AllStatuses = "All statuses";
    public const string AllAges = "All ages";
    public const string StaleAge = "Stale (older than threshold)";
    public const string RecentAge = "Not stale";

    private readonly FindingsFilterOptions _options;
    private readonly FindingsFilterMatcher _matcher;
    private bool _suspend;
    private bool _rebuildingOptions;
    private string _rootFilter = AllRoots;
    private string _templateFilter = AllTemplates;
    private string _decisionFilter = AllDecisions;
    private string _statusFilter = AllStatuses;
    private string _ageFilter = AllAges;
    private string _minSizeMbText = string.Empty;
    private string _searchText = string.Empty;
    private string _warningFilter = string.Empty;

    public FindingsFilter()
    {
        _options = new FindingsFilterOptions(this);
        _matcher = new FindingsFilterMatcher(this);
        DecisionFilterOptions = new ObservableCollection<string>(
            new[] { AllDecisions }.Concat(Enum.GetValues<CleanupDecision>().Select(DisplayFormat.DecisionLabel)));
        StatusFilterOptions = new ObservableCollection<string>(
            new[] { AllStatuses }.Concat(Enum.GetValues<FindingStatus>().Select(DisplayFormat.StatusLabel)));
    }

    /// <summary>Raised whenever a filter value changes and the visible list must be rebuilt.</summary>
    public event Action? Changed;

    public ObservableCollection<string> RootFilterOptions { get; } = [AllRoots];

    public ObservableCollection<string> TemplateFilterOptions { get; } = [AllTemplates];

    public ObservableCollection<string> DecisionFilterOptions { get; }

    public ObservableCollection<string> StatusFilterOptions { get; }

    public ObservableCollection<string> AgeFilterOptions { get; } = [AllAges, StaleAge, RecentAge];

    public string RootFilter
    {
        get => _rootFilter;
        set
        {
            if (_rebuildingOptions)
            {
                return;
            }

            SetOptionFilter(ref _rootFilter, Normalize(value, AllRoots), nameof(RootFilter));
        }
    }

    public string TemplateFilter
    {
        get => _templateFilter;
        set
        {
            if (_rebuildingOptions)
            {
                return;
            }

            SetOptionFilter(ref _templateFilter, Normalize(value, AllTemplates), nameof(TemplateFilter));
        }
    }

    public string DecisionFilter
    {
        get => _decisionFilter;
        set => SetFilter(ref _decisionFilter, Normalize(value, AllDecisions), nameof(DecisionFilter));
    }

    public string StatusFilter
    {
        get => _statusFilter;
        set => SetFilter(ref _statusFilter, Normalize(value, AllStatuses), nameof(StatusFilter));
    }

    public string AgeFilter
    {
        get => _ageFilter;
        set => SetFilter(ref _ageFilter, Normalize(value, AllAges), nameof(AgeFilter));
    }

    public string MinSizeMbText
    {
        get => _minSizeMbText;
        set => SetFilter(ref _minSizeMbText, value ?? string.Empty, nameof(MinSizeMbText));
    }

    public string SearchText
    {
        get => _searchText;
        set => SetFilter(ref _searchText, value ?? string.Empty, nameof(SearchText));
    }

    /// <summary>Warning category key filtering the rows; empty means all warnings.</summary>
    public string WarningFilter
    {
        get => _warningFilter;
        set => SetFilter(ref _warningFilter, value ?? string.Empty, nameof(WarningFilter));
    }

    /// <summary>True when the row satisfies every active filter.</summary>
    public bool Matches(FindingRowViewModel row) => _matcher.Matches(row);

    /// <summary>Rebuilds option lists from a new finding set and resets stale selections.</summary>
    public void RebuildOptions(IEnumerable<Finding> findings) => _options.RebuildOptions(findings);

    /// <summary>Adds filter options for a finding discovered incrementally.</summary>
    public void EnsureOption(Finding finding) => _options.EnsureOption(finding);

    // Internal members the option-list maintenance drives; the selected values and guard flags stay owned here.
    internal bool Suspending { get => _suspend; set => _suspend = value; }

    internal bool RebuildingOptions { get => _rebuildingOptions; set => _rebuildingOptions = value; }

    internal string RootFilterValue { get => _rootFilter; set => _rootFilter = value; }

    internal string TemplateFilterValue { get => _templateFilter; set => _templateFilter = value; }

    internal string WarningFilterValue { get => _warningFilter; set => _warningFilter = value; }

    internal void NotifyFiltersChanged()
    {
        OnPropertyChanged(nameof(RootFilter));
        OnPropertyChanged(nameof(TemplateFilter));
        OnPropertyChanged(nameof(WarningFilter));
    }

    [RelayCommand]
    private void ResetFilters()
    {
        _suspend = true;
        try
        {
            _rootFilter = AllRoots;
            _templateFilter = AllTemplates;
            _decisionFilter = AllDecisions;
            _statusFilter = AllStatuses;
            _ageFilter = AllAges;
            _minSizeMbText = string.Empty;
            _searchText = string.Empty;
            _warningFilter = string.Empty;
            OnPropertyChanged(nameof(RootFilter));
            OnPropertyChanged(nameof(TemplateFilter));
            OnPropertyChanged(nameof(DecisionFilter));
            OnPropertyChanged(nameof(StatusFilter));
            OnPropertyChanged(nameof(AgeFilter));
            OnPropertyChanged(nameof(MinSizeMbText));
            OnPropertyChanged(nameof(SearchText));
            OnPropertyChanged(nameof(WarningFilter));
        }
        finally
        {
            _suspend = false;
        }

        Changed?.Invoke();
    }

    private void SetFilter(ref string field, string value, string propertyName)
    {
        if (string.Equals(field, value, StringComparison.Ordinal))
        {
            return;
        }

        field = value;
        OnPropertyChanged(propertyName);
        if (!_suspend)
        {
            Changed?.Invoke();
        }
    }

    private void SetOptionFilter(ref string field, string value, string propertyName)
    {
        if (string.Equals(field, value, StringComparison.Ordinal))
        {
            // A bound ComboBox can push null or the fallback value when its list changes;
            // re-announcing the canonical value restores the box display.
            OnPropertyChanged(propertyName);
            return;
        }

        SetFilter(ref field, value, propertyName);
    }

    private static string Normalize(string? value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }
}
