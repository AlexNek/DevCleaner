using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Custom rule authoring: create, edit, validate/save and delete user-created directory rules.
/// </summary>
public sealed partial class CustomRuleEditorViewModel : ObservableObject
{
    private readonly RuleAuthoringHandler _ruleAuthoring;
    private readonly IDialogService _dialogs;
    private bool _loading;

    public CustomRuleEditorViewModel(RuleAuthoringHandler ruleAuthoring, IDialogService dialogs)
    {
        _ruleAuthoring = ruleAuthoring;
        _dialogs = dialogs;
    }

    public ObservableCollection<CustomRuleListItemViewModel> Rules { get; } = [];

    public IReadOnlyList<ScopeOption> ScopeOptions => ScopeOption.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedRule))]
    private CustomRuleListItemViewModel? _selectedRule;

    public bool HasSelectedRule => SelectedRule is not null;

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string _directoryName = string.Empty;
    [ObservableProperty] private string _relativePathPattern = string.Empty;
    [ObservableProperty] private string _requiredProjectMarkersText = string.Empty;
    [ObservableProperty] private TemplateScope _scope = TemplateScope.DirectProjectChild;
    [ObservableProperty] private string _excludedNamesText = string.Empty;
    [ObservableProperty] private string _excludedPathsText = string.Empty;
    [ObservableProperty] private string _warning = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

    partial void OnSelectedRuleChanged(CustomRuleListItemViewModel? value)
    {
        if (_loading)
        {
            return;
        }

        LoadFields(value?.Rule);
    }

    /// <summary>Reloads custom rules from the rule store.</summary>
    public void Load()
    {
        var selectedId = SelectedRule?.Rule.Id;
        _loading = true;
        try
        {
            Rules.Clear();
            foreach (var rule in _ruleAuthoring.LoadCustomRules())
            {
                Rules.Add(new CustomRuleListItemViewModel(rule));
            }

            SelectedRule = Rules.FirstOrDefault(item =>
                    string.Equals(item.Rule.Id, selectedId, StringComparison.OrdinalIgnoreCase))
                ?? Rules.FirstOrDefault();
        }
        finally
        {
            _loading = false;
        }

        LoadFields(SelectedRule?.Rule);
    }

    [RelayCommand]
    private void NewRule()
    {
        var rule = new CustomRule
        {
            Id = $"rule-{Guid.NewGuid():N}",
            Name = "New rule",
        };
        ReplaceAndSelect(new CustomRuleListItemViewModel(rule));
        StatusMessage = "New custom rule created; fill in the match fields and save.";
    }

    [RelayCommand]
    private void SaveRule()
    {
        var selected = SelectedRule;
        if (selected is null)
        {
            StatusMessage = "Select or create a custom rule to save.";
            return;
        }

        var rule = new CustomRule
        {
            Id = selected.Rule.Id,
            Name = Name.Trim(),
            Description = Description.Trim(),
            DirectoryName = string.IsNullOrWhiteSpace(DirectoryName) ? null : DirectoryName.Trim(),
            RelativePathPattern = string.IsNullOrWhiteSpace(RelativePathPattern) ? null : RelativePathPattern.Trim(),
            RequiredProjectMarkers = SplitList(RequiredProjectMarkersText),
            Scope = Scope,
            ExcludedPaths = SplitList(ExcludedPathsText),
            ExcludedNames = SplitList(ExcludedNamesText),
            Warning = Warning.Trim(),
        };
        var result = _ruleAuthoring.SaveCustomRule(rule);
        if (!result.Saved)
        {
            StatusMessage = string.Join(" ", result.Errors);
            return;
        }

        ReplaceAndSelect(new CustomRuleListItemViewModel(rule));
        StatusMessage = $"Saved custom rule '{rule.Name}'.";
    }

    [RelayCommand]
    private void DeleteRule()
    {
        var selected = SelectedRule;
        if (selected is null)
        {
            return;
        }

        var target = selected.Rule;
        if (!_dialogs.Confirm("Delete custom rule", $"Delete custom rule '{target.Name}'? Profiles referencing it lose the rule."))
        {
            return;
        }

        _ruleAuthoring.DeleteCustomRule(target.Id);
        _loading = true;
        try
        {
            Rules.Remove(selected);
            SelectedRule = Rules.FirstOrDefault();
        }
        finally
        {
            _loading = false;
        }

        LoadFields(SelectedRule?.Rule);
        StatusMessage = $"Deleted custom rule '{target.Name}'.";
    }

    private void ReplaceAndSelect(CustomRuleListItemViewModel item)
    {
        var index = -1;
        for (var i = 0; i < Rules.Count; i++)
        {
            if (string.Equals(Rules[i].Rule.Id, item.Rule.Id, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        _loading = true;
        try
        {
            if (index >= 0)
            {
                Rules[index] = item;
            }
            else
            {
                Rules.Add(item);
            }

            SelectedRule = item;
        }
        finally
        {
            _loading = false;
        }

        LoadFields(item.Rule);
    }

    private void LoadFields(CustomRule? rule)
    {
        Name = rule?.Name ?? string.Empty;
        Description = rule?.Description ?? string.Empty;
        DirectoryName = rule?.DirectoryName ?? string.Empty;
        RelativePathPattern = rule?.RelativePathPattern ?? string.Empty;
        RequiredProjectMarkersText = rule is null ? string.Empty : string.Join(", ", rule.RequiredProjectMarkers);
        Scope = rule?.Scope ?? TemplateScope.DirectProjectChild;
        ExcludedNamesText = rule is null ? string.Empty : string.Join(", ", rule.ExcludedNames);
        ExcludedPathsText = rule is null ? string.Empty : string.Join(", ", rule.ExcludedPaths);
        Warning = rule?.Warning ?? string.Empty;
    }

    private static IReadOnlyList<string> SplitList(string text)
    {
        return text
            .Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(item => item.Length > 0)
            .ToList();
    }
}
