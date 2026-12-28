namespace DevCleaner.Domain;

/// <summary>File entry with size and last-write time.</summary>
public sealed record FileEntryInfo(string Path, string Name, long SizeBytes, DateTime LastWriteUtc);
