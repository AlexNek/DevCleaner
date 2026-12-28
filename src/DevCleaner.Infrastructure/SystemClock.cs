using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>System UTC clock.</summary>
public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
