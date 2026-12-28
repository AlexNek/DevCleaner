namespace DevCleaner.Application;

/// <summary>
/// A warning about an overly broad root that explains why the root is overly broad.
/// </summary>
/// <param name="RootPath">Normalized root path the warning refers to.</param>
/// <param name="Message">Explanation of why the root is overly broad.</param>
public sealed record RootWarning(
    string RootPath,
    string Message);
