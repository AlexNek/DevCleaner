namespace DevCleaner.Domain;

/// <summary>Immediate subdirectory entry.</summary>
public sealed record DirectoryEntryInfo(string Path, string Name, bool IsReparsePoint, DateTime LastWriteUtc);
