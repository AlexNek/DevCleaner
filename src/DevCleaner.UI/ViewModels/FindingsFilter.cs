using System.Collections.ObjectModel;
using System.Globalization;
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
    private const long BytesPerMegabyte = 1024L * 1024L;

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
    public bool Matches(FindingRowViewModel row)
    {
        var finding = row.Finding;
        if (!FilterEquals(_rootFilter, AllRoots, finding.RootPath))
        {
            return false;
        }

        if (!FilterEquals(_templateFilter, AllTemplates, finding.TemplateName))
        {
            return false;
        }

        if (_warningFilter.Length > 0
            && !finding.Warnings.Any(warning => FindingWarningsSummary.MatchesCategory(warning, _warningFilter)))
        {
            return false;
        }

        if (!FilterEquals(_decisionFilter, AllDecisions, DisplayFormat.DecisionLabel(finding.Decision)))
        {
            return false;
        }

        if (!FilterEquals(_statusFilter, AllStatuses, DisplayFormat.StatusLabel(finding.Status)))
        {
            return false;
        }

        if (_ageFilter == StaleAge && !row.IsStale)
        {
            return false;
        }

        if (_ageFilter == RecentAge && row.IsStale)
        {
            return false;
        }

        if (TryGetMinSizeBytes(out var minBytes) && (finding.SizeBytes ?? 0) < minBytes)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            var search = _searchText.Trim();
            var matches = finding.Path.Contains(search, StringComparison.OrdinalIgnoreCase)
                || (finding.ProjectPath?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                || finding.TemplateName.Contains(search, StringComparison.OrdinalIgnoreCase)
                || finding.Warnings.Any(warning => warning.Contains(search, StringComparison.OrdinalIgnoreCase));
            if (!matches)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Rebuilds option lists from a new finding set and resets stale selections.</summary>
    public void RebuildOptions(IEnumerable<Finding> findings)
    {
        var roots = findings.Select(finding => finding.RootPath).ToList();
        var templates = findings.Select(finding => finding.TemplateName).ToList();
        _suspend = true;
        _rebuildingOptions = true;
        try
        {
            RebuildOptionList(RootFilterOptions, roots);
            RebuildOptionList(TemplateFilterOptions, templates);
            if (!RootFilterOptions.Contains(_rootFilter, StringComparer.OrdinalIgnoreCase))
            {
                _rootFilter = AllRoots;
            }

            if (!TemplateFilterOptions.Contains(_templateFilter, StringComparer.OrdinalIgnoreCase))
            {
                _templateFilter = AllTemplates;
            }

            _warningFilter = string.Empty;
        }
        finally
        {
            _rebuildingOptions = false;
            _suspend = false;
        }

        // Re-sync the boxes with the surviving selection once the option lists are updated.
        OnPropertyChanged(nameof(RootFilter));
        OnPropertyChanged(nameof(TemplateFilter));
        OnPropertyChanged(nameof(WarningFilter));
    }

    /// <summary>Adds filter options for a finding discovered incrementally.</summary>
    public void EnsureOption(Finding finding)
    {
        Ensure(RootFilterOptions, finding.RootPath, AllRoots);
        Ensure(TemplateFilterOptions, finding.TemplateName, AllTemplates);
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

    private bool TryGetMinSizeBytes(out long minBytes)
    {
        minBytes = 0;
        if (string.IsNullOrWhiteSpace(_minSizeMbText))
        {
            return false;
        }

        if (!double.TryParse(_minSizeMbText.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var megabytes)
            || megabytes <= 0)
        {
            return false;
        }

        minBytes = (long)(megabytes * BytesPerMegabyte);
        return true;
    }

    private static void RebuildOptionList(ObservableCollection<string> options, IEnumerable<string> values)
    {
        var all = options[0];
        var desired = new List<string> { all };
        desired.AddRange(values
            .Where(value => !string.Equals(value, all, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase));

        // The leading "All ..." entry (index 0) is never removed: removing it resets a bound
        // ComboBox (which pushes null through SelectedItem) and can leave the box blank after a scan.
        for (var index = options.Count - 1; index >= 1; index--)
        {
            if (!desired.Contains(options[index], StringComparer.OrdinalIgnoreCase))
            {
                options.RemoveAt(index);
            }
        }

        for (var target = 1; target < desired.Count; target++)
        {
            var existing = IndexOfOption(options, desired[target]);
            if (existing == target)
            {
                continue;
            }

            if (existing > target)
            {
                options.Move(existing, target);
            }
            else
            {
                options.Insert(target, desired[target]);
            }
        }
    }

    private static int IndexOfOption(ObservableCollection<string> options, string value)
    {
        for (var index = 0; index < options.Count; index++)
        {
            if (string.Equals(options[index], value, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    private static void Ensure(ObservableCollection<string> options, string value, string all)
    {
        if (string.Equals(value, all, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!options.Contains(value, StringComparer.OrdinalIgnoreCase))
        {
            options.Add(value);
        }
    }

    private static bool FilterEquals(string selected, string all, string value)
    {
        return string.Equals(selected, all, StringComparison.OrdinalIgnoreCase)
            || string.Equals(selected, value, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string? value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }
}
