using System.IO;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Sends a folder or file to the Windows Recycle Bin through the shell's COM
/// <c>IFileOperation</c> interface and its progress sink, driven on a dedicated STA thread.
/// Failures are reported and never silently fall back to permanent deletion.
/// </summary>
public sealed class WindowsRecycleBin : IRecycleBin
{
    private readonly ILogger<WindowsRecycleBin> _logger;

    public WindowsRecycleBin(ILogger<WindowsRecycleBin> logger)
    {
        _logger = logger;
    }

    public OperationResult Recycle(string path, IProgress<RecycleProgress>? progress = null)
    {
        var normalized = PathText.Normalize(path);
        try
        {
            if (!Directory.Exists(normalized) && !File.Exists(normalized))
            {
                return OperationResult.Fail("Candidate no longer exists.");
            }

            return RunOnStaThread(normalized, progress);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Recycling {Path} failed", normalized);
            return OperationResult.Fail($"Recycle Bin failed: {ex.Message}");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Recycling {Path} failed unexpectedly", normalized);
            return OperationResult.Fail($"Recycle Bin failed: {ex.Message}");
        }
    }

    private static OperationResult RunOnStaThread(string path, IProgress<RecycleProgress>? progress)
    {
        OperationResult? result = null;
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = RecycleOnStaThread(path, progress);
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        })
        {
            IsBackground = true,
            Name = "DevCleaner Recycle Bin",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
        return result ?? OperationResult.Fail("Recycle Bin failed: The operation produced no result.");
    }

    private static OperationResult RecycleOnStaThread(string path, IProgress<RecycleProgress>? progress)
    {
        var operation = ShellRecycleApi.CreateFileOperation();
        var sink = new RecycleProgressSink(progress);
        uint cookie = 0;
        var advised = false;
        var item = IntPtr.Zero;
        try
        {
            ShellRecycleApi.ThrowIfFailed(operation.SetOperationFlags(ShellRecycleApi.OperationFlags));
            // SetProgressMessage is documented as not implemented and returns E_NOTIMPL
            // on Windows; request the label but never fail the recycle on its result.
            _ = operation.SetProgressMessage($"Recycling '{path}'");

            ShellRecycleApi.ThrowIfFailed(operation.Advise(sink, out cookie));
            advised = true;

            item = ShellRecycleApi.CreateItem(path);
            ShellRecycleApi.ThrowIfFailed(operation.DeleteItem(item, null));
            ShellRecycleApi.ThrowIfFailed(operation.PerformOperations());

            ShellRecycleApi.ThrowIfFailed(operation.GetAnyOperationsAborted(out var aborted));
            return DescribeRecycleOutcome(path, aborted, sink);
        }
        finally
        {
            if (item != IntPtr.Zero)
            {
                Marshal.Release(item);
            }

            if (advised)
            {
                operation.Unadvise(cookie);
            }

            GC.KeepAlive(sink);
            Marshal.ReleaseComObject(operation);
        }
    }

    /// <summary>
    /// Turns a performed operation into the reported outcome: an abort, a sink-level failure, or the
    /// item still being on disk all fail the recycle; only a gone item counts as moved.
    /// </summary>
    private static OperationResult DescribeRecycleOutcome(string path, bool aborted, RecycleProgressSink sink)
    {
        if (aborted)
        {
            return OperationResult.Fail("Recycle Bin failed: The operation was aborted.");
        }

        if (sink.DeleteResult is { } deleteResult && deleteResult < 0)
        {
            return OperationResult.Fail($"Recycle Bin failed: {ShellRecycleApi.DescribeHResult(deleteResult)}");
        }

        if (Directory.Exists(path) || File.Exists(path))
        {
            return OperationResult.Fail("Recycle Bin failed: The item is still on disk after the operation.");
        }

        return OperationResult.Ok();
    }
}
