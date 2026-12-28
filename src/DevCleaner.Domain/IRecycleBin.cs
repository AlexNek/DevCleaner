namespace DevCleaner.Domain;

/// <summary>
/// Sends a folder or file to the operating system's Recycle Bin. Never silently falls back
/// to permanent deletion.
/// </summary>
public interface IRecycleBin
{
    /// <summary>
    /// Recycles the given folder or file; failures are reported, never thrown. Optional progress
    /// reports the shell operation's running counts while the item is being recycled.
    /// </summary>
    OperationResult Recycle(string path, IProgress<RecycleProgress>? progress = null);
}
