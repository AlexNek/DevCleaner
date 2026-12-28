namespace DevCleaner.Domain;

/// <summary>
/// Content-evidence classifier for folder names that are too generic to trust on their own
/// (dist, out, build, artifacts). A folder whose contents show generated output is an output
/// folder; a folder holding only hand-authored source, project or manifest files is not, no
/// matter how close a project marker sits beside it.
/// </summary>
public static class OutputEvidencePolicy
{
    private static readonly IReadOnlySet<string> GeneratedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".dll", ".exe", ".pdb", ".o", ".obj", ".a", ".lib", ".so", ".dylib",
        ".class", ".jar", ".war", ".pyc", ".pyo", ".wasm", ".map", ".tsbuildinfo",
    };

    private static readonly IReadOnlySet<string> GeneratedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "CMakeCache.txt", "build.ninja", ".ninja_log", ".ninja_deps", "project.assets.json",
    };

    /// <summary>Bundler output suffixes: minified files, Ninja logs and named bundles such as esbuild's game.bundle.js.</summary>
    private static readonly string[] GeneratedSuffixes = [".ninja", ".min.js", ".min.css", ".bundle.js", ".bundle.css"];

    /// <summary>Web asset extensions whose content-hashed names (for example index-a1b2c3d4.js) reveal a bundler output.</summary>
    private static readonly IReadOnlySet<string> HashedStemExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".js", ".mjs", ".cjs", ".css", ".woff", ".woff2",
    };

    private static readonly IReadOnlySet<string> AuthoredNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "package.json", "Cargo.toml", "pyproject.toml", "setup.py", "setup.cfg", "requirements.txt",
        "Pipfile", "pom.xml", "build.gradle", "build.gradle.kts", "settings.gradle", "settings.gradle.kts",
        "CMakeLists.txt", "meson.build", "composer.json", "go.mod",
    };

    /// <summary>Classifies one file name into generated output, hand-authored or other.</summary>
    public static ContentEvidenceKind ClassifyFile(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (IsGeneratedOutputFile(name))
        {
            return ContentEvidenceKind.Generated;
        }

        return IsHandAuthoredFile(name) ? ContentEvidenceKind.Authored : ContentEvidenceKind.Other;
    }

    /// <summary>Verdict for a measured folder's evidence summary.</summary>
    public static OutputEvidenceVerdict Classify(OutputEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (evidence.GeneratedFileCount > 0)
        {
            return evidence.AuthoredFileCount > 0 ? OutputEvidenceVerdict.Mixed : OutputEvidenceVerdict.Output;
        }

        if (evidence.AuthoredFileCount > 0)
        {
            return OutputEvidenceVerdict.AuthoredOnly;
        }

        return evidence.OtherFileCount > 0
            ? (string.IsNullOrEmpty(evidence.DeclaredByConfig) ? OutputEvidenceVerdict.Unclassified : OutputEvidenceVerdict.Output)
            : OutputEvidenceVerdict.NoFiles;
    }

    private static bool IsGeneratedOutputFile(string name)
    {
        var extension = PathText.GetExtension(name);
        if (extension.Length > 0 && GeneratedExtensions.Contains(extension))
        {
            return true;
        }

        if (GeneratedNames.Contains(name))
        {
            return true;
        }

        foreach (var suffix in GeneratedSuffixes)
        {
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return HasHashedStem(name);
    }

    private static bool IsHandAuthoredFile(string name)
    {
        if (ProtectedContentPolicy.IsGeneratedFile(name))
        {
            return false;
        }

        if (AuthoredNames.Contains(name))
        {
            return true;
        }

        var extension = PathText.GetExtension(name);
        return extension.Length > 0
            && (ProtectedContentPolicy.SourceFileExtensions.Contains(extension)
                || ProtectedContentPolicy.ProjectFileExtensions.Contains(extension));
    }

    private static bool HasHashedStem(string name)
    {
        var extension = PathText.GetExtension(name);
        if (extension.Length == 0 || !HashedStemExtensions.Contains(extension))
        {
            return false;
        }

        var stem = name.AsSpan(0, name.Length - extension.Length);
        while (!stem.IsEmpty)
        {
            var separator = stem.IndexOfAny('.', '-', '_');
            var token = separator < 0 ? stem : stem[..separator];
            if (IsHashedToken(token))
            {
                return true;
            }

            stem = separator < 0 ? ReadOnlySpan<char>.Empty : stem[(separator + 1)..];
        }

        return false;
    }

    // A content hash mixes digits and letters, in either case (Angular and Vite emit mixed or upper-case
    // hashes such as chunk-3VXGUNJR.js); a plain date or word token does not.
    private static bool IsHashedToken(ReadOnlySpan<char> token)
    {
        if (token.Length < 8)
        {
            return false;
        }

        var hasDigit = false;
        var hasLetter = false;
        foreach (var character in token)
        {
            if (character is >= '0' and <= '9')
            {
                hasDigit = true;
            }
            else if (character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z'))
            {
                hasLetter = true;
            }
            else
            {
                return false;
            }
        }

        return hasDigit && hasLetter;
    }
}
