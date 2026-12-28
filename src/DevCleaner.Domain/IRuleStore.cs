namespace DevCleaner.Domain;

/// <summary>
/// Loads built-in templates and persists user-created templates and custom rules as plain
/// JSON files. A missing file is an empty set; I/O errors are logged, never thrown.
/// </summary>
public interface IRuleStore
{
    /// <summary>Loads the read-only built-in templates shipped with the application.</summary>
    IReadOnlyList<CleanupTemplate> LoadBuiltInTemplates();

    /// <summary>Loads user-created templates.</summary>
    IReadOnlyList<CleanupTemplate> LoadUserTemplates();

    /// <summary>Loads user-created custom rules.</summary>
    IReadOnlyList<CustomRule> LoadCustomRules();

    /// <summary>Saves a user template (one file per template).</summary>
    void SaveUserTemplate(CleanupTemplate template);

    /// <summary>Deletes a user template; built-in templates are never deleted.</summary>
    void DeleteUserTemplate(string templateId);

    /// <summary>Saves a custom rule (one file per rule).</summary>
    void SaveCustomRule(CustomRule rule);

    /// <summary>Deletes a custom rule.</summary>
    void DeleteCustomRule(string ruleId);
}
