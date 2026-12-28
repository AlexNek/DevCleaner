using System.Collections.ObjectModel;
using DevCleaner.Application;

namespace DevCleaner.UI.ViewModels;

/// <summary>Displays broad-root warnings and general scan warnings.</summary>
public sealed class ScanWarningsViewModel
{
    public ObservableCollection<RootWarning> RootWarnings { get; } = [];

    public ObservableCollection<string> ScanWarnings { get; } = [];

    /// <summary>Clears both warning lists before a new scan.</summary>
    public void Clear()
    {
        RootWarnings.Clear();
        ScanWarnings.Clear();
    }

    /// <summary>Populates warnings from a scan result without duplicating root warning messages.</summary>
    public void Populate(ScanResult result)
    {
        RootWarnings.Clear();
        foreach (var warning in result.RootWarnings)
        {
            RootWarnings.Add(warning);
        }

        ScanWarnings.Clear();
        var rootMessages = new HashSet<string>(result.RootWarnings.Select(warning => warning.Message), StringComparer.Ordinal);
        foreach (var warning in result.Warnings.Where(message => !rootMessages.Contains(message)))
        {
            ScanWarnings.Add(warning);
        }
    }
}
