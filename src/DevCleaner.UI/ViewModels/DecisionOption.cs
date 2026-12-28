using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>Selectable cleanup decision with its display label.</summary>
public sealed record DecisionOption(CleanupDecision Value, string Label)
{
    /// <summary>All decisions in display order.</summary>
    public static IReadOnlyList<DecisionOption> All { get; } =
    [
        new(CleanupDecision.Keep, "Keep"),
        new(CleanupDecision.Exclude, "Exclude"),
        new(CleanupDecision.Archive, "Move to Archive"),
        new(CleanupDecision.Recycle, "Recycle Bin"),
        new(CleanupDecision.DeletePermanently, "Delete permanently"),
    ];
}
