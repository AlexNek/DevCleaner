using System.Runtime.InteropServices;

namespace DevCleaner.Infrastructure;

/// <summary>
/// COM <c>IFileOperation</c> declaration used to send an item to the Recycle Bin through the shell.
/// </summary>
[ComImport]
[Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFileOperation
{
    [PreserveSig]
    int Advise([MarshalAs(UnmanagedType.Interface)] IFileOperationProgressSink pfops, out uint pdwCookie);

    [PreserveSig]
    int Unadvise(uint dwCookie);

    [PreserveSig]
    int SetOperationFlags(uint dwOperationFlags);

    [PreserveSig]
    int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string pszMessage);

    [PreserveSig]
    int SetProgressDialog(IntPtr popd);

    [PreserveSig]
    int SetProperties(IntPtr pproparray);

    [PreserveSig]
    int SetOwnerWindow(IntPtr hwndOwner);

    [PreserveSig]
    int ApplyPropertiesToItem(IntPtr psiItem);

    [PreserveSig]
    int ApplyPropertiesToItems(IntPtr punkItems);

    [PreserveSig]
    int RenameItem(
        IntPtr psiItem,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName,
        [MarshalAs(UnmanagedType.Interface)] IFileOperationProgressSink? pfopsItem);

    [PreserveSig]
    int RenameItems(IntPtr pUnkItems, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName);

    [PreserveSig]
    int MoveItem(
        IntPtr psiItem,
        IntPtr psiDestinationFolder,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName,
        [MarshalAs(UnmanagedType.Interface)] IFileOperationProgressSink? pfopsItem);

    [PreserveSig]
    int MoveItems(IntPtr punkItems, IntPtr psiDestinationFolder);

    [PreserveSig]
    int CopyItem(
        IntPtr psiItem,
        IntPtr psiDestinationFolder,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszCopyName,
        [MarshalAs(UnmanagedType.Interface)] IFileOperationProgressSink? pfopsItem);

    [PreserveSig]
    int CopyItems(IntPtr punkItems, IntPtr psiDestinationFolder);

    [PreserveSig]
    int DeleteItem(IntPtr psiItem, [MarshalAs(UnmanagedType.Interface)] IFileOperationProgressSink? pfopsItem);

    [PreserveSig]
    int DeleteItems(IntPtr punkItems);

    [PreserveSig]
    int NewItem(
        IntPtr psiDestinationFolder,
        uint dwFileAttributes,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszName,
        [MarshalAs(UnmanagedType.LPWStr)] string? pszTemplateName,
        [MarshalAs(UnmanagedType.Interface)] IFileOperationProgressSink? pfopsItem);

    [PreserveSig]
    int PerformOperations();

    [PreserveSig]
    int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool pfAnyOperationsAborted);
}
