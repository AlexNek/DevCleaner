using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>Internal pairing of an updated finding and its recorded history entry.</summary>
internal sealed record ActionRecord(Finding Finding, HistoryEntry Entry);
