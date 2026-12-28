using System.Runtime.InteropServices;

namespace DevCleaner.Infrastructure;

/// <summary>COM <c>IFileOperationProgressSink</c> declaration for shell operation progress and results.</summary>
[ComImport]
[Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[ComVisible(true)]
public interface IFileOperationProgressSink
{
    [PreserveSig]
    int StartOperations();

    [PreserveSig]
    int FinishOperations(int hrResult);

    [PreserveSig]
    int PreRenameItem(uint dwFlags, IntPtr psiItem, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);

    [PreserveSig]
    int PostRenameItem(
        uint dwFlags,
        IntPtr psiItem,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName,
        int hrRename,
        IntPtr psiNewlyCreated);

    [PreserveSig]
    int PreMoveItem(
        uint dwFlags,
        IntPtr psiItem,
        IntPtr psiDestinationFolder,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);

    [PreserveSig]
    int PostMoveItem(
        uint dwFlags,
        IntPtr psiItem,
        IntPtr psiDestinationFolder,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName,
        int hrMove,
        IntPtr psiNewlyCreated);

    [PreserveSig]
    int PreCopyItem(
        uint dwFlags,
        IntPtr psiItem,
        IntPtr psiDestinationFolder,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);

    [PreserveSig]
    int PostCopyItem(
        uint dwFlags,
        IntPtr psiItem,
        IntPtr psiDestinationFolder,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName,
        int hrCopy,
        IntPtr psiNewlyCreated);

    [PreserveSig]
    int PreDeleteItem(uint dwFlags, IntPtr psiItem);

    [PreserveSig]
    int PostDeleteItem(uint dwFlags, IntPtr psiItem, int hrDelete, IntPtr psiNewlyCreated);

    [PreserveSig]
    int PreNewItem(
        uint dwFlags,
        IntPtr psiDestinationFolder,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);

    [PreserveSig]
    int PostNewItem(
        uint dwFlags,
        IntPtr psiDestinationFolder,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszTemplateName,
        uint dwFileAttributes,
        int hrNew,
        IntPtr psiNewItem);

    [PreserveSig]
    int UpdateProgress(uint iWorkTotal, uint iWorkSoFar);

    [PreserveSig]
    int ResetTimer();

    [PreserveSig]
    int PauseTimer();

    [PreserveSig]
    int ResumeTimer();
}
