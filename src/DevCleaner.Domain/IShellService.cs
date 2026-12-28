namespace DevCleaner.Domain;

/// <summary>
/// Opens Windows Explorer or an associated application for a path; never deletes, moves, or
/// modifies files.
/// </summary>
public interface IShellService
{
    /// <summary>Opens the containing folder in Explorer, selecting the item when possible.</summary>
    void OpenContainingFolder(string path);

    /// <summary>Opens a file with its associated application.</summary>
    void OpenFile(string path);

    /// <summary>Opens an http or https link in the default browser.</summary>
    void OpenUrl(string url);
}
