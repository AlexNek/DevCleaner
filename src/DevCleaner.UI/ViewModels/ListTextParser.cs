namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The single list/line text parsers the rule editors and profile fields share. The two separator sets
/// are kept deliberately distinct: a rule editor splits on commas, semicolons and newlines, while the
/// profile exclusions box splits on newlines only.
/// </summary>
public static class ListTextParser
{
    private static readonly char[] ListSeparators = [',', ';', '\r', '\n'];

    private static readonly char[] LineSeparators = ['\r', '\n'];

    /// <summary>Splits editor list text on commas, semicolons and newlines, trimming entries.</summary>
    public static IReadOnlyList<string> SplitList(string? text) => Split(text, ListSeparators);

    /// <summary>Splits multi-line text on newlines only, trimming entries.</summary>
    public static IReadOnlyList<string> SplitLines(string? text) => Split(text, LineSeparators);

    private static IReadOnlyList<string> Split(string? text, char[] separators)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        return text
            .Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(item => item.Length > 0)
            .ToList();
    }
}
