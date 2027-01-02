using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// An <see cref="ISettingsStore"/> whose read reports whether the record reached the caller from the file. The Domain
/// contract returns <see cref="UserSettings"/> and its stores never throw, so a transient failure (an I/O error, a
/// corrupt file) and a genuinely absent settings file both surface as defaults: a decorator that must not keep what
/// the file never gave it asks through this member instead of editing the Domain interface.
/// </summary>
public interface ISettingsLoadReporter : ISettingsStore
{
    /// <summary>
    /// Reads the record and returns <see langword="false"/> when a transient failure prevented it, with
    /// <paramref name="settings"/> set to defaults so the caller still has a value to serve. A missing file is
    /// reported as a successful read of the defaults: that record is what the store holds, not a failure to look.
    /// The failure is logged, never thrown.
    /// </summary>
    bool TryLoad(out UserSettings settings);
}
