using System.IO;
using System.Text.Json;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Rule storage: built-in templates ship as an embedded read-only JSON resource; user
/// templates and custom rules are one JSON file per item. A missing file is an empty set
/// and I/O or parse errors are logged, never thrown.
/// </summary>
public sealed class JsonRuleStore : IRuleStore
{
    private const string BuiltInResourceName = "DevCleaner.Infrastructure.Resources.builtin-templates.json";

    private readonly string _templatesDirectory;
    private readonly string _rulesDirectory;
    private readonly ILogger _logger;
    private readonly Lazy<IReadOnlyList<CleanupTemplate>> _builtIns;

    public JsonRuleStore(string templatesDirectory, string rulesDirectory, ILogger logger)
    {
        _templatesDirectory = templatesDirectory;
        _rulesDirectory = rulesDirectory;
        _logger = logger;
        _builtIns = new Lazy<IReadOnlyList<CleanupTemplate>>(LoadBuiltIns);
    }

    public IReadOnlyList<CleanupTemplate> LoadBuiltInTemplates()
    {
        return _builtIns.Value;
    }

    public IReadOnlyList<CleanupTemplate> LoadUserTemplates()
    {
        return LoadAll<CleanupTemplate>(_templatesDirectory)
            .Select(template => template with { IsBuiltIn = false })
            .ToList();
    }

    public IReadOnlyList<CustomRule> LoadCustomRules()
    {
        return LoadAll<CustomRule>(_rulesDirectory);
    }

    public void SaveUserTemplate(CleanupTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var stored = template with { IsBuiltIn = false };
        var path = Path.Combine(_templatesDirectory, JsonFileHelper.GetSafeFileStem(template.Id) + ".json");
        JsonFileHelper.TryWrite(path, stored, _logger);
    }

    public void DeleteUserTemplate(string templateId)
    {
        DeleteFile(Path.Combine(_templatesDirectory, JsonFileHelper.GetSafeFileStem(templateId) + ".json"));
    }

    public void SaveCustomRule(CustomRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var path = Path.Combine(_rulesDirectory, JsonFileHelper.GetSafeFileStem(rule.Id) + ".json");
        JsonFileHelper.TryWrite(path, rule, _logger);
    }

    public void DeleteCustomRule(string ruleId)
    {
        DeleteFile(Path.Combine(_rulesDirectory, JsonFileHelper.GetSafeFileStem(ruleId) + ".json"));
    }

    private IReadOnlyList<CleanupTemplate> LoadBuiltIns()
    {
        try
        {
            using var stream = typeof(JsonRuleStore).Assembly.GetManifestResourceStream(BuiltInResourceName);
            if (stream is null)
            {
                _logger.LogWarning("Embedded built-in templates resource {Resource} was not found", BuiltInResourceName);
                return [];
            }

            var templates = JsonSerializer.Deserialize<List<CleanupTemplate>>(stream, JsonFileHelper.ReadOptions) ?? [];
            return templates.Select(template => template with { IsBuiltIn = true }).ToList();
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            _logger.LogWarning(ex, "Could not load embedded built-in templates");
            return [];
        }
    }

    private List<T> LoadAll<T>(string directory)
        where T : class
    {
        var items = new List<T>();
        if (!Directory.Exists(directory))
        {
            return items;
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*.json").OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                var item = JsonFileHelper.TryRead<T>(file, _logger);
                if (item is not null)
                {
                    items.Add(item);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not enumerate directory {Directory}", directory);
        }

        return items;
    }

    private void DeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not delete file {FilePath}", path);
        }
    }
}
