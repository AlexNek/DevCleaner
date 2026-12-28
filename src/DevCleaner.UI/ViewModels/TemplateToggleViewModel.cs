using CommunityToolkit.Mvvm.ComponentModel;

namespace DevCleaner.UI.ViewModels;

/// <summary>Checkable user-template entry for one configured root.</summary>
public sealed partial class TemplateToggleViewModel : ObservableObject
{
    public TemplateToggleViewModel(string templateId, string name, bool isEnabled)
    {
        TemplateId = templateId;
        Name = name;
        _isEnabled = isEnabled;
    }

    public string TemplateId { get; }

    public string Name { get; }

    [ObservableProperty]
    private bool _isEnabled;
}
