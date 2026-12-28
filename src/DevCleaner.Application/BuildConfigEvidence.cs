using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Checks the project folder beside a generic-name output candidate for a build configuration
/// that declares the candidate folder as its output directory (for example a Rollup config).
/// </summary>
internal sealed class BuildConfigEvidence
{
    private const int MaxConfigLength = 64 * 1024;
    private readonly IFileSystemEnumerator _fileSystem;

    public BuildConfigEvidence(IFileSystemEnumerator fileSystem)
    {
        _fileSystem = fileSystem;
    }

    /// <summary>Returns the declaring configuration file name, or null when none declares the folder.</summary>
    public string? FindDeclaringConfig(string? projectPath, string folderName)
    {
        if (string.IsNullOrWhiteSpace(projectPath) || string.IsNullOrWhiteSpace(folderName))
        {
            return null;
        }

        var listing = _fileSystem.ListDirectory(projectPath);
        if (listing.AccessError is not null)
        {
            return null;
        }

        foreach (var file in listing.Files)
        {
            if (!BuildOutputConfigPolicy.IsBuildConfigFile(file.Name))
            {
                continue;
            }

            var content = _fileSystem.ReadTextFile(file.Path, MaxConfigLength);
            if (content is not null && BuildOutputConfigPolicy.DeclaresOutputFolder(file.Name, content, folderName))
            {
                return file.Name;
            }
        }

        return null;
    }
}
