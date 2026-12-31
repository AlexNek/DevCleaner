using DevCleaner.Application;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The status-line text the shared progress view model composes for scan and cleanup reporting.
/// The phase-selection logic stays with the view model; only the rendered strings live here.
/// </summary>
public static class OperationStatusText
{
    public static string Analyzing(double value, double maximum, string? currentPath)
        => $"Analyzing {value:0}/{maximum:0}: {currentPath}";

    public static string Discovering(int directoriesVisited, int candidatesFound)
        => $"Discovering: {directoriesVisited} directories visited, {candidatesFound} candidates found.";

    public static string CheckingRoots(int directoriesVisited)
        => $"Checking roots: {directoriesVisited} folders inspected.";

    public static string Paused(double value, double maximum)
        => $"Paused at {value:0}/{maximum:0}. Resume to continue.";

    public static string CleanupItem(CleanupProgress item)
        => $"{DisplayFormat.OutcomeLabel(item.Outcome)} ({item.Processed}/{item.Total}): {item.Path}"
           + (string.IsNullOrWhiteSpace(item.Reason) ? string.Empty : $" — {item.Reason}");

    public static string CleanupActivity(CleanupActivity item) => item.Stage switch
    {
        CleanupItemStage.Recycling when item.WorkTotal > 0 =>
            $"Recycling ({item.Current}/{item.Total}): {item.Path} — {item.WorkDone}/{item.WorkTotal} work points",
        CleanupItemStage.Recycling => $"Recycling ({item.Current}/{item.Total}): {item.Path}…",
        _ => $"Verifying ({item.Current}/{item.Total}): {item.Path}…",
    };
}
