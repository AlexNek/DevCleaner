using System.Text.RegularExpressions;

namespace DevCleaner.Domain;

/// <summary>
/// Recognizes project build configuration files and reads whether one declares a folder as its
/// output directory. Used to confirm generic-name output folders (dist, out, build, artifacts)
/// whose files carry plain names, for example Rollup output with unhashed chunk names.
/// </summary>
public static partial class BuildOutputConfigPolicy
{
    private static readonly string[] ConfigNames = ["package.json", "tsconfig.json", "angular.json"];

    private static readonly string[] ConfigStems =
    [
        "rollup.config", "vite.config", "vue.config", "webpack.config", "next.config",
        "astro.config", "svelte.config", "nuxt.config", "tsup.config",
    ];

    private static readonly string[] ScriptExtensions = [".js", ".ts", ".mjs", ".cjs", ".mts", ".cts"];

    /// <summary>Output settings such as "outDir": "dist", outDir: 'dist' or "outputPath": "dist/app".</summary>
    [GeneratedRegex(
        @"(?<![\w-])[""']?(?:outDir|outdir|out-dir|outputDir|outputPath|distDir|destDir|exportDir|buildDir)[""']?\s*:\s*[""'`]([^""'`]*)[""'`]",
        RegexOptions.IgnoreCase)]
    private static partial Regex OutputKey();

    /// <summary>Bundler CLI flags in package.json scripts such as esbuild --outdir=dist or --out-dir dist.</summary>
    [GeneratedRegex(
        @"(?:^|\s)--(?:outdir|out-dir|dist-dir|output-dir|output-path)(?:=|\s+)(""[^""]*""|'[^']*'|[^\s""']+)",
        RegexOptions.IgnoreCase)]
    private static partial Regex ScriptOutputFlag();

    /// <summary>Rollup output settings such as output: { dir: 'dist' } or file: 'dist/bundle.js'.</summary>
    [GeneratedRegex(@"(?<![\w-])(?:dir|file)\s*:\s*([""'`])([^""'`]*)\1")]
    private static partial Regex RollupOutputKey();

    /// <summary>Webpack output paths such as path.resolve(__dirname, 'dist').</summary>
    [GeneratedRegex(@"path\.(?:resolve|join)\(\s*__dirname\s*,\s*([""'`])([^""'`]*)\1")]
    private static partial Regex WebpackOutputPath();

    /// <summary>Returns true when the file name is a recognized project build configuration.</summary>
    public static bool IsBuildConfigFile(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var leaf = PathText.GetLeaf(fileName);
        if (ConfigNames.Contains(leaf, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        var extension = PathText.GetExtension(leaf);
        if (extension.Length == 0 || !ScriptExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        var stem = leaf[..^extension.Length];
        return ConfigStems.Contains(stem, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns true when the configuration content declares the given folder name as its output
    /// directory (for example "dist", "./dist", "dist/my-app" or "dist/bundle.js").
    /// </summary>
    public static bool DeclaresOutputFolder(string configFileName, string content, string folderName)
    {
        if (string.IsNullOrWhiteSpace(configFileName)
            || string.IsNullOrWhiteSpace(content)
            || string.IsNullOrWhiteSpace(folderName))
        {
            return false;
        }

        var leaf = PathText.GetLeaf(configFileName);
        if (OutputKey().Matches(content).Any(match => MatchesFolder(match.Groups[1].Value, folderName)))
        {
            return true;
        }

        if (leaf.Equals("package.json", StringComparison.OrdinalIgnoreCase)
            && ScriptOutputFlag().Matches(content).Any(match => MatchesFolder(match.Groups[1].Value, folderName)))
        {
            return true;
        }

        if (IsConfigStem(leaf, "rollup.config")
            && RollupOutputKey().Matches(content).Any(match => MatchesFolder(match.Groups[2].Value, folderName)))
        {
            return true;
        }

        return IsConfigStem(leaf, "webpack.config")
            && WebpackOutputPath().Matches(content).Any(match => MatchesFolder(match.Groups[2].Value, folderName));
    }

    private static bool IsConfigStem(string leaf, string stem)
    {
        var extension = PathText.GetExtension(leaf);
        return extension.Length > 0
            && leaf[..^extension.Length].Equals(stem, StringComparison.OrdinalIgnoreCase)
            && ScriptExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    // Only relative paths whose first segment is the candidate folder count; relative parents,
    // absolute paths and drive-qualified paths are rejected.
    private static bool MatchesFolder(string rawValue, string folderName)
    {
        var value = rawValue.Trim().Trim('"', '\'', '`').Trim();
        while (value.StartsWith("./", StringComparison.Ordinal))
        {
            value = value[2..];
        }

        value = value.TrimEnd('/', '\\');
        if (value.Length == 0 || value.StartsWith('/') || value.StartsWith('\\') || value.Contains(':'))
        {
            return false;
        }

        var segments = value.Split(['/', '\\']);
        if (segments.Any(segment => segment == ".." || segment == "."))
        {
            return false;
        }

        return string.Equals(segments[0], folderName, StringComparison.OrdinalIgnoreCase);
    }
}
