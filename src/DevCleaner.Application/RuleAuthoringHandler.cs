using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Rule authoring workflow: loads built-in templates and user templates/custom rules, duplicates
/// a built-in template into an editable user copy, and validates/saves/deletes user rules.
/// Built-ins are never modified or deleted.
/// </summary>
public sealed class RuleAuthoringHandler
{
    private readonly IRuleStore _ruleStore;

    public RuleAuthoringHandler(IRuleStore ruleStore)
    {
        _ruleStore = ruleStore;
    }

    /// <summary>Loads built-in templates followed by user templates.</summary>
    public IReadOnlyList<CleanupTemplate> LoadTemplates()
    {
        return _ruleStore.LoadBuiltInTemplates()
            .Concat(_ruleStore.LoadUserTemplates())
            .ToList();
    }

    /// <summary>Loads user-created custom rules.</summary>
    public IReadOnlyList<CustomRule> LoadCustomRules()
    {
        return _ruleStore.LoadCustomRules();
    }

    /// <summary>Loads built-in templates followed by user templates, off the calling thread.</summary>
    public Task<IReadOnlyList<CleanupTemplate>> LoadTemplatesAsync() => Task.Run(LoadTemplates);

    /// <summary>Loads user-created custom rules off the calling thread.</summary>
    public Task<IReadOnlyList<CustomRule>> LoadCustomRulesAsync() => Task.Run(LoadCustomRules);

    /// <summary>Creates an editable user copy of a template; the built-in is never modified.</summary>
    public static CleanupTemplate DuplicateTemplate(CleanupTemplate source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return source with
        {
            Id = $"user-{Guid.NewGuid():N}",
            Name = $"{source.Name} (copy)",
            IsBuiltIn = false,
        };
    }

    /// <summary>Validates and saves a user template off the calling thread.</summary>
    public Task<RuleSaveResult> SaveTemplateAsync(CleanupTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return Task.Run(() => SaveTemplate(template));
    }

    /// <summary>Validates and saves a custom rule off the calling thread.</summary>
    public Task<RuleSaveResult> SaveCustomRuleAsync(CustomRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return Task.Run(() => SaveCustomRule(rule));
    }

    /// <summary>Deletes a user template off the calling thread; built-in identifiers are never in the user store.</summary>
    public Task DeleteUserTemplateAsync(string templateId) => Task.Run(() => DeleteUserTemplate(templateId));

    /// <summary>Deletes a custom rule off the calling thread.</summary>
    public Task DeleteCustomRuleAsync(string ruleId) => Task.Run(() => DeleteCustomRule(ruleId));

    /// <summary>Validates and saves a user template.</summary>
    private RuleSaveResult SaveTemplate(CleanupTemplate template)
    {
        if (template.IsBuiltIn)
        {
            return RuleSaveResult.Fail(["Built-in templates cannot be overwritten; duplicate it into a user template first."]);
        }

        var errors = RuleValidator.Validate(template);
        if (errors.Count > 0)
        {
            return RuleSaveResult.Fail(errors);
        }

        _ruleStore.SaveUserTemplate(template);
        return RuleSaveResult.Ok();
    }

    /// <summary>Validates and saves a custom rule.</summary>
    private RuleSaveResult SaveCustomRule(CustomRule rule)
    {
        var errors = RuleValidator.Validate(rule);
        if (errors.Count > 0)
        {
            return RuleSaveResult.Fail(errors);
        }

        _ruleStore.SaveCustomRule(rule);
        return RuleSaveResult.Ok();
    }

    /// <summary>Deletes a user template; built-in identifiers are never in the user store.</summary>
    private void DeleteUserTemplate(string templateId)
    {
        _ruleStore.DeleteUserTemplate(templateId);
    }

    /// <summary>Deletes a custom rule.</summary>
    private void DeleteCustomRule(string ruleId)
    {
        _ruleStore.DeleteCustomRule(ruleId);
    }
}
