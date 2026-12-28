using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>A configured root folder with the user templates available for it.</summary>
public sealed class RootItemViewModel : ObservableObject
{
    public RootItemViewModel(
        string path,
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyCollection<string> enabledTemplateIds)
    {
        Path = path;
        Templates = new ObservableCollection<TemplateToggleViewModel>(
            CreateToggles(templates, enabledTemplateIds));
    }

    public string Path { get; }

    public ObservableCollection<TemplateToggleViewModel> Templates { get; }

    public IReadOnlyList<string> EnabledTemplateIds =>
        Templates.Where(template => template.IsEnabled).Select(template => template.TemplateId).ToList();

    /// <summary>Rebuilds the user-template toggles after rules changed, preserving current checked state.</summary>
    public void RebuildTemplates(IReadOnlyList<CleanupTemplate> templates)
    {
        var enabled = new HashSet<string>(EnabledTemplateIds, StringComparer.OrdinalIgnoreCase);
        Templates.Clear();
        foreach (var toggle in CreateToggles(templates, enabled))
        {
            Templates.Add(toggle);
        }
    }

    private static IEnumerable<TemplateToggleViewModel> CreateToggles(
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyCollection<string> enabled)
    {
        return templates
            .Where(template => !template.IsAutoDetected)
            .Select(template => new TemplateToggleViewModel(
                template.Id,
                template.Name,
                enabled.Contains(template.Id, StringComparer.OrdinalIgnoreCase)))
            .OrderBy(toggle => toggle.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(toggle => toggle.TemplateId, StringComparer.OrdinalIgnoreCase);
    }
}
