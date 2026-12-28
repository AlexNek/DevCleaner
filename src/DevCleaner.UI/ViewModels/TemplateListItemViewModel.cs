using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>List item for a built-in or user cleanup template.</summary>
public sealed class TemplateListItemViewModel
{
    public TemplateListItemViewModel(CleanupTemplate template)
    {
        Template = template;
    }

    /// <summary>The underlying template.</summary>
    public CleanupTemplate Template { get; }

    public string DisplayName => $"{Template.Name} ({(Template.IsBuiltIn ? "built-in" : "user")})";
}
