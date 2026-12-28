namespace DevCleaner.Domain;

/// <summary>Per-item progress reported while the Recycle Bin operation runs.</summary>
public sealed record RecycleProgress(int WorkDone, int WorkTotal);
