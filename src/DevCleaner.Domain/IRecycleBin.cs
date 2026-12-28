namespace DevCleaner.Domain;

/// <summary>
/// Sends a folder or file to the operating system's Recycle Bin. Never silently falls back
/// to permanent deletion.
/// </summary>
public interface IRecycleBin
{
    /// <summary>Recycles the given folder or file; failures are reported, never thrown.</summary>
    OperationResult Recycle(string path);
}
