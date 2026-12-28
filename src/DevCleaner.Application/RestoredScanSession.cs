namespace DevCleaner.Application;

/// <summary>
/// A discovery session restored from storage together with the UTC time it was saved.
/// </summary>
/// <param name="SavedUtc">UTC time the session was saved.</param>
/// <param name="Result">Findings and warnings of the saved scan.</param>
/// <param name="CleanupPausedForLater">True when the last cleanup run stopped for later with marked findings remaining.</param>
public sealed record RestoredScanSession(DateTime SavedUtc, ScanResult Result, bool CleanupPausedForLater = false);
