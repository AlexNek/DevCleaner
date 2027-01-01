using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// An <see cref="ISettingsStore"/> whose save reports whether the record reached storage. The Domain contract
/// returns <see langword="void"/> and its stores never throw, so an I/O failure is otherwise invisible to anything
/// above this assembly: a decorator that must not serve a value the file never received asks through this member
/// instead of editing the Domain interface.
/// </summary>
public interface ISettingsSaveReporter : ISettingsStore
{
    /// <summary>
    /// Persists <paramref name="settings"/> and returns <see langword="false"/> when an I/O failure left the previous
    /// file in place. The failure is logged, never thrown.
    /// </summary>
    bool TrySave(UserSettings settings);
}
