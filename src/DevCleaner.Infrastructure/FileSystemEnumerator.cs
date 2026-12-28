using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Enumeration;
using System.Security;
using System.Text;
using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Filesystem queries over System.IO. Access errors are returned in results,
/// reparse points are never followed and protected content is reported rather than thrown.
/// </summary>
public sealed class FileSystemEnumerator : IFileSystemEnumerator
{
    private static readonly EnumerationOptions ImmediateEntries = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false,
    };

    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ProtectedFileExtensions =
        CreateProtectedFileExtensions();

    public bool DirectoryExists(string path)
    {
        return Directory.Exists(path);
    }

    public bool FileExists(string path)
    {
        return File.Exists(path);
    }

    public DateTime? GetDirectoryLastWriteTimeUtc(string path)
    {
        var normalized = PathText.Normalize(path);
        try
        {
            var info = new DirectoryInfo(normalized);
            return info.Exists ? info.LastWriteTimeUtc : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return null;
        }
    }

    public string? ReadTextFile(string path, int maxLength)
    {
        if (maxLength <= 0)
        {
            return null;
        }

        var normalized = PathText.Normalize(path);
        try
        {
            if (!new FileInfo(normalized).Exists)
            {
                return null;
            }

            using var stream = new FileStream(
                normalized,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var buffer = new char[maxLength];
            var total = 0;
            while (total < maxLength)
            {
                var read = reader.Read(buffer, total, maxLength - total);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            return new string(buffer, 0, total);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public DirectoryListing ListDirectory(string path)
    {
        var normalized = PathText.Normalize(path);
        var directories = new List<DirectoryEntryInfo>();
        var files = new List<FileEntryInfo>();
        try
        {
            var info = new DirectoryInfo(normalized);
            if (!info.Exists)
            {
                return new DirectoryListing(normalized, directories, files, "Directory not found.");
            }

            foreach (var entry in info.EnumerateFileSystemInfos("*", ImmediateEntries))
            {
                try
                {
                    if (entry is DirectoryInfo directory)
                    {
                        directories.Add(new DirectoryEntryInfo(
                            directory.FullName,
                            directory.Name,
                            IsReparsePoint(directory),
                            directory.LastWriteTimeUtc));
                    }
                    else if (entry is FileInfo file)
                    {
                        files.Add(new FileEntryInfo(file.FullName, file.Name, file.Length, file.LastWriteTimeUtc));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Entry vanished or is unreadable; skip it without failing the listing.
                }
            }

            return new DirectoryListing(normalized, directories, files, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return new DirectoryListing(normalized, [], [], ex.Message);
        }
    }

    public DirectoryMeasure MeasureDirectory(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken,
        IReadOnlySet<string>? excludedDirectories = null)
    {
        var normalized = PathText.Normalize(path);
        var exclusions = NormalizeExclusions(excludedDirectories);
        var state = new MeasureState();
        var stack = new Stack<string>();
        stack.Push(normalized);
        var first = true;

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directoryPath = stack.Pop();
            if (!TryPrepareDirectory(directoryPath, first, state, out var info))
            {
                first = false;
                continue;
            }

            try
            {
                List<DirectoryInfo>? subdirectories = null;
                foreach (var entry in info.EnumerateFileSystemInfos("*", ImmediateEntries))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (entry is DirectoryInfo directory)
                    {
                        (subdirectories ??= []).Add(directory);
                    }
                    else if (entry is FileInfo file)
                    {
                        ProcessFile(file, check, state);
                    }
                }

                if (subdirectories is not null)
                {
                    foreach (var directory in subdirectories)
                    {
                        ProcessSubdirectory(directory, state, stack, exclusions);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                RecordAccessFailure(state, ex.Message, first);
            }

            first = false;
        }

        return state.ToMeasure();
    }

    public DirectoryMeasure VerifyDirectory(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken)
    {
        var normalized = PathText.Normalize(path);
        var state = new MeasureState();
        var stack = new Stack<string>();
        stack.Push(normalized);
        var first = true;

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directoryPath = stack.Pop();
            if (!TryPrepareDirectory(directoryPath, first, state, out _))
            {
                first = false;
                continue;
            }

            try
            {
                var subdirectories = CollectVerifyEntries(directoryPath, check, state, cancellationToken);
                if (subdirectories is not null)
                {
                    foreach (var directory in subdirectories)
                    {
                        ProcessVerifySubdirectory(directory, state, stack);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                RecordAccessFailure(state, ex.Message, first);
            }

            first = false;
        }

        return state.ToMeasure();
    }

    private static List<PendingDirectory>? CollectVerifyEntries(
        string directoryPath,
        ProtectedContentCheck check,
        MeasureState state,
        CancellationToken cancellationToken)
    {
        List<PendingDirectory>? subdirectories = null;
        var entries = new FileSystemEnumerable<bool>(
            directoryPath,
            (ref FileSystemEntry entry) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.IsDirectory)
                {
                    (subdirectories ??= []).Add(new PendingDirectory(
                        entry.ToFullPath().ToString(),
                        entry.FileName.ToString(),
                        (entry.Attributes & FileAttributes.ReparsePoint) != 0));
                }
                else
                {
                    ProcessVerifyFile(ref entry, check, state);
                }

                return false;
            },
            ImmediateEntries);
        foreach (var _ in entries)
        {
        }

        return subdirectories;
    }

    public IReadOnlyList<FileEntryInfo> FindLargestFiles(string rootPath, int maxResults, CancellationToken cancellationToken)
    {
        if (maxResults <= 0)
        {
            return [];
        }

        var normalized = PathText.Normalize(rootPath);
        var heap = new PriorityQueue<FileEntryInfo, long>();
        var stack = new Stack<string>();
        stack.Push(normalized);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directoryPath = stack.Pop();
            try
            {
                var info = new DirectoryInfo(directoryPath);
                if (!info.Exists || TryGetReparse(info))
                {
                    continue;
                }

                foreach (var entry in info.EnumerateFileSystemInfos("*", ImmediateEntries))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        if (entry is DirectoryInfo directory)
                        {
                            if (!TryGetReparse(directory))
                            {
                                stack.Push(directory.FullName);
                            }
                        }
                        else if (entry is FileInfo file)
                        {
                            OfferCandidate(heap, new FileEntryInfo(file.FullName, file.Name, file.Length, file.LastWriteTimeUtc), maxResults);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // Skip unreadable entry.
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                // Skip unreadable directory.
            }
        }

        return heap.UnorderedItems
            .Select(item => item.Element)
            .OrderByDescending(file => file.SizeBytes)
            .ThenBy(file => file.Path, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults)
            .ToList();
    }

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

    private static bool TryPrepareDirectory(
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

    private static void ProcessFile(FileInfo file, ProtectedContentCheck check, MeasureState state)
    {
        state.AddEvidence(file.Name);
        var protectedDescription = ProtectedContentPolicy.DescribeProtectedFile(file.Name, check);
        if (protectedDescription is not null && !state.ContainsProtectedContent)
        {
            state.ContainsProtectedContent = true;
            state.ProtectedContentDetail = $"{protectedDescription} at '{file.FullName}'";
        }

        try
        {
            var length = file.Length;
            state.SizeBytes += length;
            state.FileCount++;
            var lastWrite = file.LastWriteTimeUtc;
            if (state.LastWriteUtc is null || lastWrite > state.LastWriteUtc)
            {
                state.LastWriteUtc = lastWrite;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            state.IsIncomplete = true;
            state.ErrorReason ??= ex.Message;
        }
    }

    private static void ProcessSubdirectory(
        DirectoryInfo child,
        MeasureState state,
        Stack<string> stack,
        IReadOnlySet<string>? excludedDirectories)
    {
        if (excludedDirectories is not null && excludedDirectories.Contains(child.FullName))
        {
            return;
        }

        bool isReparse;
        try
        {
            isReparse = TryGetReparse(child);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            state.IsIncomplete = true;
            state.ErrorReason ??= ex.Message;
            return;
        }

        if (isReparse)
        {
            state.ContainsReparsePoint = true;
            state.ReparsePointDetail ??= $"reparse point '{child.FullName}'";
            return;
        }

        var protectedDescription = ProtectedContentPolicy.DescribeProtectedDirectory(child.Name);
        if (protectedDescription is not null)
        {
            if (!state.ContainsProtectedContent)
            {
                state.ContainsProtectedContent = true;
                state.ProtectedContentDetail = $"{protectedDescription} at '{child.FullName}'";
            }

            return;
        }

        stack.Push(child.FullName);
    }

    private static void ProcessVerifyFile(ref FileSystemEntry entry, ProtectedContentCheck check, MeasureState state)
    {
        var protectedDescription = DescribeVerifyProtectedFile(entry.FileName, check);
        if (protectedDescription is not null && !state.ContainsProtectedContent)
        {
            state.ContainsProtectedContent = true;
            state.ProtectedContentDetail = $"{protectedDescription} at '{entry.ToFullPath().ToString()}'";
        }

        try
        {
            var length = entry.Length;
            state.SizeBytes += length;
            state.FileCount++;
            var lastWrite = entry.LastWriteTimeUtc.UtcDateTime;
            if (state.LastWriteUtc is null || lastWrite > state.LastWriteUtc)
            {
                state.LastWriteUtc = lastWrite;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            state.IsIncomplete = true;
            state.ErrorReason ??= ex.Message;
        }
    }

    private static void ProcessVerifySubdirectory(PendingDirectory child, MeasureState state, Stack<string> stack)
    {
        if (child.IsReparsePoint)
        {
            state.ContainsReparsePoint = true;
            state.ReparsePointDetail ??= $"reparse point '{child.FullPath}'";
            return;
        }

        var protectedDescription = ProtectedContentPolicy.DescribeProtectedDirectory(child.Name);
        if (protectedDescription is not null)
        {
            if (!state.ContainsProtectedContent)
            {
                state.ContainsProtectedContent = true;
                state.ProtectedContentDetail = $"{protectedDescription} at '{child.FullPath}'";
            }

            return;
        }

        stack.Push(child.FullPath);
    }

    private static string? DescribeVerifyProtectedFile(ReadOnlySpan<char> fileName, ProtectedContentCheck check)
    {
        var trimmed = fileName.Trim();
        if (trimmed.IsEmpty
            || trimmed.Contains('\\')
            || trimmed.Contains('/')
            || (trimmed.Length == 1 && trimmed[0] == '.')
            || (trimmed.Length == 2 && trimmed[0] == '.' && trimmed[1] == '.'))
        {
            return ProtectedContentPolicy.DescribeProtectedFile(fileName.ToString(), check);
        }

        if (IsVersionControlName(trimmed))
        {
            return ProtectedContentPolicy.DescribeProtectedFile(fileName.ToString(), check);
        }

        if (check is ProtectedContentCheck.GeneratedOutput or ProtectedContentCheck.PackageContent)
        {
            return null;
        }

        var extension = GetNameExtension(trimmed);
        if (extension.IsEmpty || !ProtectedFileExtensions.Contains(extension))
        {
            return null;
        }

        return ProtectedContentPolicy.DescribeProtectedFile(fileName.ToString(), check);
    }

    private static bool IsVersionControlName(ReadOnlySpan<char> name)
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

    private static ReadOnlySpan<char> GetNameExtension(ReadOnlySpan<char> fileName)
    {
        var index = fileName.LastIndexOf('.');
        return index <= 0 || index == fileName.Length - 1 ? ReadOnlySpan<char>.Empty : fileName[index..];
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

    private readonly record struct PendingDirectory(string FullPath, string Name, bool IsReparsePoint);

    private static HashSet<string>? NormalizeExclusions(IReadOnlySet<string>? excludedDirectories)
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

    private static void RecordAccessFailure(MeasureState state, string reason, bool isRoot)
    {
        if (isRoot)
        {
            state.IsAccessible = false;
        }

        state.IsIncomplete = true;
        state.ErrorReason ??= reason;
    }

    private static bool TryGetReparse(FileSystemInfo info)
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

    private static bool IsReparsePoint(FileSystemInfo info)
    {
        return TryGetReparse(info);
    }

    private static void OfferCandidate(PriorityQueue<FileEntryInfo, long> heap, FileEntryInfo candidate, int maxResults)
    {
        if (heap.Count < maxResults)
        {
            heap.Enqueue(candidate, candidate.SizeBytes);
            return;
        }

        if (heap.TryPeek(out _, out var smallest) && candidate.SizeBytes > smallest)
        {
            heap.DequeueEnqueue(candidate, candidate.SizeBytes);
        }
    }

    private sealed class MeasureState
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
