using System.Runtime.InteropServices;

namespace DevCleaner.Infrastructure;

/// <summary>Shell interop used to recycle items through <see cref="IFileOperation"/>.</summary>
internal static class ShellRecycleApi
{
    private const uint FOF_SILENT = 0x0004;
    private const uint FOF_NOCONFIRMATION = 0x0010;
    private const uint FOF_NOERRORUI = 0x0400;
    private const uint FOFX_RECYCLEONDELETE = 0x00080000;

    /// <summary>Flags that recycle the item without prompting or showing shell error UI.</summary>
    public const uint OperationFlags =
        FOF_SILENT | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOFX_RECYCLEONDELETE;

    private static readonly Guid FileOperationClsid = new("3ad05575-8857-4850-9277-11b85bdb8e09");
    private static readonly Guid ShellItemIid = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");

    public static IFileOperation CreateFileOperation()
    {
        var type = Type.GetTypeFromCLSID(FileOperationClsid)
            ?? throw new InvalidOperationException("The shell file operation class is not registered.");
        return (IFileOperation)(Activator.CreateInstance(type)
            ?? throw new InvalidOperationException("The shell file operation could not be created."));
    }

    public static IntPtr CreateItem(string path)
    {
        var iid = ShellItemIid;
        var hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var item);
        if (hr < 0)
        {
            throw new COMException($"Could not resolve '{path}' in the shell (0x{hr:X8}).", hr);
        }

        return item;
    }

    public static void ThrowIfFailed(int hr)
    {
        if (hr < 0)
        {
            throw Marshal.GetExceptionForHR(hr) ?? new COMException($"Shell operation failed (0x{hr:X8}).", hr);
        }
    }

    public static string DescribeHResult(int hr)
    {
        var exception = Marshal.GetExceptionForHR(hr);
        return exception is null
            ? $"The shell operation failed (0x{hr:X8})."
            : $"The shell operation failed: {exception.Message}";
    }

#pragma warning disable SYSLIB1054
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        ref Guid riid,
        out IntPtr ppv);
#pragma warning restore SYSLIB1054
}
