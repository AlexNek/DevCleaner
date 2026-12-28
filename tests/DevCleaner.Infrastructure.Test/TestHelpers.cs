using System.IO;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure.Test;

/// <summary>Disposable isolated temporary directory for hermetic file-system tests.</summary>
public sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "DevCleanerTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] segments)
    {
        return System.IO.Path.Combine([Path, .. segments]);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup of test scratch data.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup of test scratch data.
        }
    }
}

/// <summary>Records shutdown requests from update installs without touching the test host.</summary>
public sealed class FakeApplicationLifetime : IApplicationLifetime
{
    public int ShutdownCalls { get; private set; }

    public void Shutdown() => ShutdownCalls++;
}

/// <summary>Captures formatted log messages for assertions that do not need a mocking library.</summary>
public sealed class ListLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        lock (Messages)
        {
            Messages.Add(formatter(state, exception));
        }
    }
}
