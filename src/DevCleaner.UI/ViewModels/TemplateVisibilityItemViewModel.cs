using CommunityToolkit.Mvvm.ComponentModel;

namespace DevCleaner.UI.ViewModels;

/// <summary>Checkable built-in template entry controlling whether the template is visible.</summary>
public sealed partial class TemplateVisibilityItemViewModel : ObservableObject
{
    public TemplateVisibilityItemViewModel(string templateId, string name, bool isVisible)
    {
        TemplateId = templateId;
        Name = name;
        _isVisible = isVisible;
    }

    public string TemplateId { get; }

    public string Name { get; }

    [ObservableProperty]
    private bool _isVisible;
}
