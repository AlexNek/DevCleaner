using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// One finding planned for cleanup, with the selected outer folder that covers it when the
/// finding is nested inside another selected folder.
/// </summary>
internal sealed record PlannedAction(Finding Finding, string? CoveredByOuterPath);
