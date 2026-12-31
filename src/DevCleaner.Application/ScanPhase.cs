namespace DevCleaner.Application;

/// <summary>
/// The phase a running scan reports through <see cref="ScanProgress"/>: candidate discovery or
/// the size, age and protection analysis.
/// </summary>
public enum ScanPhase
{
    /// <summary>Walking the roots and collecting candidate folders.</summary>
    Discovering,

    /// <summary>Analyzing discovered candidates for size, age and protection.</summary>
    Analyzing,
}
