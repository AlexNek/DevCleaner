using System.IO;

namespace DevCleaner.Infrastructure;

internal sealed record UpdateInstallerTarget(string Folder, string FilePath)
{
    internal static UpdateInstallerTarget Create(string tempFolder, string? version)
    {
        var safeVersion = string.IsNullOrWhiteSpace(version)
            ? "unknown"
            : new string(version.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray());
        var folder = Path.Combine(tempFolder, "DevCleaner", "updates");
        var fileName = $"DevCleaner-Setup-{safeVersion}-{Guid.NewGuid():N}.exe";
        return new UpdateInstallerTarget(folder, Path.Combine(folder, fileName));
    }
}
