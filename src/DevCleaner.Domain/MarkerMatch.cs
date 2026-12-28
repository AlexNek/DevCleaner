namespace DevCleaner.Domain;

/// <summary>
/// A project marker that confirmed a match (pattern matched by file name).
/// </summary>
public sealed record MarkerMatch(string ProjectPath, string FileName, string Pattern);
