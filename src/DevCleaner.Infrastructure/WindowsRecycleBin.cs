using System.IO;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.VisualBasic.FileIO;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Sends a folder or file to the Windows Recycle Bin through the established
/// Microsoft.VisualBasic FileSystem API. Failures are reported and never silently fall back
/// to permanent deletion.
/// </summary>
public sealed class WindowsRecycleBin : IRecycleBin
{
    private readonly ILogger<WindowsRecycleBin> _logger;

    public WindowsRecycleBin(ILogger<WindowsRecycleBin> logger)
    {
        _logger = logger;
    }

    public OperationResult Recycle(string path)
    {
        var normalized = PathText.Normalize(path);
        try
        {
            if (Directory.Exists(normalized))
            {
                FileSystem.DeleteDirectory(
                    normalized,
                    UIOption.OnlyErrorDialogs,
                    RecycleOption.SendToRecycleBin,
                    UICancelOption.DoNothing);
                return OperationResult.Ok();
            }

            if (File.Exists(normalized))
            {
                FileSystem.DeleteFile(
                    normalized,
                    UIOption.OnlyErrorDialogs,
                    RecycleOption.SendToRecycleBin,
                    UICancelOption.DoNothing);
                return OperationResult.Ok();
            }

            return OperationResult.Fail("Candidate no longer exists.");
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
}
