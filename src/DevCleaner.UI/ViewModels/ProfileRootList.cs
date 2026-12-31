using System.Collections.ObjectModel;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The root-list maintenance the profile fields perform: nested-root detection/removal and the
/// absolute-path validation, kept out of the view model so the fields class only orchestrates.
/// </summary>
public static class ProfileRootList
{
    /// <summary>Removes every currently-configured root nested inside <paramref name="broaderPath"/>, returning their quoted paths.</summary>
    public static List<string> RemoveNested(ObservableCollection<RootItemViewModel> roots, string broaderPath)
    {
        var nested = roots.Where(root => PathText.IsWithin(broaderPath, root.Path)).ToList();
        var removed = new List<string>(nested.Count);
        foreach (var root in nested)
        {
            roots.Remove(root);
            removed.Add($"'{root.Path}'");
        }

        return removed;
    }

    /// <summary>Returns the message for a non-absolute path, or null when the normalized path is absolute.</summary>
    public static string? DescribeInvalidAbsolute(string? path, string normalized)
    {
        return normalized.Length == 0 || !PathText.IsAbsolute(normalized)
            ? $"'{path}' is not an absolute folder path."
            : null;
    }

    /// <summary>Describes roots skipped because they fall inside another configured root.</summary>
    public static string DescribeDroppedNested(IReadOnlyList<string> droppedPaths)
    {
        var list = string.Join(", ", droppedPaths.Select(path => $"'{path}'"));
        return droppedPaths.Count == 1
            ? $"Skipped nested root {list}: it is already inside another configured root."
            : $"Skipped nested roots {list}: they are already inside another configured root.";
    }
}
