using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>List item for a user-created custom rule.</summary>
public sealed class CustomRuleListItemViewModel
{
    public CustomRuleListItemViewModel(CustomRule rule)
    {
        Rule = rule;
    }

    /// <summary>The underlying custom rule.</summary>
    public CustomRule Rule { get; }

    public string DisplayName => Rule.Name;
}
