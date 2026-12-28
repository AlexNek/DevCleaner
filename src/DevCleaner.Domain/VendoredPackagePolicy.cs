namespace DevCleaner.Domain;

/// <summary>
/// Recognizes vendored third-party package content: a package folder copied inside another
/// project's static-asset or dependency location (for example <c>wwwroot/plugins/ionicons</c>).
/// Generic output folders inside such a package are shipped package content, not build output
/// of the scanned project.
/// </summary>
public static class VendoredPackagePolicy
{
    private static readonly IReadOnlySet<string> VendoredDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "wwwroot",
        "public",
        "static",
        "assets",
        "vendor",
        "vendors",
        "third_party",
        "third-party",
        "thirdparty",
        "external",
        "externals",
        "node_modules",
        "bower_components",
        "jspm_packages",
        "web_modules",
    };

    /// <summary>
    /// True when the package folder sits inside a vendored location of the enclosing project
    /// folder: the path from the project folder down to the package passes through a static-asset
    /// or dependency directory (for example <c>wwwroot</c> or <c>node_modules</c>).
    /// </summary>
    public static bool IsVendoredLocation(string? enclosingProjectPath, string? packagePath)
    {
        var relative = PathText.GetRelativePath(enclosingProjectPath, packagePath);
        if (string.IsNullOrEmpty(relative))
        {
            return false;
        }

        return relative
            .Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
            .Any(VendoredDirectoryNames.Contains);
    }
}
