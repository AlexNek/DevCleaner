namespace DevCleaner.UI.ViewModels;

/// <summary>One grouped warning category of a finding group with its finding count.</summary>
internal sealed record FindingWarningCategory(string Key, string Text, int FindingCount, string SampleWarning);
