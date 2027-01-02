using System.Diagnostics;
using System.IO;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Opens Windows Explorer or an associated application for a path; never deletes, moves or
/// modifies anything, and never holds a lock on opened files.
/// </summary>
public sealed class ShellService : IShellService
{
    private readonly ILogger<ShellService> _logger;
    private readonly IShellProcessLauncher _launcher;

    public ShellService(ILogger<ShellService> logger)
        : this(logger, new ShellProcessLauncher())
    {
    }

    internal ShellService(ILogger<ShellService> logger, IShellProcessLauncher launcher)
    {
        _logger = logger;
        _launcher = launcher;
    }

    public OperationResult OpenContainingFolder(string path)
    {
        var normalized = PathText.Normalize(path);
        try
        {
            if (File.Exists(normalized))
            {
                _launcher.Launch(new ProcessStartInfo("explorer.exe", $"/select,\"{normalized}\"")
                {
                    UseShellExecute = true,
                });
                return OperationResult.Ok();
            }

            var folder = Directory.Exists(normalized) ? normalized : Path.GetDirectoryName(normalized) ?? normalized;
            if (Directory.Exists(folder))
            {
                _launcher.Launch(new ProcessStartInfo("explorer.exe", $"\"{folder}\"")
                {
                    UseShellExecute = true,
                });
                return OperationResult.Ok();
            }

            return OperationResult.Fail($"Folder not found: {normalized}");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not open containing folder for {Path}", normalized);
            return OperationResult.Fail(ex.Message);
        }
    }

    public OperationResult OpenFile(string path)
    {
        var normalized = PathText.Normalize(path);
        if (!File.Exists(normalized))
        {
            return OperationResult.Fail($"File not found: {normalized}");
        }

        try
        {
            _launcher.Launch(new ProcessStartInfo(normalized)
            {
                UseShellExecute = true,
            });
            return OperationResult.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not open file {Path}", normalized);
            return OperationResult.Fail(ex.Message);
        }
    }

    public OperationResult OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return OperationResult.Fail("No link was given.");
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            _logger.LogWarning("Refused to open a non-web link: {Url}", url);
            return OperationResult.Fail("Only http and https links can be opened.");
        }

        try
        {
            _launcher.Launch(new ProcessStartInfo(uri.AbsoluteUri)
            {
                UseShellExecute = true,
            });
            return OperationResult.Ok();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not open link {Url}", uri.AbsoluteUri);
            return OperationResult.Fail(ex.Message);
        }
    }
}
