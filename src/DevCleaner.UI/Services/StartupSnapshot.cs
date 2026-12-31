using DevCleaner.Domain;

namespace DevCleaner.UI.Services;

/// <summary>
/// The settings, templates, rules and profiles loaded together at startup so the rest of the
/// initialization can apply them on the UI thread. Read only by <see cref="SessionRestoreCoordinator"/>.
/// </summary>
public sealed record StartupSnapshot(
    UserSettings Settings,
    IReadOnlyList<CleanupTemplate> Templates,
    IReadOnlyList<CustomRule> CustomRules,
    IReadOnlyList<Profile> Profiles);
