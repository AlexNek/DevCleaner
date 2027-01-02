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
            // One staging file per write, not one per target: two writers of the same path — the session queue's
            // consumer and its exit flush, or two instances over one data directory — would otherwise collide on the
            // shared name, and the loser's write is dropped here with nothing but a warning.
            var tempPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, filePath, overwrite: true);
            }
            finally
            {
                DeleteStagingFile(tempPath);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            logger.LogWarning(ex, "Could not write JSON file {FilePath}", filePath);
            return false;
        }
    }

    /// <summary>Removes the staging file a failed move left behind; a moved file is already gone, so this is silent.</summary>
    private static void DeleteStagingFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch (IOException)
        {
            // Inert: the next write stages under its own name, so a leftover never blocks another writer.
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
