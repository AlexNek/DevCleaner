using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Computes a stable fingerprint of everything that affects directory discovery (roots,
/// per-root enabled templates, exclusions, archive directory and the marker patterns used to
/// recognize project files). Template and rule names, warnings and decisions never change the
/// cached directory listings, so editing them keeps the discovery index reusable.
/// </summary>
internal static class ScanIndexSignature
{
    private const string TestResultsTemplateId = "test-results";
    private const string VisualStudioOptionsTemplateId = "visual-studio-options";

    // Template records shipped by earlier versions, kept only so an index saved before the .vs
    // folder stopped being a cleanup finding stays reusable instead of forcing a full relisting.
    private static readonly CleanupTemplate LegacyIdeCaches = new()
    {
        Id = "ide-caches",
        Name = "IDE caches and test results",
        CandidateDirectoryNames = [".vs", "TestResults"],
        MarkerPatterns = ["*.csproj", "*.sln", "*.slnx"],
        Scope = TemplateScope.DirectProjectChild,
        IsBuiltIn = true,
    };

    private static readonly CleanupTemplate LegacyVisualStudioOptions = new()
    {
        Id = VisualStudioOptionsTemplateId,
        Name = "Visual Studio local options",
        CandidateDirectoryNames = [".vs"],
        MarkerPatterns = ["*.csproj", "*.sln", "*.slnx"],
        Scope = TemplateScope.DirectProjectChild,
        IsBuiltIn = true,
    };

    public static string Compute(
        Profile profile,
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyList<CustomRule> activeRules,
        string? archiveDirectory)
    {
        var payload = BasePayload(profile, archiveDirectory);
        payload["markers"] = MarkerPatterns(templates, activeRules);
        return Hash(payload);
    }

    /// <summary>
    /// True when the stored signature was computed for the current discovery inputs, either by the
    /// marker-based scheme or by the earlier scheme that hashed full template and rule records.
    /// </summary>
    public static bool Matches(
        string storedSignature,
        Profile profile,
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyList<CustomRule> activeRules,
        string? archiveDirectory)
    {
        var current = Compute(profile, templates, activeRules, archiveDirectory);
        if (string.Equals(storedSignature, current, StringComparison.Ordinal))
        {
            return true;
        }

        var legacyIdeCaches = templates
            .Where(template => !string.Equals(template.Id, TestResultsTemplateId, StringComparison.OrdinalIgnoreCase))
            .Append(LegacyIdeCaches)
            .ToList();
        if (string.Equals(storedSignature, ComputeDetailed(profile, legacyIdeCaches, activeRules, archiveDirectory), StringComparison.Ordinal))
        {
            return true;
        }

        var legacySplit = templates
            .Where(template => !string.Equals(template.Id, VisualStudioOptionsTemplateId, StringComparison.OrdinalIgnoreCase))
            .Append(LegacyVisualStudioOptions)
            .ToList();
        return string.Equals(storedSignature, ComputeDetailed(profile, legacySplit, activeRules, archiveDirectory), StringComparison.Ordinal);
    }

    /// <summary>Signature of the detailed template and rule records used before the marker-based scheme.</summary>
    private static string ComputeDetailed(
        Profile profile,
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyList<CustomRule> activeRules,
        string? archiveDirectory)
    {
        var payload = BasePayload(profile, archiveDirectory);
        payload["templates"] = templates
            .OrderBy(template => template.Id, StringComparer.OrdinalIgnoreCase)
            .Select(template => new
            {
                id = template.Id,
                names = template.CandidateDirectoryNames
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                markers = template.MarkerPatterns
                    .OrderBy(pattern => pattern, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                scope = template.Scope.ToString(),
                excluded = template.ExcludedNames
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                builtIn = template.IsBuiltIn,
                dependency = template.IsDependencyFolder,
                generated = template.IsGeneratedOutput,
            })
            .ToArray();
        payload["rules"] = activeRules
            .OrderBy(rule => rule.Id, StringComparer.OrdinalIgnoreCase)
            .Select(rule => new
            {
                id = rule.Id,
                directoryName = rule.DirectoryName,
                relativePattern = rule.RelativePathPattern,
                markers = rule.RequiredProjectMarkers
                    .OrderBy(pattern => pattern, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                scope = rule.Scope.ToString(),
                excludedPaths = rule.ExcludedPaths
                    .OrderBy(entry => entry, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                excludedNames = rule.ExcludedNames
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
            })
            .ToArray();
        return Hash(payload);
    }

    private static Dictionary<string, object?> BasePayload(Profile profile, string? archiveDirectory)
    {
        return new Dictionary<string, object?>
        {
            ["roots"] = profile.Roots
                .Select(root => new
                {
                    path = PathText.Normalize(root.Path),
                    templates = root.EnabledTemplateIds
                        .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                        .ToArray(),
                })
                .ToArray(),
            ["exclusions"] = profile.Exclusions
                .OrderBy(entry => entry, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            ["archive"] = PathText.Normalize(archiveDirectory),
        };
    }

    private static string[] MarkerPatterns(
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyList<CustomRule> activeRules)
    {
        return templates
            .SelectMany(template => template.MarkerPatterns)
            .Concat(activeRules.SelectMany(rule => rule.RequiredProjectMarkers))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(pattern => pattern, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string Hash(Dictionary<string, object?> payload)
    {
        var json = JsonSerializer.Serialize(payload);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(hash);
    }
}
