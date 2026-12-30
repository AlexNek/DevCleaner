using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Security;
using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// The vocabulary both folder walks share: how a directory is opened and classified (missing,
/// unreadable, reparse point, ready), the running measure state they fill, the enumeration options
/// they list with, and the protected-name helpers.
/// </summary>
internal static class DirectoryChecks
{
    internal static readonly EnumerationOptions ImmediateEntries = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false,
    };

    internal static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ProtectedFileExtensions =
        CreateProtectedFileExtensions();

    internal enum DirectoryCheckOutcome
    {
        Ready,
        AccessError,
        Missing,
        ReparsePoint,
    }

    internal readonly record struct DirectoryCheckResult(
        DirectoryCheckOutcome Outcome,
        DirectoryInfo? Info,
        string? Reason);

    internal readonly record struct PendingDirectory(string FullPath, string Name, bool IsReparsePoint);

    internal static DirectoryCheckResult CheckDirectory(string directoryPath)
    {
        var info = new DirectoryInfo(directoryPath);
        bool exists;
        try
        {
            exists = info.Exists;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return new DirectoryCheckResult(DirectoryCheckOutcome.AccessError, null, ex.Message);
        }

        if (!exists)
        {
            return new DirectoryCheckResult(DirectoryCheckOutcome.Missing, null, "Directory not found.");
        }

        if (TryGetReparse(info))
        {
            return new DirectoryCheckResult(
                DirectoryCheckOutcome.ReparsePoint,
                info,
                $"reparse point '{directoryPath}'");
        }

        return new DirectoryCheckResult(DirectoryCheckOutcome.Ready, info, null);
    }

    internal static bool TryPrepareDirectory(
        string directoryPath,
        bool isRoot,
        MeasureState state,
        [NotNullWhen(true)] out DirectoryInfo? info)
    {
        var result = CheckDirectory(directoryPath);
        if (result.Outcome == DirectoryCheckOutcome.ReparsePoint)
        {
            // A candidate folder that is itself a reparse point is never followed.
            state.ContainsReparsePoint = true;
            state.ReparsePointDetail ??= result.Reason;
            info = result.Info;
            return false;
        }

        if (result.Outcome != DirectoryCheckOutcome.Ready)
        {
            RecordAccessFailure(state, result.Reason ?? "Directory not found.", isRoot);
            info = null;
            return false;
        }

        info = result.Info!;
        return true;
    }

    internal static void RecordAccessFailure(MeasureState state, string reason, bool isRoot)
    {
        if (isRoot)
        {
            state.IsAccessible = false;
        }

        state.IsIncomplete = true;
        state.ErrorReason ??= reason;
    }

    internal static HashSet<string>? NormalizeExclusions(IReadOnlySet<string>? excludedDirectories)
    {
        if (excludedDirectories is null || excludedDirectories.Count == 0)
        {
            return null;
        }

        var normalized = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var directory in excludedDirectories)
        {
            var path = PathText.Normalize(directory);
            if (path.Length > 0)
            {
                normalized.Add(path);
            }
        }

        return normalized.Count == 0 ? null : normalized;
    }

    internal static bool IsVersionControlName(ReadOnlySpan<char> name)
    {
        foreach (var versionControlName in ProtectedContentPolicy.VersionControlNames)
        {
            if (name.Equals(versionControlName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    internal static ReadOnlySpan<char> GetNameExtension(ReadOnlySpan<char> fileName)
    {
        var index = fileName.LastIndexOf('.');
        return index <= 0 || index == fileName.Length - 1 ? ReadOnlySpan<char>.Empty : fileName[index..];
    }

    internal static bool TryGetReparse(FileSystemInfo info)
    {
        try
        {
            return (info.Attributes & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
    }

    internal static bool IsReparsePoint(FileSystemInfo info)
    {
        return TryGetReparse(info);
    }

    private static HashSet<string>.AlternateLookup<ReadOnlySpan<char>> CreateProtectedFileExtensions()
    {
        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var extension in ProtectedContentPolicy.ProjectFileExtensions)
        {
            extensions.Add(extension);
        }

        foreach (var extension in ProtectedContentPolicy.SourceFileExtensions)
        {
            extensions.Add(extension);
        }

        return extensions.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    internal sealed class MeasureState
    {
        public long SizeBytes { get; set; }

        public int FileCount { get; set; }

        public DateTime? LastWriteUtc { get; set; }

        public bool ContainsProtectedContent { get; set; }

        public string? ProtectedContentDetail { get; set; }

        public bool ContainsReparsePoint { get; set; }

        public string? ReparsePointDetail { get; set; }

        public bool IsAccessible { get; set; } = true;

        public bool IsIncomplete { get; set; }

        public string? ErrorReason { get; set; }

        public int GeneratedFileCount { get; set; }

        public string? GeneratedSample { get; set; }

        public int AuthoredFileCount { get; set; }

        public string? AuthoredSample { get; set; }

        public int OtherFileCount { get; set; }

        public string? OtherSample { get; set; }

        public void AddEvidence(string fileName)
        {
            switch (OutputEvidencePolicy.ClassifyFile(fileName))
            {
                case ContentEvidenceKind.Generated:
                    GeneratedFileCount++;
                    GeneratedSample ??= fileName;
                    break;
                case ContentEvidenceKind.Authored:
                    AuthoredFileCount++;
                    AuthoredSample ??= fileName;
                    break;
                default:
                    OtherFileCount++;
                    OtherSample ??= fileName;
                    break;
            }
        }

        public DirectoryMeasure ToMeasure()
        {
            return new DirectoryMeasure
            {
                SizeBytes = SizeBytes,
                FileCount = FileCount,
                LastWriteUtc = LastWriteUtc,
                ContainsProtectedContent = ContainsProtectedContent,
                ProtectedContentDetail = ProtectedContentDetail,
                ContainsReparsePoint = ContainsReparsePoint,
                ReparsePointDetail = ReparsePointDetail,
                IsAccessible = IsAccessible,
                IsIncomplete = IsIncomplete,
                ErrorReason = ErrorReason,
                Evidence = new OutputEvidence
                {
                    GeneratedFileCount = GeneratedFileCount,
                    GeneratedSample = GeneratedSample,
                    AuthoredFileCount = AuthoredFileCount,
                    AuthoredSample = AuthoredSample,
                    OtherFileCount = OtherFileCount,
                    OtherSample = OtherSample,
                },
            };
        }
    }
}
