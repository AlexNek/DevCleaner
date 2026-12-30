using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml;

using AutoUpdaterDotNET;

using Microsoft.Extensions.Logging;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Reads a release feed — AutoUpdater.NET-style XML or the GitHub Releases API JSON — into the
/// update info the library expects, and detects the version already installed on this machine.
/// </summary>
/// <remarks>
/// It returns what a parse produced rather than storing it: pairing a stated digest to the exact
/// update object it verifies is the coordinator's own invariant.
/// </remarks>
internal sealed class UpdateFeedParser
{
    private readonly ILogger _logger;

    internal UpdateFeedParser(ILogger logger) => _logger = logger;

    /// <summary>
    /// Parses feed text, picking the format by its first non-whitespace character. Returns null when
    /// the feed is empty or carries no usable release, after logging why.
    /// </summary>
    internal ParsedFeed? Parse(string? data)
    {
        if (string.IsNullOrWhiteSpace(data))
        {
            _logger.LogWarning("Update feed is empty");
            return null;
        }

        return data.TrimStart().StartsWith("<", StringComparison.Ordinal)
            ? ParseXmlUpdateInfo(data)
            : ParseJsonUpdateInfo(data);
    }

    /// <summary>
    /// Gets the installed version from GitVersion information.
    /// Falls back to assembly version if GitVersion data is unavailable.
    /// </summary>
    internal static Version GetInstalledVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var gvType = assembly.GetType("GitVersionInformation");
        var majorMinorPatch = gvType?.GetField("MajorMinorPatch")?.GetValue(null) as string;

        return InstalledVersionFrom(informational, majorMinorPatch)
               ?? assembly.GetName().Version ?? new Version(1, 0, 0);
    }

    internal static Version? InstalledVersionFrom(string? informational, string? gitVersionMajorMinorPatch)
    {
        var versionText = informational?.Split('+', 2)[0];
        if (Version.TryParse(versionText, out var version))
            return version;

        return Version.TryParse(gitVersionMajorMinorPatch, out version) ? version : null;
    }

    /// <summary>
    /// Parses an AutoUpdater.NET-style XML feed (version/url/changelog).
    /// </summary>
    private ParsedFeed? ParseXmlUpdateInfo(string data)
    {
        var doc = new XmlDocument();
        doc.LoadXml(data);

        var versionText = doc.SelectSingleNode("//version")?.InnerText ?? "";
        var downloadUrl = doc.SelectSingleNode("//url")?.InnerText ?? "";
        var changelogUrl = doc.SelectSingleNode("//changelog")?.InnerText;

        var version = ParseVersion(versionText);
        if (version is null)
        {
            _logger.LogWarning("Could not parse version from XML feed '{Version}'", versionText);
            return null;
        }

        if (string.IsNullOrEmpty(downloadUrl))
        {
            _logger.LogWarning("No download URL in XML update feed");
            return null;
        }

        var info = new UpdateInfoEventArgs
                       {
                           CurrentVersion = version.ToString(),
                           DownloadURL = downloadUrl,
                           ChangelogURL = changelogUrl
                       };

        // An XML feed states no checksum; the sibling `.sha256` file is used instead.
        _logger.LogInformation(
            "Update info parsed (XML): version={Version}, url={Url}",
            version,
            downloadUrl);

        return new ParsedFeed(info, null);
    }

    /// <summary>
    /// Parses a GitHub Releases API JSON feed (tag_name/assets/html_url).
    /// </summary>
    private ParsedFeed? ParseJsonUpdateInfo(string data)
    {
        using var doc = JsonDocument.Parse(data);
        var root = doc.RootElement;

        var tagName = root.GetProperty("tag_name").GetString() ?? "";
        var version = ParseVersion(tagName);
        if (version is null)
        {
            _logger.LogWarning("Could not parse version from tag '{Tag}'", tagName);
            return null;
        }

        var changelogUrl = root.GetProperty("html_url").GetString() ?? "";
        var installer = SelectInstallerAsset(root, PlatformSuffix());
        if (string.IsNullOrEmpty(installer.Url))
        {
            _logger.LogWarning("No installer asset found in release {Tag}", tagName);
            return null;
        }

        var info = new UpdateInfoEventArgs
                       {
                           CurrentVersion = version.ToString(),
                           DownloadURL = installer.Url,
                           ChangelogURL = changelogUrl
                       };

        _logger.LogInformation(
            "Update info parsed (JSON): version={Version}, url={Url}",
            version,
            installer.Url);

        // The digest travels with the update it belongs to, so no later check can clear or
        // replace it.
        return new ParsedFeed(info, installer.Sha256);
    }

    /// <summary>
    /// The installer asset of a release and the digest it states. Releases may carry one installer
    /// per platform (same source, different RID); prefer the asset matching this process
    /// architecture. The default win-x64 build keeps the unsuffixed name, so a plain .exe is the
    /// fallback.
    /// </summary>
    private static InstallerAsset SelectInstallerAsset(JsonElement root, string platformSuffix)
    {
        if (!root.TryGetProperty("assets", out var assets))
            return new InstallerAsset(string.Empty, null);

        string? matchingUrl = null;
        string? firstExeUrl = null;
        string? matchingDigest = null;
        string? firstExeDigest = null;

        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                continue;

            var url = asset.GetProperty("browser_download_url").GetString() ?? "";
            var digest = ReadSha256Digest(asset);
            if (name.Contains(platformSuffix, StringComparison.OrdinalIgnoreCase))
            {
                matchingUrl = url;
                matchingDigest = digest;
            }

            if (firstExeUrl is null)
            {
                firstExeUrl = url;
                firstExeDigest = digest;
            }
        }

        return new InstallerAsset(
            matchingUrl ?? firstExeUrl ?? "",
            matchingUrl is not null ? matchingDigest : firstExeDigest);
    }

    /// <summary>The release-asset name suffix that identifies this process's platform build.</summary>
    private static string PlatformSuffix() =>
        RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "-win-arm64",
            Architecture.X86 => "-win-x86",
            _ => "-win-x64"
        };

    /// <summary>
    /// Reads the "sha256:…" digest GitHub records for a release asset.
    /// </summary>
    private static string? ReadSha256Digest(JsonElement asset)
    {
        if (!asset.TryGetProperty("digest", out var digestElement))
            return null;

        var digest = digestElement.GetString();
        if (digest is null || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            return null;

        var hex = digest["sha256:".Length..];
        return hex.Length == 64 && hex.All(Uri.IsHexDigit) ? hex.ToLowerInvariant() : null;
    }

    /// <summary>
    /// Parses a version from a git tag like "v1.2.3" or "1.2.3".
    /// </summary>
    private static Version? ParseVersion(string tag)
    {
        var cleaned = tag.TrimStart('v', 'V');
        return Version.TryParse(cleaned, out var version) ? version : null;
    }

    /// <summary>The installer asset chosen from a release and the digest that asset states.</summary>
    private readonly record struct InstallerAsset(string Url, string? Sha256);
}
