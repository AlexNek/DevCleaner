using System.IO;

namespace DevCleaner.Installer.Services;

/// <summary>
/// Appends to <c>%TEMP%\devcleaner-relaunch.log</c> with an ISO-8601 timestamp prefix.
/// The path is a constructor default so a test can point it at its own temp folder
/// without the shipped path changing.
/// </summary>
public sealed class OperatorLog : IOperatorLog
{
    private const string LogFileName = "devcleaner-relaunch.log";

    /// <summary>The file <see cref="Append"/> writes. Read-only, so the shipped default is checkable without creating it.</summary>
    public string LogPath { get; }

    public OperatorLog()
        : this(Path.Combine(Path.GetTempPath(), LogFileName))
    {
    }

    public OperatorLog(string path) => LogPath = path;

    public void Append(string line)
    {
        try
        {
            File.AppendAllText(LogPath, $"{DateTime.Now:O} {line}\n");
        }
        catch
        {
            // Diagnostic only.
        }
    }
}
