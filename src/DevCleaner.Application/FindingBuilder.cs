using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Turns a measured folder into the finding the UI shows: the suggestion it earns, the warnings its
/// measure raises, and the wording those warnings carry.
/// </summary>
internal static class FindingBuilder
{
    /// <summary>
    /// The template a finding belongs to, or null when it came from a custom rule or its template is
    /// no longer installed.
    /// </summary>
    internal static CleanupTemplate? FindTemplate(
        Finding finding, IReadOnlyDictionary<string, CleanupTemplate> templatesById)
    {
        return finding.CustomRuleId is null && templatesById.TryGetValue(finding.TemplateId, out var template)
            ? template
            : null;
    }

    /// <summary>
    /// Builds the analyzed finding from the draft and the measure of its folder. An inaccessible
    /// folder keeps only the failure; an accessible one carries size, protection, evidence and the
    /// suggested action.
    /// </summary>
    internal static Finding BuildFinding(
        Finding draft,
        DirectoryMeasure measure,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        int ageThresholdDays,
        DateTime nowUtc)
    {
        return measure.IsAccessible
            ? Assemble(draft, measure, templatesById, ageThresholdDays, nowUtc)
            : DescribeUnreadable(draft, measure);
    }

    private static Finding DescribeUnreadable(Finding draft, DirectoryMeasure measure)
    {
        return draft with
        {
            Status = FindingStatus.Inaccessible,
            FailureReason = measure.ErrorReason,
            SizeBytes = null,
            FileCount = null,
            LastWriteUtc = null,
            SuggestedDecision = CleanupDecision.Keep,
            IsFullyAnalyzed = true,
        };
    }

    private static Finding Assemble(
        Finding draft,
        DirectoryMeasure measure,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        int ageThresholdDays,
        DateTime nowUtc)
    {
        var stale = SuggestionPolicy.IsStale(measure.LastWriteUtc, nowUtc, ageThresholdDays);
        var blocked = measure.ContainsProtectedContent || measure.ContainsReparsePoint;
        var template = FindTemplate(draft, templatesById);
        var requiresEvidence = template?.RequiresOutputEvidence == true;
        var verdict = requiresEvidence ? OutputEvidencePolicy.Classify(measure.Evidence) : OutputEvidenceVerdict.Output;
        var insufficientEvidence = requiresEvidence
            && verdict is OutputEvidenceVerdict.Mixed or OutputEvidenceVerdict.Unclassified;
        var suggested = blocked || insufficientEvidence
            ? CleanupDecision.Keep
            : ResolveSuggestion(draft, templatesById, stale);

        return draft with
        {
            SizeBytes = measure.SizeBytes,
            FileCount = measure.FileCount,
            LastWriteUtc = measure.LastWriteUtc,
            SizeIsIncomplete = measure.IsIncomplete,
            ContainsProtectedContent = measure.ContainsProtectedContent,
            ProtectedContentDetail = measure.ProtectedContentDetail,
            ContainsReparsePoint = measure.ContainsReparsePoint,
            ReparsePointDetail = measure.ReparsePointDetail,
            OutputEvidence = measure.Evidence,
            SuggestedDecision = suggested,
            Status = blocked ? FindingStatus.Blocked : FindingStatus.Discovered,
            Warnings = BuildWarnings(draft, measure, requiresEvidence, verdict),
            IsFullyAnalyzed = true,
        };
    }

    private static List<string> BuildWarnings(
        Finding draft,
        DirectoryMeasure measure,
        bool requiresEvidence,
        OutputEvidenceVerdict verdict)
    {
        var warnings = draft.Warnings.ToList();
        if (measure.IsIncomplete)
        {
            warnings.Add("Size is incomplete: some files or folders could not be read.");
        }

        if (measure.ContainsProtectedContent)
        {
            warnings.Add($"Blocked: protected content ({measure.ProtectedContentDetail}).");
        }

        if (measure.ContainsReparsePoint)
        {
            warnings.Add($"Blocked: reparse point ({measure.ReparsePointDetail}).");
        }

        if (requiresEvidence)
        {
            AddEvidenceWarning(warnings, verdict, measure.Evidence);
        }

        return warnings;
    }

    private static void AddEvidenceWarning(List<string> warnings, OutputEvidenceVerdict verdict, OutputEvidence evidence)
    {
        switch (verdict)
        {
            case OutputEvidenceVerdict.Mixed:
                warnings.Add(
                    $"Mixed content: generated build files (for example '{evidence.GeneratedSample}') are mixed with "
                    + $"hand-written files (for example '{evidence.AuthoredSample}'). Check the folder yourself before removing it.");
                break;
            case OutputEvidenceVerdict.Unclassified:
                warnings.Add(DescribeUnclassified(evidence));
                break;
        }
    }

    private static string DescribeUnclassified(OutputEvidence evidence)
    {
        const string tail = " Check the folder yourself before removing it.";
        if (evidence.OtherFileCount == 1)
        {
            return $"No build output recognized: '{evidence.OtherSample}' does not look like a generated file.{tail}";
        }

        return "No build output recognized: the "
            + $"{CountText.DescribeCount(evidence.OtherFileCount, "file")} (for example '{evidence.OtherSample}') do not look generated.{tail}";
    }

    private static CleanupDecision ResolveSuggestion(
        Finding draft,
        IReadOnlyDictionary<string, CleanupTemplate> templatesById,
        bool stale)
    {
        if (draft.CustomRuleId is not null)
        {
            return SuggestionPolicy.ForRule(draft.IsConfirmed, stale);
        }

        var template = FindTemplate(draft, templatesById);
        return template is not null
            ? SuggestionPolicy.ForTemplate(template, draft.IsConfirmed, stale)
            : SuggestionPolicy.ForRule(draft.IsConfirmed, stale);
    }
}
