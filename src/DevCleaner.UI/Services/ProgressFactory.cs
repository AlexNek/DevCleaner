namespace DevCleaner.UI.Services;

/// <summary>
/// Creates progress reporters that marshal through the captured synchronization context when one
/// exists (the WPF dispatcher) and run inline otherwise (tests and other headless callers).
/// </summary>
internal static class ProgressFactory
{
    public static IProgress<T> Create<T>(Action<T> handler)
    {
        return SynchronizationContext.Current is null
            ? new InlineProgress<T>(handler)
            : new Progress<T>(handler);
    }

    private sealed class InlineProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value)
        {
            handler(value);
        }
    }
}
