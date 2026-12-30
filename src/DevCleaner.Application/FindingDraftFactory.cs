using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Turns a matched directory into the unanalyzed finding the traversal reports: identity from the
/// winning template or rule, and the warning the missing project marker earns.
/// </summary>
internal static class FindingDraftFactory
{
    internal static Finding BuildDraft(ScanDirectory current, string childPath, MatchCandidate match)
    {
        var template = match.Template;
        var rule = match.Rule;
        var warnings = new List<string>();
        if (!match.Confirmed)
        {
            var markers = template is not null ? template.MarkerPatterns : rule!.RequiredProjectMarkers;
            warnings.Add(
                $"Unconfirmed: no project marker ({string.Join(", ", markers)}) found; this folder may belong "
                + "to a different layout — inspect before acting.");
        }

        return new Finding
        {
            Path = childPath,
            RootPath = current.RootPath,
            ProjectPath = match.ProjectPath,
            TemplateId = template?.Id ?? rule!.Id,
            TemplateName = template?.Name ?? rule!.Name,
            CustomRuleId = rule?.Id,
            IsConfirmed = match.Confirmed,
            MarkerMatched = match.MarkerPattern,
            Warnings = warnings,
            ParentCandidatePath = current.EnclosingCandidatePath,
            IsDependencyFolder = template?.IsDependencyFolder == true,
            IsGeneratedOutput = template?.IsGeneratedOutput == true,
            SuggestedDecision = match.SuggestedDecision,
            Decision = CleanupDecision.Keep,
            Status = FindingStatus.Discovered,
            IsFullyAnalyzed = false,
        };
    }
}
