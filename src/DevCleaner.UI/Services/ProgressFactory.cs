using System.Windows.Threading;

namespace DevCleaner.UI.Services;

/// <summary>
/// Creates progress reporters. A reporter marshals through the dispatcher only when the creating thread
/// runs on the WPF dispatcher context; on any other context (a test harness, a headless caller) the
/// handler runs inline on the reporting thread. A non-dispatcher context does not serialize its posts, so
/// handing the reporter one would let the same callback run concurrently with the code that reads the
/// collections it mutates.
/// </summary>
internal static class ProgressFactory
{
    public static IProgress<T> Create<T>(Action<T> handler)
    {
        return SynchronizationContext.Current is DispatcherSynchronizationContext
            ? new Progress<T>(handler)
            : new InlineProgress<T>(handler);
    }

    private sealed class InlineProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value)
        {
            handler(value);
        }
    }
}
