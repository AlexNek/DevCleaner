namespace DevCleaner.Application;

/// <summary>Calls its handler inline for every reported value.</summary>
internal sealed class DelegateProgress<T> : IProgress<T>
{
    private readonly Action<T> _handler;

    public DelegateProgress(Action<T> handler)
    {
        _handler = handler;
    }

    public void Report(T value)
    {
        _handler(value);
    }
}
