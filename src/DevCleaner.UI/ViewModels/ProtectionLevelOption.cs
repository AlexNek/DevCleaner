using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>Selectable protected-content screening level with its display label.</summary>
public sealed record ProtectionLevelOption(ProtectionLevel Value, string Label)
{
    /// <summary>All protection levels in display order.</summary>
    public static IReadOnlyList<ProtectionLevelOption> All { get; } =
    [
        new(ProtectionLevel.Balanced, "Balanced — package project and solution files in dependency stores are package content"),
        new(ProtectionLevel.Paranoid, "Paranoid — project and solution files block everywhere"),
    ];
}
