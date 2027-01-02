namespace DevCleaner.Domain;

/// <summary>
/// Opens Windows Explorer or an associated application for a path; never deletes, moves, or
/// modifies files.
/// </summary>
public interface IShellService
{
    /// <summary>
    /// Opens the containing folder in Explorer, selecting the item when possible. The result carries the
    /// reason when no folder could be found or Explorer could not be started.
    /// </summary>
    OperationResult OpenContainingFolder(string path);

    /// <summary>
    /// Opens a file with its associated application. The result carries the reason when the file is missing
    /// or could not be opened.
    /// </summary>
    OperationResult OpenFile(string path);

    /// <summary>
    /// Opens an http or https link in the default browser. The result carries the reason when the link is
    /// blank, refused or could not be opened.
    /// </summary>
    OperationResult OpenUrl(string url);
}
