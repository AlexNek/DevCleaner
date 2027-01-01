using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>Settings window state: general settings, built-in template visibility, template authoring and custom-rule authoring.</summary>
public sealed class SettingsViewModel
{
    public SettingsViewModel(
        GeneralSettingsViewModel general,
        TemplateVisibilityViewModel visibility,
        TemplateEditorViewModel templates,
        CustomRuleEditorViewModel customRules)
    {
        General = general;
        Visibility = visibility;
        Templates = templates;
        CustomRules = customRules;
    }

    public GeneralSettingsViewModel General { get; }

    public TemplateVisibilityViewModel Visibility { get; }

    public TemplateEditorViewModel Templates { get; }

    public CustomRuleEditorViewModel CustomRules { get; }

    /// <summary>
    /// The settings writes either tab has started and that has not reached the store yet. Closing the dialog does
    /// not wait for them, so whoever reloads the settings afterwards joins them first — otherwise the reload reads
    /// the record as it looked before the change and the app goes back to the old values.
    /// </summary>
    public Task PendingPersistence => Task.WhenAll(General.PendingSave, Visibility.PendingSave);

    /// <summary>Loads settings, built-in template visibility, templates and custom rules into the editors.</summary>
    public async Task LoadAsync(UserSettings settings)
    {
        General.Load(settings);
        await Visibility.LoadAsync(settings).ConfigureAwait(true);
        await Templates.LoadAsync().ConfigureAwait(true);
        await CustomRules.LoadAsync().ConfigureAwait(true);
    }
}
