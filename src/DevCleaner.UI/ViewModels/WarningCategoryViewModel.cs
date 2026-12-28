using CommunityToolkit.Mvvm.ComponentModel;

namespace DevCleaner.UI.ViewModels;

/// <summary>Clickable review chip for one warning category in the selected group's warning banner.</summary>
public sealed class WarningCategoryViewModel : ObservableObject
{
    private bool _isActive;

    public WarningCategoryViewModel(string key, string text, int findingCount, string sampleWarning)
    {
        Key = key;
        Text = text;
        FindingCount = findingCount;
        SampleWarning = sampleWarning;
    }

    /// <summary>Category key matched against finding warnings by the filter.</summary>
    public string Key { get; }

    /// <summary>Short category label without path-specific details.</summary>
    public string Text { get; }

    /// <summary>Number of findings in the selected group that carry this warning category.</summary>
    public int FindingCount { get; }

    /// <summary>One representative full warning text, used in the tooltip.</summary>
    public string SampleWarning { get; }

    /// <summary>Banner chip text with the finding count.</summary>
    public string Label => $"{Text} — {FindingCount:N0}";

    public string ToolTip => string.Equals(SampleWarning, Text, StringComparison.Ordinal)
        ? $"{Text} — {FindingCount:N0} findings. Click to show only findings with this warning."
        : $"{Text} — {FindingCount:N0} findings. Click to show only findings with this warning.{Environment.NewLine}Example: {SampleWarning}";

    /// <summary>True when the findings table is filtered to this warning category.</summary>
    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }
}
