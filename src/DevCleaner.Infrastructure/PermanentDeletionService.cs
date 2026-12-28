using System.IO;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Permanently deletes a folder or file. Only called for opt-in decisions with a separate
/// acknowledgment; failures are reported and never thrown, no forced unlocks are attempted.
/// </summary>
public sealed class PermanentDeletionService : IPermanentDeletionService
{
    private readonly ILogger<PermanentDeletionService> _logger;

    public PermanentDeletionService(ILogger<PermanentDeletionService> logger)
    {
        _logger = logger;
    }

    public OperationResult DeletePermanently(string path)
    {
        var normalized = PathText.Normalize(path);
        try
        {
            if (Directory.Exists(normalized))
            {
                Directory.Delete(normalized, recursive: true);
                return OperationResult.Ok();
            }

            if (File.Exists(normalized))
            {
                File.Delete(normalized);
                return OperationResult.Ok();
            }

            return OperationResult.Fail("Candidate no longer exists.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Permanent deletion of {Path} failed", normalized);
            return OperationResult.Fail($"Permanent deletion failed: {ex.Message}");
        }
    }
}
