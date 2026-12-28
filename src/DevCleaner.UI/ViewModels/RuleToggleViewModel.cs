using CommunityToolkit.Mvvm.ComponentModel;

namespace DevCleaner.UI.ViewModels;

/// <summary>Checkable custom-rule entry for the active profile.</summary>
public sealed partial class RuleToggleViewModel : ObservableObject
{
    public RuleToggleViewModel(string ruleId, string name, bool isEnabled)
    {
        RuleId = ruleId;
        Name = name;
        _isEnabled = isEnabled;
    }

    public string RuleId { get; }

    public string Name { get; }

    [ObservableProperty]
    private bool _isEnabled;
}
