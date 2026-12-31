using System.Collections.ObjectModel;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Option-list maintenance for the findings filter: rebuilding the root/template option collections from
/// a new finding set and adding an option for an incrementally discovered finding. The filter owns the
/// selected values; this class updates the lists and re-syncs the surviving selection.
/// </summary>
public sealed class FindingsFilterOptions(FindingsFilter filter)
{
    /// <summary>Rebuilds option lists from a new finding set and resets stale selections.</summary>
    public void RebuildOptions(IEnumerable<Finding> findings)
    {
        var roots = findings.Select(finding => finding.RootPath).ToList();
        var templates = findings.Select(finding => finding.TemplateName).ToList();
        filter.Suspending = true;
        filter.RebuildingOptions = true;
        try
        {
            RebuildOptionList(filter.RootFilterOptions, roots);
            RebuildOptionList(filter.TemplateFilterOptions, templates);
            if (!filter.RootFilterOptions.Contains(filter.RootFilterValue, StringComparer.OrdinalIgnoreCase))
            {
                filter.RootFilterValue = FindingsFilter.AllRoots;
            }

            if (!filter.TemplateFilterOptions.Contains(filter.TemplateFilterValue, StringComparer.OrdinalIgnoreCase))
            {
                filter.TemplateFilterValue = FindingsFilter.AllTemplates;
            }

            filter.WarningFilterValue = string.Empty;
        }
        finally
        {
            filter.RebuildingOptions = false;
            filter.Suspending = false;
        }

        // Re-sync the boxes with the surviving selection once the option lists are updated.
        filter.NotifyFiltersChanged();
    }

    /// <summary>Adds filter options for a finding discovered incrementally.</summary>
    public void EnsureOption(Finding finding)
    {
        Ensure(filter.RootFilterOptions, finding.RootPath, FindingsFilter.AllRoots);
        Ensure(filter.TemplateFilterOptions, finding.TemplateName, FindingsFilter.AllTemplates);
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
}
