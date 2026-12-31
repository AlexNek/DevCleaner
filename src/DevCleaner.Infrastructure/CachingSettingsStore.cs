using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Read-through cache over an <see cref="ISettingsStore"/>. The first <see cref="Load"/> reads the
/// inner store; later loads return the cached instance, so a store that resolves a directory from
/// settings does not pay a file read per operation. <see cref="Save"/> writes the inner store first
/// and then replaces the cached value, so the next load sees the change. Safe to share one instance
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
            return _cached ??= _inner.Load();
        }
    }

    public void Save(UserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_gate)
        {
            _inner.Save(settings);
            _cached = settings;
        }
    }
}
