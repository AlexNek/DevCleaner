using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Shared JSON read/write helpers for the local stores: camelCase, string enums, atomic
/// write through a temporary file, missing files treated as empty, I/O errors logged never thrown.
/// </summary>
internal static class JsonFileHelper
{
    public static readonly JsonSerializerOptions WriteOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static readonly JsonSerializerOptions CompactWriteOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };

    public static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static T? TryRead<T>(string filePath, ILogger logger)
        where T : class
    {
        if (!File.Exists(filePath))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<T>(json, ReadOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(ex, "Could not read JSON file {FilePath}; treating it as empty", filePath);
            return null;
        }
    }

    public static bool TryWrite<T>(string filePath, T value, ILogger logger, bool compact = false)
    {
        try
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var options = compact ? CompactWriteOptions : WriteOptions;
            var json = JsonSerializer.Serialize(value, options);
            var tempPath = filePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, filePath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            logger.LogWarning(ex, "Could not write JSON file {FilePath}", filePath);
            return false;
        }
    }

    public static string GetSafeFileStem(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return "unnamed";
        }

        var invalid = Path.GetInvalidFileNameChars();
        var chars = id.Trim().Select(c => invalid.Contains(c) || c == '.' || c == ':' ? '_' : c).ToArray();
        var stem = new string(chars);
        return stem.Length == 0 ? "unnamed" : stem;
    }
}
