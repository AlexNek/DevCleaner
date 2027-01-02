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

    /// <summary>The save/delete chain queued last; the next one waits for it, so writes cannot commit in reverse order.</summary>
    private Task _operations = Task.CompletedTask;

    /// <summary>
    /// Rules whose confirmed deletion is queued or still writing. The chain runs a save clicked after that delete
    /// behind it, and that write would put the deleted rule back on disk and in the list — so such a save is
    /// refused at the click instead (refactors/05 review pass 17).
    /// </summary>
    private readonly HashSet<string> _pendingDeletions = new(StringComparer.OrdinalIgnoreCase);

    public CustomRuleEditorViewModel(RuleAuthoringHandler ruleAuthoring, IDialogService dialogs)
    {
        _ruleAuthoring = ruleAuthoring;
        _dialogs = dialogs;
    }

    public ObservableCollection<CustomRuleListItemViewModel> Rules { get; } = [];

    /// <summary>The save or delete started last, including its persistence and list update; completed when idle.</summary>
    public Task PendingSave { get; private set; } = Task.CompletedTask;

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

    /// <summary>Reloads custom rules from the rule store off the calling thread.</summary>
    public async Task LoadAsync()
    {
        var selectedId = SelectedRule?.Rule.Id;
        var rules = await _ruleAuthoring.LoadCustomRulesAsync().ConfigureAwait(true);
        _loading = true;
        try
        {
            Rules.Clear();
            foreach (var rule in rules)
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
    private Task SaveRuleAsync()
    {
        // The row and the draft are taken at request time: a save queued behind another write must persist what
        // the user was looking at when they clicked, not whatever row the selection has since moved to and not
        // whatever has since been typed into a different one.
        var selected = SelectedRule;
        if (selected is null)
        {
            StatusMessage = "Select or create a custom rule to save.";
            return Task.CompletedTask;
        }

        if (_pendingDeletions.Contains(selected.Rule.Id))
        {
            StatusMessage = $"Custom rule '{selected.Rule.Name}' is being deleted; its save was not applied.";
            return Task.CompletedTask;
        }

        var draft = CurrentDraft();
        return QueueOperation(() => SaveRuleCoreAsync(selected, draft));
    }

    private async Task SaveRuleCoreAsync(CustomRuleListItemViewModel selected, CustomRuleDraft draft)
    {
        var rule = draft.Apply(selected.Rule.Id);
        var result = await _ruleAuthoring.SaveCustomRuleAsync(rule).ConfigureAwait(true);
        if (!result.Saved)
        {
            StatusMessage = string.Join(" ", result.Errors);
            return;
        }

        // The write ran without the UI waiting on it, so the editor may have moved on: the user can be on another
        // row, or have typed further into this one. The row still has to take the record that reached the store, but
        // the selection may not be stolen and the fields may not be reloaded over a newer draft.
        var stillSelected = ReferenceEquals(SelectedRule, selected);
        ReplaceAndSelect(
            new CustomRuleListItemViewModel(rule),
            keepSelection: stillSelected,
            reloadFields: stillSelected && draft.Equals(CurrentDraft()));
        StatusMessage = $"Saved custom rule '{rule.Name}'.";
    }

    [RelayCommand]
    private Task DeleteRuleAsync()
    {
        // The row and the confirmation are taken at request time, as before: the dialog runs a nested message
        // frame, and asking inside the queued body would prompt after earlier writes had already moved things on.
        var selected = SelectedRule;
        if (selected is null)
        {
            return Task.CompletedTask;
        }

        var target = selected.Rule;
        if (!_dialogs.Confirm("Delete custom rule", $"Delete custom rule '{target.Name}'? Profiles referencing it lose the rule."))
        {
            return Task.CompletedTask;
        }

        return QueueOperation(() => DeleteRuleCoreAsync(target));
    }

    private async Task DeleteRuleCoreAsync(CustomRule target)
    {
        // Registered here rather than with the confirmation so the refusal window is exactly the delete's own
        // work: if that work fails, the rule is still listed and a later save of it is legitimate again.
        _pendingDeletions.Add(target.Id);
        try
        {
            await _ruleAuthoring.DeleteCustomRuleAsync(target.Id).ConfigureAwait(true);
        }
        finally
        {
            _pendingDeletions.Remove(target.Id);
        }

        // Removed by the id that was deleted rather than by the row captured above: a save queued ahead of the
        // delete replaced that row with a new list item, so the captured object was no longer in the list while
        // the rule it named still was. The selection only moves when it was still sitting on the deleted row —
        // otherwise the completion would drop the user off the rule they had gone on to.
        var selectionWasOnTarget = SelectedRule is null
            || string.Equals(SelectedRule.Rule.Id, target.Id, StringComparison.OrdinalIgnoreCase);
        _loading = true;
        try
        {
            for (var i = Rules.Count - 1; i >= 0; i--)
            {
                if (string.Equals(Rules[i].Rule.Id, target.Id, StringComparison.OrdinalIgnoreCase))
                {
                    Rules.RemoveAt(i);
                }
            }

            if (selectionWasOnTarget)
            {
                SelectedRule = Rules.FirstOrDefault();
            }
        }
        finally
        {
            _loading = false;
        }

        if (selectionWasOnTarget)
        {
            LoadFields(SelectedRule?.Rule);
        }

        StatusMessage = $"Deleted custom rule '{target.Name}'.";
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
        CustomRuleListItemViewModel item,
        bool keepSelection = true,
        bool reloadFields = true) => EditorCollection.ReplaceAndSelect(
        Rules,
        item,
        entry => entry.Rule.Id,
        value => _loading = value,
        entry =>
        {
            if (keepSelection)
            {
                SelectedRule = entry;
            }
        },
        entry =>
        {
            if (reloadFields)
            {
                LoadFields(entry.Rule);
            }
        });

    private void LoadFields(CustomRule? rule)
    {
        var draft = CustomRuleDraft.From(rule);
        Name = draft.Name;
        Description = draft.Description;
        DirectoryName = draft.DirectoryName;
        RelativePathPattern = draft.RelativePathPattern;
        RequiredProjectMarkersText = draft.RequiredProjectMarkersText;
        Scope = draft.Scope;
        ExcludedNamesText = draft.ExcludedNamesText;
        ExcludedPathsText = draft.ExcludedPathsText;
        Warning = draft.Warning;
    }

    private CustomRuleDraft CurrentDraft() => new(
        Name,
        Description,
        DirectoryName,
        RelativePathPattern,
        RequiredProjectMarkersText,
        Scope,
        ExcludedPathsText,
        ExcludedNamesText,
        Warning);
}
