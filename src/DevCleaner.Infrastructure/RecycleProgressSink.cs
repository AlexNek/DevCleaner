using System.Runtime.InteropServices;
using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Receives the shell's delete result and running counts while an <see cref="IFileOperation"/>
/// recycles an item. The counts are forwarded through the injected progress callback.
/// </summary>
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
public sealed class RecycleProgressSink : IFileOperationProgressSink
{
    private readonly IProgress<RecycleProgress>? _progress;

    public RecycleProgressSink(IProgress<RecycleProgress>? progress)
    {
        _progress = progress;
    }

    /// <summary>The shell's HRESULT for the item's delete, or null when the sink did not see one.</summary>
    public int? DeleteResult { get; private set; }

    public int StartOperations() => 0;

    public int FinishOperations(int hrResult) => 0;

    public int PreRenameItem(uint dwFlags, IntPtr psiItem, string? pszNewName) => 0;

    public int PostRenameItem(
        uint dwFlags,
        IntPtr psiItem,
        string? pszNewName,
        int hrRename,
        IntPtr psiNewlyCreated) => 0;

    public int PreMoveItem(
        uint dwFlags,
        IntPtr psiItem,
        IntPtr psiDestinationFolder,
        string? pszNewName) => 0;

    public int PostMoveItem(
        uint dwFlags,
        IntPtr psiItem,
        IntPtr psiDestinationFolder,
        string? pszNewName,
        int hrMove,
        IntPtr psiNewlyCreated) => 0;

    public int PreCopyItem(
        uint dwFlags,
        IntPtr psiItem,
        IntPtr psiDestinationFolder,
        string? pszNewName) => 0;

    public int PostCopyItem(
        uint dwFlags,
        IntPtr psiItem,
        IntPtr psiDestinationFolder,
        string? pszNewName,
        int hrCopy,
        IntPtr psiNewlyCreated) => 0;

    public int PreDeleteItem(uint dwFlags, IntPtr psiItem) => 0;

    public int PostDeleteItem(uint dwFlags, IntPtr psiItem, int hrDelete, IntPtr psiNewlyCreated)
    {
        DeleteResult = hrDelete;
        return 0;
    }

    public int PreNewItem(uint dwFlags, IntPtr psiDestinationFolder, string? pszNewName) => 0;

    public int PostNewItem(
        uint dwFlags,
        IntPtr psiDestinationFolder,
        string? pszNewName,
        string? pszTemplateName,
        uint dwFileAttributes,
        int hrNew,
        IntPtr psiNewItem) => 0;

    public int UpdateProgress(uint iWorkTotal, uint iWorkSoFar)
    {
        _progress?.Report(new RecycleProgress(
            (int)Math.Min(iWorkSoFar, int.MaxValue),
            (int)Math.Min(iWorkTotal, int.MaxValue)));
        return 0;
    }

    public int ResetTimer() => 0;

    public int PauseTimer() => 0;

    public int ResumeTimer() => 0;
}
