using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Read-through cache over an <see cref="ISettingsStore"/>. The first <see cref="Load"/> reads the
/// inner store; later loads return the cached instance, so a store that resolves a directory from
/// settings does not pay a file read per operation. <see cref="Save"/> writes the inner store first
/// and then replaces the cached value, so the next load sees the change; when the inner store reports the write
/// as failed (<see cref="ISettingsSaveReporter"/>), the cache stays on the record the file does hold, so nothing
/// downstream is routed by a value that never landed. A read that failed transiently
/// (<see cref="ISettingsLoadReporter"/>) is served without populating the cache, so a later load retries the file
/// rather than inheriting the stand-in default the failure produced. Safe to share one instance
/// because <see cref="UserSettings"/> is a sealed record with init-only properties: callers produce
/// a new value instead of mutating the cached one.
/// </summary>
public sealed class CachingSettingsStore : ISettingsStore
{
    private readonly object _gate = new();
    private readonly ISettingsStore _inner;
    private UserSettings? _cached;

    public CachingSettingsStore(ISettingsStore inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    public UserSettings Load()
    {
        lock (_gate)
        {
            if (_cached is not null) return _cached;
            if (_inner is ISettingsLoadReporter reporter)
            {
                // A transient failure still yields a record (defaults) so the caller has something to serve, but the
                // cache stays cold: a later load gets to retry the file rather than inherit the stand-in for the
                // rest of the process run.
                if (!reporter.TryLoad(out var loaded)) return loaded;
                _cached = loaded;
                return loaded;
            }

            // A store that cannot tell us otherwise is taken at its word, as before.
            return _cached ??= _inner.Load();
        }
    }

    public void Save(UserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_gate)
        {
            if (_inner is not ISettingsSaveReporter reporter)
            {
                // A store that cannot tell us otherwise is taken at its word, as before.
                _inner.Save(settings);
                _cached = settings;
                return;
            }

            // Publish only a record the storage took. A write can fail and is reported by return value rather than
            // an exception (a full or read-only drive, the file held elsewhere); serving the refused record would
            // let the session and index stores, which take their directory from settings, write where a fresh
            // process will never look again.
            if (reporter.TrySave(settings))
            {
                _cached = settings;
            }
        }
    }
}
