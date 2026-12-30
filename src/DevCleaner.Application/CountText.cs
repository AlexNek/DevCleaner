namespace DevCleaner.Application;

/// <summary>
/// Turns a count and a noun into the short phrase the scan and investigation texts use.
/// </summary>
internal static class CountText
{
    /// <summary>
    /// Formats <paramref name="count"/> with <paramref name="singular"/>, pluralising by appending
    /// an "s". The noun is a parameter because the same phrasing serves different things — a scan
    /// counts files, an investigation counts generated files — and the wording must stay exact.
    /// </summary>
    internal static string DescribeCount(int count, string singular)
    {
        return count == 1 ? $"1 {singular}" : $"{count} {singular}s";
    }
}
