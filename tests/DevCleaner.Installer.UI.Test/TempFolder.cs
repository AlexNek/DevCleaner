using System.IO;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// A throwaway folder under the test's own temporary directory. Nothing in these suites
/// touches a real install location: paths are built here and removed with the instance.
/// </summary>
public sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "devcleaner-installer-test-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    /// <summary>Creates <paramref name="relative"/> inside the folder and returns its full path.</summary>
    public string WriteFile(string relative)
    {
        var full = System.IO.Path.Combine(Path, relative);
        var directory = System.IO.Path.GetDirectoryName(full);
        if (directory is not null)
            Directory.CreateDirectory(directory);

        File.WriteAllText(full, "test content");
        return full;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A leftover test folder is noise, never a test failure.
        }
    }
}
