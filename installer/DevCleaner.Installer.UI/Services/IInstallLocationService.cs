namespace DevCleaner.Installer.Services;

/// <summary>
/// Every filesystem and well-known-folder read the installer needs, returning plain
/// values. The entry executable's file name is owned by the implementation and named nowhere else.
/// </summary>
public interface IInstallLocationService
{
    /// <summary>The default target folder: <c>%ProgramFiles%\DevCleaner</c>.</summary>
    string GetDefaultInstallFolder();

    /// <summary>
    /// The entry executable inside <paramref name="folder"/>. Empty in, empty out —
    /// an empty folder never yields a bare relative name.
    /// </summary>
    string ApplicationExePath(string folder);

    /// <summary>True when the entry executable is present in <paramref name="folder"/>.</summary>
    bool IsApplicationPresent(string folder);

    bool FolderExists(string folder);

    bool FolderExistsAndNonEmpty(string folder);
}
