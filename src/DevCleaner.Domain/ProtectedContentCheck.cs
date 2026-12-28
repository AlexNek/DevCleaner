namespace DevCleaner.Domain;

/// <summary>
/// Which content classes inside a candidate count as protected content and block the finding.
/// Version-control metadata and reparse points are always blocked regardless of this choice.
/// </summary>
public enum ProtectedContentCheck
{
    /// <summary>Version-control metadata, project/solution files and source files are protected.</summary>
    Full,

    /// <summary>
    /// Dependency store (for example node_modules): source files and package-shipped MSBuild
    /// <c>.props</c>/<c>.targets</c> files are expected package content and never protected;
    /// project/solution files and version-control metadata stay protected.
    /// </summary>
    DependencyFolder,

    /// <summary>
    /// Confirmed tool-generated output (for example a .NET bin/obj folder): project/solution and
    /// source files are generated build output and never protected; only version-control metadata
    /// stays protected.
    /// </summary>
    GeneratedOutput,

    /// <summary>
    /// Confirmed dependency store (for example node_modules) screened under the Balanced
    /// protection level: package-shipped project and solution files are expected package content
    /// like the package's sources and never protected; only version-control metadata stays
    /// protected.
    /// </summary>
    PackageContent,
}
