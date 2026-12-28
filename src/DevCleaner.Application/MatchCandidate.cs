using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>A template or custom-rule match for one candidate directory.</summary>
internal sealed record MatchCandidate(
    CleanupTemplate? Template,
    CustomRule? Rule,
    bool Confirmed,
    string? MarkerPattern,
    string? ProjectPath,
    CleanupDecision SuggestedDecision);
