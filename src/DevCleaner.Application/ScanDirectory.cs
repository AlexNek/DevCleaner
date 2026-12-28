using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// A pending directory of the discovery traversal with its root, the root's enabled
/// templates, ancestor marker map, enclosing candidate context and, when already known
/// from the parent's listing, the directory's own last-write time.
/// </summary>
internal sealed record ScanDirectory(
    string Path,
    string RootPath,
    IReadOnlyList<CleanupTemplate> Templates,
    IReadOnlyDictionary<string, string> AncestorMarkers,
    string? EnclosingCandidatePath,
    DateTime? KnownLastWriteUtc = null);
