using System.IO;
using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Discovery session storage: one JSON file per profile in the current session directory
/// (the directory provider is queried per call so a changed setting takes effect immediately;
/// it is expected to be cheap — the composition root serves it from a cached settings store).
/// A missing or unreadable file is no session; I/O errors are logged, never thrown.
/// </summary>
public sealed class JsonScanSessionStore : IScanSessionStore
{
    private readonly Func<string> _directoryProvider;
    private readonly ILogger _logger;

    public JsonScanSessionStore(Func<string> directoryProvider, ILogger logger)
    {
        _directoryProvider = directoryProvider;
        _logger = logger;
    }

    public ScanSession? Load(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId))
        {
            return null;
        }

        return JsonFileHelper.TryRead<ScanSession>(SessionPath(profileId), _logger);
    }

    public void Save(ScanSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (string.IsNullOrWhiteSpace(session.ProfileId))
        {
            return;
        }

        JsonFileHelper.TryWrite(SessionPath(session.ProfileId), session, _logger, compact: true);
    }

    public void Delete(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId))
        {
            return;
        }

        try
        {
            var path = SessionPath(profileId);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not delete discovery session for profile {ProfileId}", profileId);
        }
    }

    private string SessionPath(string profileId)
    {
        var directory = _directoryProvider();
        return Path.Combine(directory, JsonFileHelper.GetSafeFileStem(profileId) + ".json");
    }
}
