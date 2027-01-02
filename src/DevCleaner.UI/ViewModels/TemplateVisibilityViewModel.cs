using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Built-in template visibility: choose which built-in templates participate in scans.
/// All built-in templates are visible by default.
/// </summary>
public sealed partial class TemplateVisibilityViewModel : ObservableObject
{
    private readonly RuleAuthoringHandler _ruleAuthoring;
    private readonly SettingsHandler _settingsHandler;

    public TemplateVisibilityViewModel(RuleAuthoringHandler ruleAuthoring, SettingsHandler settingsHandler)
    {
        _ruleAuthoring = ruleAuthoring;
        _settingsHandler = settingsHandler;
    }

    public ObservableCollection<TemplateVisibilityItemViewModel> Templates { get; } = [];

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>
    /// The settings write the last Save started, or a completed task when nothing is pending. The caller that
    /// reloads the settings once the dialog is closed waits on this so it does not read back the record from
    /// before the change. Completion only — a write that fails is reported by the Save command that ran it.
    /// </summary>
    public Task PendingSave { get; private set; } = Task.CompletedTask;

    /// <summary>Builds the checklist of built-in templates from the saved hidden identifiers.</summary>
    public async Task LoadAsync(UserSettings settings)
    {
        var hidden = new HashSet<string>(settings.HiddenBuiltInTemplateIds ?? [], StringComparer.OrdinalIgnoreCase);
        Templates.Clear();
        var templates = await _ruleAuthoring.LoadTemplatesAsync().ConfigureAwait(true);
        var builtIns = templates
            .Where(template => template.IsBuiltIn)
            .OrderBy(template => template.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(template => template.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var template in builtIns)
        {
            Templates.Add(new TemplateVisibilityItemViewModel(template.Id, template.Name, !hidden.Contains(template.Id)));
        }

        StatusMessage = string.Empty;
    }

    [RelayCommand]
    private void ShowAll()
    {
        SetAllVisible(true);
    }

    [RelayCommand]
    private void HideAll()
    {
        SetAllVisible(false);
    }

    [RelayCommand]
    private Task SaveAsync()
    {
        var write = SaveCoreAsync();
        PendingSave = write.ContinueWith(static _ => { }, TaskScheduler.Default);
        return write;
    }

    private async Task SaveCoreAsync()
    {
        var hidden = Templates
            .Where(item => !item.IsVisible)
            .Select(item => item.TemplateId)
            .ToList();
        // The same update gate the General tab's save takes, so the two tabs cannot each read the record before
        // the other has written and then persist over it (losing, say, the retention the General tab just saved).
        await _settingsHandler.UpdateAsync(latest => latest with { HiddenBuiltInTemplateIds = hidden }).ConfigureAwait(true);
        StatusMessage = hidden.Count == 0
            ? "All built-in templates are visible."
            : $"Saved visible templates; {hidden.Count} built-in template(s) hidden.";
    }

    private void SetAllVisible(bool visible)
    {
        foreach (var item in Templates)
        {
            item.IsVisible = visible;
        }
    }
}
