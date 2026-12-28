using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Template authoring: browse built-in and user templates, create/duplicate user templates,
/// edit and save them, and delete user templates. Built-in templates are read-only.
/// </summary>
public sealed partial class TemplateEditorViewModel : ObservableObject
{
    private readonly RuleAuthoringHandler _ruleAuthoring;
    private readonly IDialogService _dialogs;
    private bool _loading;

    public TemplateEditorViewModel(RuleAuthoringHandler ruleAuthoring, IDialogService dialogs)
    {
        _ruleAuthoring = ruleAuthoring;
        _dialogs = dialogs;
    }

    public ObservableCollection<TemplateListItemViewModel> Templates { get; } = [];

    public IReadOnlyList<ScopeOption> ScopeOptions => ScopeOption.All;

    public IReadOnlyList<DecisionOption> DecisionOptions => DecisionOption.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditable))]
    private TemplateListItemViewModel? _selectedTemplate;

    public bool IsEditable => SelectedTemplate is { Template.IsBuiltIn: false };

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string _candidateDirectoryNamesText = string.Empty;
    [ObservableProperty] private string _markerPatternsText = string.Empty;
    [ObservableProperty] private string _excludedNamesText = string.Empty;
    [ObservableProperty] private string _warning = string.Empty;
    [ObservableProperty] private string _consequence = string.Empty;
    [ObservableProperty] private TemplateScope _scope = TemplateScope.DirectProjectChild;
    [ObservableProperty] private CleanupDecision _suggestedDecision = CleanupDecision.Recycle;
    [ObservableProperty] private bool _isBuildArtifact = true;
    [ObservableProperty] private bool _isDependencyFolder;
    [ObservableProperty] private bool _isGeneratedOutput;
    [ObservableProperty] private bool _requiresOutputEvidence;
    [ObservableProperty] private string _statusMessage = string.Empty;

    partial void OnSelectedTemplateChanged(TemplateListItemViewModel? value)
    {
        if (_loading)
        {
            return;
        }

        LoadFields(value?.Template);
    }

    /// <summary>Reloads templates from the rule store and selects the first one.</summary>
    public void Load()
    {
        var selectedId = SelectedTemplate?.Template.Id;
        _loading = true;
        try
        {
            Templates.Clear();
            foreach (var template in _ruleAuthoring.LoadTemplates())
            {
                Templates.Add(new TemplateListItemViewModel(template));
            }

            SelectedTemplate = Templates.FirstOrDefault(item =>
                    string.Equals(item.Template.Id, selectedId, StringComparison.OrdinalIgnoreCase))
                ?? Templates.FirstOrDefault();
        }
        finally
        {
            _loading = false;
        }

        LoadFields(SelectedTemplate?.Template);
    }

    [RelayCommand]
    private void NewTemplate()
    {
        var template = new CleanupTemplate
        {
            Id = $"user-{Guid.NewGuid():N}",
            Name = "New template",
            IsBuiltIn = false,
            IsBuildArtifact = true,
        };
        ReplaceAndSelect(new TemplateListItemViewModel(template));
        StatusMessage = "New user template created; edit it and save to keep it.";
    }

    [RelayCommand]
    private void DuplicateTemplate()
    {
        if (SelectedTemplate is null)
        {
            StatusMessage = "Select a template to duplicate.";
            return;
        }

        var copy = RuleAuthoringHandler.DuplicateTemplate(SelectedTemplate.Template);
        ReplaceAndSelect(new TemplateListItemViewModel(copy));
        StatusMessage = "Duplicated into an editable user template; save to keep it.";
    }

    [RelayCommand]
    private void SaveTemplate()
    {
        var selected = SelectedTemplate;
        if (selected is null)
        {
            StatusMessage = "Select a template to save.";
            return;
        }

        if (selected.Template.IsBuiltIn)
        {
            StatusMessage = "Built-in templates are read-only; duplicate it into a user template first.";
            return;
        }

        var template = selected.Template with
        {
            Name = Name.Trim(),
            Description = Description.Trim(),
            CandidateDirectoryNames = SplitList(CandidateDirectoryNamesText),
            MarkerPatterns = SplitList(MarkerPatternsText),
            Scope = Scope,
            ExcludedNames = SplitList(ExcludedNamesText),
            Warning = Warning.Trim(),
            Consequence = Consequence.Trim(),
            SuggestedDecision = SuggestedDecision,
            IsBuildArtifact = IsBuildArtifact,
            IsDependencyFolder = IsDependencyFolder,
            IsGeneratedOutput = IsGeneratedOutput,
            RequiresOutputEvidence = RequiresOutputEvidence,
            IsBuiltIn = false,
        };
        var result = _ruleAuthoring.SaveTemplate(template);
        if (!result.Saved)
        {
            StatusMessage = string.Join(" ", result.Errors);
            return;
        }

        ReplaceAndSelect(new TemplateListItemViewModel(template));
        StatusMessage = $"Saved template '{template.Name}'.";
    }

    [RelayCommand]
    private void DeleteTemplate()
    {
        var selected = SelectedTemplate;
        if (selected is null)
        {
            return;
        }

        if (selected.Template.IsBuiltIn)
        {
            StatusMessage = "Built-in templates cannot be deleted.";
            return;
        }

        var target = selected.Template;
        if (!_dialogs.Confirm("Delete template", $"Delete user template '{target.Name}'? Roots referencing it lose the rule."))
        {
            return;
        }

        _ruleAuthoring.DeleteUserTemplate(target.Id);
        _loading = true;
        try
        {
            Templates.Remove(selected);
            SelectedTemplate = Templates.FirstOrDefault();
        }
        finally
        {
            _loading = false;
        }

        LoadFields(SelectedTemplate?.Template);
        StatusMessage = $"Deleted template '{target.Name}'.";
    }

    private void ReplaceAndSelect(TemplateListItemViewModel item)
    {
        var index = -1;
        for (var i = 0; i < Templates.Count; i++)
        {
            if (string.Equals(Templates[i].Template.Id, item.Template.Id, StringComparison.OrdinalIgnoreCase))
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
                Templates[index] = item;
            }
            else
            {
                Templates.Add(item);
            }

            SelectedTemplate = item;
        }
        finally
        {
            _loading = false;
        }

        LoadFields(item.Template);
    }

    private void LoadFields(CleanupTemplate? template)
    {
        Name = template?.Name ?? string.Empty;
        Description = template?.Description ?? string.Empty;
        CandidateDirectoryNamesText = template is null ? string.Empty : string.Join(", ", template.CandidateDirectoryNames);
        MarkerPatternsText = template is null ? string.Empty : string.Join(", ", template.MarkerPatterns);
        ExcludedNamesText = template is null ? string.Empty : string.Join(", ", template.ExcludedNames);
        Warning = template?.Warning ?? string.Empty;
        Consequence = template?.Consequence ?? string.Empty;
        Scope = template?.Scope ?? TemplateScope.DirectProjectChild;
        SuggestedDecision = template?.SuggestedDecision ?? CleanupDecision.Recycle;
        IsBuildArtifact = template?.IsBuildArtifact ?? true;
        IsDependencyFolder = template?.IsDependencyFolder ?? false;
        IsGeneratedOutput = template?.IsGeneratedOutput ?? false;
        RequiresOutputEvidence = template?.RequiresOutputEvidence ?? false;
    }

    private static IReadOnlyList<string> SplitList(string text)
    {
        return text
            .Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(item => item.Length > 0)
            .ToList();
    }
}
