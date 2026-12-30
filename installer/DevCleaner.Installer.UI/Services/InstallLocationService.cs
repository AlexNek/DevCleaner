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

    public string ApplicationExePath(string folder) =>
        string.IsNullOrEmpty(folder)
            ? string.Empty
            : Path.Combine(folder.TrimEnd('\\'), EntryExecutable);

    public bool IsApplicationPresent(string folder) => File.Exists(ApplicationExePath(folder));

    public bool FolderExists(string folder) => Directory.Exists(folder);

    public bool FolderExistsAndNonEmpty(string folder) =>
        Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any();
}
