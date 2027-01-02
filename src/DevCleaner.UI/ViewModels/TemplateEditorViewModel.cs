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

    /// <summary>The save/delete chain queued last; the next one waits for it, so writes cannot commit in reverse order.</summary>
    private Task _operations = Task.CompletedTask;

    /// <summary>
    /// Templates whose confirmed deletion is queued or still writing. The chain runs a save clicked after that
    /// delete behind it, and that write would put the deleted template back on disk and in the list — so such a
    /// save is refused at the click instead (refactors/05 review pass 17).
    /// </summary>
    private readonly HashSet<string> _pendingDeletions = new(StringComparer.OrdinalIgnoreCase);

    public TemplateEditorViewModel(RuleAuthoringHandler ruleAuthoring, IDialogService dialogs)
    {
        _ruleAuthoring = ruleAuthoring;
        _dialogs = dialogs;
    }

    public ObservableCollection<TemplateListItemViewModel> Templates { get; } = [];

    /// <summary>The save or delete started last, including its persistence and list update; completed when idle.</summary>
    public Task PendingSave { get; private set; } = Task.CompletedTask;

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

    /// <summary>Reloads templates from the rule store off the calling thread and selects the first one.</summary>
    public async Task LoadAsync()
    {
        var selectedId = SelectedTemplate?.Template.Id;
        var templates = await _ruleAuthoring.LoadTemplatesAsync().ConfigureAwait(true);
        _loading = true;
        try
        {
            Templates.Clear();
            foreach (var template in templates)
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
    private Task SaveTemplateAsync()
    {
        // The row, its read-only guard and the draft are taken at request time: a save queued behind another write
        // must persist the template the user was looking at when they clicked, not whatever row or draft the
        // editor has since moved to.
        var selected = SelectedTemplate;
        if (selected is null)
        {
            StatusMessage = "Select a template to save.";
            return Task.CompletedTask;
        }

        if (selected.Template.IsBuiltIn)
        {
            StatusMessage = "Built-in templates are read-only; duplicate it into a user template first.";
            return Task.CompletedTask;
        }

        if (_pendingDeletions.Contains(selected.Template.Id))
        {
            StatusMessage = $"Template '{selected.Template.Name}' is being deleted; its save was not applied.";
            return Task.CompletedTask;
        }

        var draft = CurrentDraft();
        return QueueOperation(() => SaveTemplateCoreAsync(selected, draft));
    }

    private async Task SaveTemplateCoreAsync(TemplateListItemViewModel selected, TemplateDraft draft)
    {
        var template = draft.ApplyTo(selected.Template);
        var result = await _ruleAuthoring.SaveTemplateAsync(template).ConfigureAwait(true);
        if (!result.Saved)
        {
            StatusMessage = string.Join(" ", result.Errors);
            return;
        }

        // The write ran without the UI waiting on it, so the editor may have moved on: the user can be on another
        // row, or have typed further into this one. The row still has to take the record that reached the store, but
        // the selection may not be stolen and the fields may not be reloaded over a newer draft.
        var stillSelected = ReferenceEquals(SelectedTemplate, selected);
        ReplaceAndSelect(
            new TemplateListItemViewModel(template),
            keepSelection: stillSelected,
            reloadFields: stillSelected && draft.Equals(CurrentDraft()));
        StatusMessage = $"Saved template '{template.Name}'.";
    }

    [RelayCommand]
    private Task DeleteTemplateAsync()
    {
        // The row and the confirmation are taken at request time, as before: the dialog runs a nested message
        // frame, and asking inside the queued body would prompt after earlier writes had already moved things on.
        var selected = SelectedTemplate;
        if (selected is null)
        {
            return Task.CompletedTask;
        }

        if (selected.Template.IsBuiltIn)
        {
            StatusMessage = "Built-in templates cannot be deleted.";
            return Task.CompletedTask;
        }

        var target = selected.Template;
        if (!_dialogs.Confirm("Delete template", $"Delete user template '{target.Name}'? Roots referencing it lose the rule."))
        {
            return Task.CompletedTask;
        }

        return QueueOperation(() => DeleteTemplateCoreAsync(target));
    }

    private async Task DeleteTemplateCoreAsync(CleanupTemplate target)
    {
        // Registered here rather than with the confirmation so the refusal window is exactly the delete's own
        // work: if that work fails, the template is still listed and a later save of it is legitimate again.
        _pendingDeletions.Add(target.Id);
        try
        {
            await _ruleAuthoring.DeleteUserTemplateAsync(target.Id).ConfigureAwait(true);
        }
        finally
        {
            _pendingDeletions.Remove(target.Id);
        }

        // Removed by the id that was deleted rather than by the row captured above: a save queued ahead of the
        // delete replaced that row with a new list item, so the captured object was no longer in the list while
        // the template it named still was. The selection only moves when it was still sitting on the deleted row —
        // otherwise the completion would drop the user off the template they had gone on to.
        var selectionWasOnTarget = SelectedTemplate is null
            || string.Equals(SelectedTemplate.Template.Id, target.Id, StringComparison.OrdinalIgnoreCase);
        _loading = true;
        try
        {
            for (var i = Templates.Count - 1; i >= 0; i--)
            {
                if (string.Equals(Templates[i].Template.Id, target.Id, StringComparison.OrdinalIgnoreCase))
                {
                    Templates.RemoveAt(i);
                }
            }

            if (selectionWasOnTarget)
            {
                SelectedTemplate = Templates.FirstOrDefault();
            }
        }
        finally
        {
            _loading = false;
        }

        if (selectionWasOnTarget)
        {
            LoadFields(SelectedTemplate?.Template);
        }

        StatusMessage = $"Deleted template '{target.Name}'.";
    }

    /// <summary>
    /// Queues a save or delete behind the one already running, including its persistence and list update, so a
    /// held save completing after a delete cannot commit in reverse order and put the deleted row back.
    /// </summary>
    private Task QueueOperation(Func<Task> operation)
    {
        var queued = RunQueuedAsync(operation, _operations);
        _operations = queued;
        PendingSave = queued;
        return queued;
    }

    private static async Task RunQueuedAsync(Func<Task> operation, Task previous)
    {
        if (!previous.IsCompleted)
        {
            try
            {
                await previous.ConfigureAwait(true);
            }
            catch
            {
                // A write that faulted must not strand the operations queued behind it.
            }
        }

        await operation().ConfigureAwait(true);
    }

    private void ReplaceAndSelect(
        TemplateListItemViewModel item,
        bool keepSelection = true,
        bool reloadFields = true) => EditorCollection.ReplaceAndSelect(
        Templates,
        item,
        entry => entry.Template.Id,
        value => _loading = value,
        entry =>
        {
            if (keepSelection)
            {
                SelectedTemplate = entry;
            }
        },
        entry =>
        {
            if (reloadFields)
            {
                LoadFields(entry.Template);
            }
        });

    private void LoadFields(CleanupTemplate? template)
    {
        var draft = TemplateDraft.From(template);
        Name = draft.Name;
        Description = draft.Description;
        CandidateDirectoryNamesText = draft.CandidateDirectoryNamesText;
        MarkerPatternsText = draft.MarkerPatternsText;
        ExcludedNamesText = draft.ExcludedNamesText;
        Warning = draft.Warning;
        Consequence = draft.Consequence;
        Scope = draft.Scope;
        SuggestedDecision = draft.SuggestedDecision;
        IsBuildArtifact = draft.IsBuildArtifact;
        IsDependencyFolder = draft.IsDependencyFolder;
        IsGeneratedOutput = draft.IsGeneratedOutput;
        RequiresOutputEvidence = draft.RequiresOutputEvidence;
    }

    private TemplateDraft CurrentDraft() => new(
        Name,
        Description,
        CandidateDirectoryNamesText,
        MarkerPatternsText,
        ExcludedNamesText,
        Warning,
        Consequence,
        Scope,
        SuggestedDecision,
        IsBuildArtifact,
        IsDependencyFolder,
        IsGeneratedOutput,
        RequiresOutputEvidence);
}
