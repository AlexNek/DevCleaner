using System.IO;

namespace DevCleaner.Installer.Services;

/// <summary>Filesystem-backed implementation of <see cref="IInstallLocationService"/>.</summary>
public sealed class InstallLocationService : IInstallLocationService
{
    private const string EntryExecutable = "DevCleaner.exe";
    private const string ProductFolderName = "DevCleaner";

    public string GetDefaultInstallFolder()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        return Path.Combine(programFiles, ProductFolderName);
    }

    public string NormalizeFolder(string folder)
    {
        var trimmed = folder.TrimEnd('\\');

        // Separator-only input keeps its value rather than becoming a bare relative name, and a
        // drive letter keeps its root separator: "D:" resolves to the current directory on D:.
        if (trimmed.Length == 0)
            return folder;
        return trimmed.Length == 2 && trimmed[1] == ':' && char.IsAsciiLetter(trimmed[0])
            ? trimmed + "\\"
            : trimmed;
    }

    public string ApplicationExePath(string folder) =>
        string.IsNullOrEmpty(folder)
            ? string.Empty
            : Path.Combine(NormalizeFolder(folder), EntryExecutable);

    public bool IsApplicationPresent(string folder) => File.Exists(ApplicationExePath(folder));

    public bool FolderExists(string folder) => Directory.Exists(folder);

    public bool FolderExistsAndNonEmpty(string folder) =>
        Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any();

    public bool IsRootFolder(string folder)
    {
        var normalized = NormalizeFolder(folder);

        // Measured .NET behaviour: GetPathRoot("D:\") is "D:\", of "C:\x" it is "C:\", of an empty
        // string it is empty - so a value equal to its own root is the volume or share itself.
        return normalized.Length > 0 && normalized == Path.GetPathRoot(normalized);
    }
}
