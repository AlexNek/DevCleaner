using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Match evidence and rule context for one finding, shown by investigation without
/// modifying anything.
/// </summary>
public sealed record InvestigationDetails
{
    /// <summary>The finding under investigation.</summary>
    public required Finding Finding { get; init; }

    /// <summary>Description of the matching template or rule.</summary>
    public string TemplateDescription { get; init; } = string.Empty;

    /// <summary>Consequence of removing the folder (regeneration cost, network access).</summary>
    public string Consequence { get; init; } = string.Empty;

    /// <summary>Rule-level warning carried by the template or rule, when any; never part of the finding's own warnings.</summary>
    public string RuleWarning { get; init; } = string.Empty;

    /// <summary>Human-readable explanation of why the match was confirmed or stayed unconfirmed.</summary>
    public string ConfirmationExplanation { get; init; } = string.Empty;

    /// <summary>
    /// Content-evidence summary for templates that require output evidence: positive build-output
    /// evidence or authored-only content. Empty for other templates and for insufficient-evidence
    /// verdicts, which the finding's own warning already states.
    /// </summary>
    public string EvidenceExplanation { get; init; } = string.Empty;

    /// <summary>
    /// Positive checks recorded for the finding after analysis: absence of protected content and
    /// reparse points and a complete size measurement. Failed checks are left to the finding's
    /// own warnings; empty until analysis finished or when every check failed.
    /// </summary>
    public string VerificationExplanation { get; init; } = string.Empty;
}
