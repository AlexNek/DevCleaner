namespace DevCleaner.Domain;

/// <summary>
/// Pure string-based Windows path helpers. Domain code never touches System.IO; paths are
/// normalized textually (separators, '.' and '..' segments, trailing separator) and compared
/// case-insensitively as Windows does.
/// </summary>
public static class PathText
{
    private static readonly char[] InvalidSegmentChars = ['<', '>', ':', '"', '|', '?', '*'];

    /// <summary>
    /// Normalizes a path: forward slashes become backslashes, duplicate separators collapse,
    /// '.' and '..' segments resolve textually, and a trailing separator is removed except
    /// for a filesystem root. Returns an empty string for null or whitespace input.
    /// </summary>
    public static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        var text = path.Trim().Replace('/', '\\');
        if (text.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            text = text[4..];
        }

        if (text.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return NormalizeUnc(text);
        }

        if (text.Length >= 2 && char.IsLetter(text[0]) && text[1] == ':')
        {
            var drive = text[..2];
            var body = JoinSegments(SplitSegments(text[2..]));
            return drive + "\\" + body;
        }

        return JoinSegments(SplitSegments(text));
    }

    /// <summary>True when the path is absolute (drive-qualified or UNC).</summary>
    public static bool IsAbsolute(string? path)
    {
        var normalized = Normalize(path);
        return IsDriveQualified(normalized) || normalized.StartsWith(@"\\", StringComparison.Ordinal);
    }

    /// <summary>True for a drive root ("C:\") or a UNC share root ("\\server\share").</summary>
    public static bool IsFilesystemRoot(string? path)
    {
        var normalized = Normalize(path);
        if (normalized.Length == 3 && IsDriveQualified(normalized) && normalized[2] == '\\')
        {
            return true;
        }

        if (normalized.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return SplitSegments(normalized[2..]).Length == 2;
        }

        return false;
    }

    /// <summary>Case-insensitive path equality after normalization.</summary>
    public static bool EqualsPath(string? left, string? right)
    {
        return string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True when the candidate is strictly inside the root (never equal).</summary>
    public static bool IsWithin(string? root, string? candidate)
    {
        var normalizedRoot = Normalize(root);
        var normalizedCandidate = Normalize(candidate);
        if (normalizedRoot.Length == 0 || normalizedCandidate.Length == 0)
        {
            return false;
        }

        if (string.Equals(normalizedRoot, normalizedCandidate, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return normalizedCandidate.StartsWith(WithTrailingSeparator(normalizedRoot), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True when the candidate equals the root or sits strictly inside it.</summary>
    public static bool IsSameOrWithin(string? root, string? candidate)
    {
        return EqualsPath(root, candidate) || IsWithin(root, candidate);
    }

    /// <summary>Relative path from root to candidate, an empty string when equal, or null when outside.</summary>
    public static string? GetRelativePath(string? root, string? candidate)
    {
        var normalizedRoot = Normalize(root);
        var normalizedCandidate = Normalize(candidate);
        if (string.Equals(normalizedRoot, normalizedCandidate, StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        if (!IsWithin(normalizedRoot, normalizedCandidate))
        {
            return null;
        }

        return normalizedCandidate[WithTrailingSeparator(normalizedRoot).Length..];
    }

    /// <summary>Last segment of the path; a drive root yields its drive ("C:").</summary>
    public static string GetLeaf(string? path)
    {
        var normalized = Normalize(path);
        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        var segments = SplitSegments(normalized.StartsWith(@"\\", StringComparison.Ordinal) ? normalized[2..] : StripDrive(normalized));
        if (segments.Length > 0)
        {
            return segments[^1];
        }

        return IsDriveQualified(normalized) ? normalized[..2] : normalized;
    }

    /// <summary>Parent folder of the path, or null for a filesystem root.</summary>
    public static string? GetParent(string? path)
    {
        var normalized = Normalize(path);
        if (normalized.Length == 0 || IsFilesystemRoot(normalized))
        {
            return null;
        }

        var index = normalized.LastIndexOf('\\');
        if (index < 0)
        {
            return string.Empty;
        }

        var parent = normalized[..index];
        if (parent.Length == 2 && IsDriveQualified(parent))
        {
            return parent + "\\";
        }

        return parent.Length == 0 ? "\\" : parent;
    }

    /// <summary>Combines a parent and a relative child path.</summary>
    public static string Combine(string? parent, string child)
    {
        var normalizedParent = Normalize(parent);
        if (string.IsNullOrWhiteSpace(child))
        {
            return normalizedParent;
        }

        return Normalize(normalizedParent + "\\" + child.Replace('/', '\\').TrimStart('\\'));
    }

    /// <summary>File extension including the dot, or an empty string when there is none.</summary>
    public static string GetExtension(string? path)
    {
        var leaf = GetLeaf(path);
        var index = leaf.LastIndexOf('.');
        return index <= 0 || index == leaf.Length - 1 ? string.Empty : leaf[index..];
    }

    /// <summary>
    /// Volume root of a path (for example "C:\"), or an empty string when relative or when the path sits in
    /// a device namespace whose server and share cannot be named.
    /// </summary>
    public static string GetVolumeRootText(string? path)
    {
        var normalized = Normalize(path);
        if (IsDriveQualified(normalized))
        {
            return normalized[..2] + "\\";
        }

        if (normalized.StartsWith(@"\\", StringComparison.Ordinal))
        {
            var segments = SplitSegments(normalized[2..]);
            if (segments.Length > 0 && segments[0] == ".")
            {
                return DeviceVolumeRoot(segments);
            }

            return segments.Length >= 2 ? @"\\" + segments[0] + "\\" + segments[1] : @"\\" + string.Join('\\', segments);
        }

        return string.Empty;
    }

    /// <summary>Removes characters that cannot appear in a folder name from a single segment.</summary>
    public static string SanitizeSegment(string segment)
    {
        if (string.IsNullOrWhiteSpace(segment))
        {
            return "_";
        }

        var chars = segment.Select(c => InvalidSegmentChars.Contains(c) || char.IsControl(c) ? '_' : c).ToArray();
        var result = new string(chars).Trim().TrimEnd('.');
        return result.Length == 0 || result is "." or ".." ? "_" : result;
    }

    /// <summary>
    /// Volume root for a path in the DOS device namespace ("\\.\..."). "\\.\UNC\server\share\…" names the
    /// real server and share two segments deeper, so those four segments are the root; a device path mapped
    /// to a drive roots on that drive. An unrecognized device shape returns an empty string, which every
    /// caller treats as "not comparable" and takes the safe (copy) path instead of a rename.
    /// </summary>
    private static string DeviceVolumeRoot(string[] segments)
    {
        if (segments.Length >= 4 && segments[1].Equals("UNC", StringComparison.OrdinalIgnoreCase))
        {
            return @"\\" + segments[0] + "\\" + segments[1] + "\\" + segments[2] + "\\" + segments[3];
        }

        return segments.Length >= 2 && IsDriveQualified(segments[1])
            ? @"\\" + segments[0] + "\\" + segments[1] + "\\"
            : string.Empty;
    }

    private static string NormalizeUnc(string text)
    {
        var segments = SplitSegments(text[2..]);
        if (segments.Length < 2)
        {
            return @"\\" + JoinSegments(segments);
        }

        var prefix = @"\\" + segments[0] + "\\" + segments[1];
        var body = JoinSegments(segments.Skip(2).ToArray());
        return body.Length == 0 ? prefix : prefix + "\\" + body;
    }

    private static string JoinSegments(string[] rawSegments)
    {
        var stack = new List<string>();
        foreach (var segment in rawSegments)
        {
            if (segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (stack.Count > 0)
                {
                    stack.RemoveAt(stack.Count - 1);
                }

                continue;
            }

            stack.Add(segment);
        }

        return string.Join('\\', stack);
    }

    private static string[] SplitSegments(string text)
    {
        return text.Split('\\', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string WithTrailingSeparator(string normalized)
    {
        return normalized.EndsWith('\\') ? normalized : normalized + "\\";
    }

    private static bool IsDriveQualified(string normalized)
    {
        return normalized.Length >= 2 && char.IsLetter(normalized[0]) && normalized[1] == ':';
    }

    private static string StripDrive(string normalized)
    {
        return IsDriveQualified(normalized) ? normalized[2..] : normalized;
    }
}
