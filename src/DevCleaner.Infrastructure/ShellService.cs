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

    public ShellService(ILogger<ShellService> logger)
    {
        _logger = logger;
    }

    public void OpenContainingFolder(string path)
    {
        var normalized = PathText.Normalize(path);
        try
        {
            if (File.Exists(normalized))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{normalized}\"")
                {
                    UseShellExecute = true,
                });
                return;
            }

            var folder = Directory.Exists(normalized) ? normalized : Path.GetDirectoryName(normalized) ?? normalized;
            if (Directory.Exists(folder))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"")
                {
                    UseShellExecute = true,
                });
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            _logger.LogWarning(ex, "Could not open containing folder for {Path}", normalized);
        }
    }

    public void OpenFile(string path)
    {
        var normalized = PathText.Normalize(path);
        if (!File.Exists(normalized))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(normalized)
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            _logger.LogWarning(ex, "Could not open file {Path}", normalized);
        }
    }

    public void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            _logger.LogWarning("Refused to open a non-web link: {Url}", url);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri)
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            _logger.LogWarning(ex, "Could not open link {Url}", uri.AbsoluteUri);
        }
    }
}
