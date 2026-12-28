namespace DevCleaner.Domain;

/// <summary>
/// Read-only view of a directory's immediate entries. Access errors are reported in
/// <see cref="AccessError"/> instead of thrown.
/// </summary>
public sealed record DirectoryListing(
    string Path,
    IReadOnlyList<DirectoryEntryInfo> Directories,
    IReadOnlyList<FileEntryInfo> Files,
    string? AccessError);
