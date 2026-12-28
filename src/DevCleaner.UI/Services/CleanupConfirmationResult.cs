namespace DevCleaner.UI.Services;

/// <summary>Outcome of the single cleanup confirmation dialog.</summary>
public sealed record CleanupConfirmationResult(bool Confirmed, bool PermanentAcknowledged);
