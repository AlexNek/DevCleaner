namespace DevCleaner.Domain;

/// <summary>
/// The non-negotiable protected-content list: version-control metadata (.git, .hg, .svn),
/// project/solution files, and hand-authored source files. A candidate containing protected
/// content is blocked, not partially cleaned.
/// </summary>
public static class ProtectedContentPolicy
{
    /// <summary>Version-control metadata directory names that are never candidates or traversed.</summary>
    public static readonly IReadOnlySet<string> VersionControlNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        ".hg",
        ".svn",
    };

    /// <summary>
    /// Project and solution file extensions that are always protected, except MSBuild
    /// <c>.props</c>/<c>.targets</c> files shipped inside a dependency store.
    /// </summary>
    public static readonly IReadOnlySet<string> ProjectFileExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".csproj",
        ".vbproj",
        ".fsproj",
        ".vcxproj",
        ".proj",
        ".sln",
        ".slnx",
        ".props",
        ".targets",
    };

    /// <summary>
    /// MSBuild import files that dependency packages ship as regular package content
    /// (for example a NuGet package's <c>build/</c> or <c>tools/</c> folder), so inside a
    /// dependency store they are expected package content and never protected.
    /// </summary>
    private static readonly IReadOnlySet<string> PackageBuildFileExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".props",
        ".targets",
    };

    /// <summary>
    /// Build-tool outputs inside intermediate folders (obj) that share the .props/.targets/.cs
    /// extensions of hand-authored project and source files; they are regenerable and never protected.
    /// </summary>
    private static readonly string[] GeneratedFileSuffixes =
    [
        ".nuget.g.props",
        ".nuget.g.targets",
        ".g.cs",
        ".AssemblyInfo.cs",
        ".AssemblyAttributes.cs",
    ];

    private const string TemporaryGeneratedFilePrefix = "TemporaryGeneratedFile_";

    /// <summary>
    /// Hand-authored source extensions protected inside non-dependency candidates.
    /// Package-manager source files (.js, .ts, .mjs, .cjs) are deliberately absent: a
    /// dependency store such as node_modules is built from them, and dependency templates
    /// pass <c>checkSourceExtensions: false</c> anyway.
    /// </summary>
    public static readonly IReadOnlySet<string> SourceFileExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".vb", ".fs", ".fsx",
        ".c", ".cc", ".cpp", ".cxx", ".h", ".hh", ".hpp", ".hxx",
        ".java", ".kt", ".kts", ".scala", ".groovy",
        ".py", ".pyw", ".rs", ".go", ".rb", ".php", ".swift", ".m", ".mm", ".lua",
        ".cshtml", ".razor", ".xaml", ".sql",
    };

    /// <summary>
    /// Returns a description when the directory name is protected version-control metadata;
    /// otherwise null.
    /// </summary>
    public static string? DescribeProtectedDirectory(string name)
    {
        return VersionControlNames.Contains(name)
            ? $"version-control metadata '{name}'"
            : null;
    }

    /// <summary>
    /// Returns the content check to apply for a finding: confirmed generated output skips
    /// project/solution and source-file protection; dependency folders skip source files only,
    /// or under the Balanced protection level (the default) also package-shipped project/solution
    /// files when the dependency store is confirmed; everything else applies the full check.
    /// Version-control metadata and reparse points are always blocked.
    /// </summary>
    public static ProtectedContentCheck CheckFor(
        Finding finding,
        ProtectionLevel protectionLevel = ProtectionLevel.Balanced)
    {
        if (finding.IsGeneratedOutput && finding.IsConfirmed)
        {
            return ProtectedContentCheck.GeneratedOutput;
        }

        if (finding.IsDependencyFolder)
        {
            return protectionLevel == ProtectionLevel.Balanced && finding.IsConfirmed
                ? ProtectedContentCheck.PackageContent
                : ProtectedContentCheck.DependencyFolder;
        }

        return ProtectedContentCheck.Full;
    }

    /// <summary>
    /// Returns a description when the file name is protected; otherwise null.
    /// Version-control metadata files are always protected; project/solution files are protected
    /// unless <paramref name="check"/> is <see cref="ProtectedContentCheck.GeneratedOutput"/>,
    /// or the file is a package-shipped MSBuild <c>.props</c>/<c>.targets</c> file inside a
    /// <see cref="ProtectedContentCheck.DependencyFolder"/> (under the Paranoid protection level,
    /// or any file inside a <see cref="ProtectedContentCheck.PackageContent"/> dependency store);
    /// source files are protected only when <paramref name="check"/> is
    /// <see cref="ProtectedContentCheck.Full"/>. Tool-generated files (NuGet restore outputs,
    /// MSBuild generated sources) are never protected.
    /// </summary>
    public static string? DescribeProtectedFile(string name, ProtectedContentCheck check)
    {
        if (VersionControlNames.Contains(name))
        {
            return $"version-control metadata '{name}'";
        }

        if (check is ProtectedContentCheck.GeneratedOutput or ProtectedContentCheck.PackageContent)
        {
            return null;
        }

        if (IsGeneratedFile(name))
        {
            return null;
        }

        var extension = PathText.GetExtension(name);
        if (extension.Length == 0)
        {
            return null;
        }

        if (ProjectFileExtensions.Contains(extension))
        {
            if (check == ProtectedContentCheck.DependencyFolder && PackageBuildFileExtensions.Contains(extension))
            {
                return null;
            }

            return $"project/solution file '{name}'";
        }

        if (check == ProtectedContentCheck.Full && SourceFileExtensions.Contains(extension))
        {
            return $"source file '{name}'";
        }

        return null;
    }

    /// <summary>
    /// Returns a description when the file name is protected; otherwise null.
    /// Version-control metadata files and project/solution files are always protected;
    /// source files are protected only when <paramref name="checkSourceExtensions"/> is true.
    /// Tool-generated files (NuGet restore outputs, MSBuild generated sources) are never protected.
    /// </summary>
    public static string? DescribeProtectedFile(string name, bool checkSourceExtensions)
    {
        return DescribeProtectedFile(
            name,
            checkSourceExtensions ? ProtectedContentCheck.Full : ProtectedContentCheck.DependencyFolder);
    }

    /// <summary>
    /// Returns true for tool-generated files (NuGet restore outputs, MSBuild generated sources)
    /// that share the extensions of hand-authored project and source files.
    /// </summary>
    public static bool IsGeneratedFile(string name)
    {
        if (name.StartsWith(TemporaryGeneratedFilePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return GeneratedFileSuffixes.Any(
            suffix => name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }
}
