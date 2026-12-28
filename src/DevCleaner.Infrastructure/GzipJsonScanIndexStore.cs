using System.IO;
using System.IO.Compression;
using System.Text.Json;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Discovery index storage: one gzip-compressed JSON file per profile in the sessions
/// directory (the directory is resolved on every call so a changed setting takes effect
/// immediately). A missing or unreadable file is no index; I/O errors are logged, never thrown.
/// </summary>
public sealed class GzipJsonScanIndexStore : IScanIndexStore
{
    private readonly Func<string> _directoryProvider;
    private readonly ILogger _logger;

    public GzipJsonScanIndexStore(Func<string> directoryProvider, ILogger logger)
    {
        _directoryProvider = directoryProvider;
        _logger = logger;
    }

    public ScanDirectoryIndex? Load(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId))
        {
            return null;
        }

        var path = IndexPath(profileId);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var file = File.OpenRead(path);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            return JsonSerializer.Deserialize<ScanDirectoryIndex>(gzip, JsonFileHelper.ReadOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            _logger.LogWarning(ex, "Could not read discovery index {FilePath}; treating it as empty", path);
            return null;
        }
    }

    public void Save(string profileId, ScanDirectoryIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        if (string.IsNullOrWhiteSpace(profileId))
        {
            return;
        }

        try
        {
            var path = IndexPath(profileId);
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = path + ".tmp";
            using (var file = File.Create(tempPath))
            using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
            {
                JsonSerializer.Serialize(gzip, index, JsonFileHelper.CompactWriteOptions);
            }

            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Could not write discovery index for profile {ProfileId}", profileId);
        }
    }

    public void Delete(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId))
        {
            return;
        }

        try
        {
            var path = IndexPath(profileId);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not delete discovery index for profile {ProfileId}", profileId);
        }
    }

    private string IndexPath(string profileId)
    {
        var directory = _directoryProvider();
        return Path.Combine(directory, JsonFileHelper.GetSafeFileStem(profileId) + ".index.json.gz");
    }
}
