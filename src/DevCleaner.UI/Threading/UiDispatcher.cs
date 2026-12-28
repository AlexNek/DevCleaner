namespace DevCleaner.UI.Threading;

/// <summary>
/// The one place that moves work onto the thread that owns the application's windows; runs the
/// work inline when the application has no dispatcher (tests and other headless callers).
/// </summary>
internal static class UiDispatcher
{
    /// <summary>Runs the work on the UI thread and completes when it has run.</summary>
    public static Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        return dispatcher.InvokeAsync(action).Task;
    }
}
