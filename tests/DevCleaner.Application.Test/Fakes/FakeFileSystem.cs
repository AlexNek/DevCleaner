using DevCleaner.Domain;

namespace DevCleaner.Application.Test.Fakes;

/// <summary>Hermetic in-memory file system mirroring the real enumerator's semantics.</summary>
public sealed class FakeFileSystem : IFileSystemEnumerator
{
    public static readonly DateTime DefaultTime = new(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly Dictionary<string, FakeDirectory> _directories = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FakeFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _readErrors = new(StringComparer.OrdinalIgnoreCase);

    public FakeFileSystem()
    {
        EnsureAncestors(@"C:\");
    }

    public void AddDirectory(string path)
    {
        EnsureAncestors(PathText.Normalize(path));
    }

    public void AddFile(string path, long sizeBytes = 0, DateTime? lastWriteUtc = null, string? text = null)
    {
        var normalized = PathText.Normalize(path);
        var parent = PathText.GetParent(normalized) ?? normalized;
        AddDirectory(parent);
        _files[normalized] = new FakeFile(
            PathText.GetLeaf(normalized),
            normalized,
            sizeBytes,
            lastWriteUtc ?? DefaultTime,
            text);
    }

    public void AddReparseDirectory(string path)
    {
        var normalized = PathText.Normalize(path);
        var parent = PathText.GetParent(normalized)!;
        EnsureAncestors(parent);
        _directories[normalized] = new FakeDirectory(
            PathText.GetLeaf(normalized),
            normalized,
            IsReparsePoint: true,
            DefaultTime);
    }

    public void SetDirectoryLastWriteTimeUtc(string path, DateTime lastWriteUtc)
    {
        var normalized = PathText.Normalize(path);
        if (_directories.TryGetValue(normalized, out var directory))
        {
            _directories[normalized] = directory with { LastWriteUtc = lastWriteUtc };
        }
    }

    public void SetReadError(string path, string message = "Access denied.")
    {
        _readErrors[PathText.Normalize(path)] = message;
    }

    public void ClearReadError(string path)
    {
        _readErrors.Remove(PathText.Normalize(path));
    }

    public void RemoveDirectory(string path)
    {
        var normalized = PathText.Normalize(path);
        foreach (var file in _files.Keys.Where(key => PathText.IsSameOrWithin(normalized, key)).ToList())
        {
            _files.Remove(file);
        }

        foreach (var directory in _directories.Keys
                     .Where(key => PathText.IsSameOrWithin(normalized, key))
                     .OrderByDescending(key => key.Length)
                     .ToList())
        {
            _directories.Remove(directory);
        }
    }

    public bool DirectoryExists(string path)
    {
        return _directories.ContainsKey(PathText.Normalize(path));
    }

    public bool FileExists(string path)
    {
        return _files.ContainsKey(PathText.Normalize(path));
    }

    public DirectoryListing ListDirectory(string path)
    {
        var normalized = PathText.Normalize(path);
        if (_readErrors.TryGetValue(normalized, out var error))
        {
            return new DirectoryListing(normalized, [], [], error);
        }

        if (!_directories.ContainsKey(normalized))
        {
            return new DirectoryListing(normalized, [], [], "Directory not found.");
        }

        var directories = _directories.Values
            .Where(directory => PathText.EqualsPath(PathText.GetParent(directory.Path), normalized))
            .OrderBy(directory => directory.Name, StringComparer.OrdinalIgnoreCase)
            .Select(directory => new DirectoryEntryInfo(
                directory.Path,
                directory.Name,
                directory.IsReparsePoint,
                directory.LastWriteUtc))
            .ToList();
        var files = _files.Values
            .Where(file => PathText.EqualsPath(PathText.GetParent(file.Path), normalized))
            .OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase)
            .Select(file => new FileEntryInfo(file.Path, file.Name, file.SizeBytes, file.LastWriteUtc))
            .ToList();
        return new DirectoryListing(normalized, directories, files, null);
    }

    public DateTime? GetDirectoryLastWriteTimeUtc(string path)
    {
        return _directories.TryGetValue(PathText.Normalize(path), out var directory)
            ? directory.LastWriteUtc
            : null;
    }

    public string? ReadTextFile(string path, int maxLength)
    {
        if (maxLength <= 0 || !_files.TryGetValue(PathText.Normalize(path), out var file) || file.Text is null)
        {
            return null;
        }

        return file.Text.Length <= maxLength ? file.Text : file.Text[..maxLength];
    }

    public DirectoryMeasure MeasureDirectory(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken,
        IReadOnlySet<string>? excludedDirectories = null)
    {
        return Walk(path, check, cancellationToken, excludedDirectories, collectEvidence: true);
    }

    public DirectoryMeasure VerifyDirectory(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken)
    {
        return Walk(path, check, cancellationToken, excludedDirectories: null, collectEvidence: false);
    }

    private DirectoryMeasure Walk(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken,
        IReadOnlySet<string>? excludedDirectories,
        bool collectEvidence)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = PathText.Normalize(path);
        var exclusions = excludedDirectories is null
            ? null
            : new HashSet<string>(excludedDirectories.Select(PathText.Normalize), StringComparer.OrdinalIgnoreCase);
        if (_readErrors.TryGetValue(normalized, out var rootError))
        {
            return new DirectoryMeasure { IsAccessible = false, IsIncomplete = true, ErrorReason = rootError };
        }

        if (!_directories.ContainsKey(normalized))
        {
            return new DirectoryMeasure { IsAccessible = false, IsIncomplete = true, ErrorReason = "Directory not found." };
        }

        var state = new MeasureState();
        var stack = new Stack<string>();
        if (_directories[normalized].IsReparsePoint)
        {
            state.ContainsReparsePoint = true;
            state.ReparsePointDetail = $"reparse point '{normalized}'";
            return state.ToMeasure();
        }

        stack.Push(normalized);
        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = stack.Pop();
            foreach (var file in _files.Values.Where(item => PathText.EqualsPath(PathText.GetParent(item.Path), current)))
            {
                if (collectEvidence)
                {
                    state.AddEvidence(file.Name);
                }

                var protectedDescription = ProtectedContentPolicy.DescribeProtectedFile(file.Name, check);
                if (protectedDescription is not null && !state.ContainsProtectedContent)
                {
                    state.ContainsProtectedContent = true;
                    state.ProtectedContentDetail = $"{protectedDescription} at '{file.Path}'";
                }

                state.SizeBytes += file.SizeBytes;
                state.FileCount++;
                if (state.LastWriteUtc is null || file.LastWriteUtc > state.LastWriteUtc)
                {
                    state.LastWriteUtc = file.LastWriteUtc;
                }
            }

            foreach (var child in _directories.Values.Where(item => PathText.EqualsPath(PathText.GetParent(item.Path), current)))
            {
                if (exclusions is not null && exclusions.Contains(child.Path))
                {
                    continue;
                }

                if (child.IsReparsePoint)
                {
                    state.ContainsReparsePoint = true;
                    state.ReparsePointDetail ??= $"reparse point '{child.Path}'";
                    continue;
                }

                var protectedDescription = ProtectedContentPolicy.DescribeProtectedDirectory(child.Name);
                if (protectedDescription is not null)
                {
                    if (!state.ContainsProtectedContent)
                    {
                        state.ContainsProtectedContent = true;
                        state.ProtectedContentDetail = $"{protectedDescription} at '{child.Path}'";
                    }

                    continue;
                }

                if (_readErrors.TryGetValue(child.Path, out var childError))
                {
                    state.IsIncomplete = true;
                    state.ErrorReason ??= childError;
                    continue;
                }

                stack.Push(child.Path);
            }
        }

        return state.ToMeasure();
    }

    public IReadOnlyList<FileEntryInfo> FindLargestFiles(string rootPath, int maxResults, CancellationToken cancellationToken)
    {
        if (maxResults <= 0)
        {
            return [];
        }

        var normalized = PathText.Normalize(rootPath);
        if (!_directories.ContainsKey(normalized) || _directories[normalized].IsReparsePoint)
        {
            return [];
        }

        var entries = new List<FileEntryInfo>();
        var stack = new Stack<string>();
        stack.Push(normalized);
        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = stack.Pop();
            if (_readErrors.ContainsKey(current))
            {
                continue;
            }

            foreach (var child in _directories.Values.Where(item => PathText.EqualsPath(PathText.GetParent(item.Path), current)))
            {
                if (!child.IsReparsePoint)
                {
                    stack.Push(child.Path);
                }
            }

            entries.AddRange(_files.Values
                .Where(file => PathText.EqualsPath(PathText.GetParent(file.Path), current))
                .Select(file => new FileEntryInfo(file.Path, file.Name, file.SizeBytes, file.LastWriteUtc)));
        }

        return entries
            .OrderByDescending(file => file.SizeBytes)
            .ThenBy(file => file.Path, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults)
            .ToList();
    }

    private void EnsureAncestors(string normalizedPath)
    {
        var current = normalizedPath;
        while (current.Length > 0)
        {
            if (!_directories.ContainsKey(current))
            {
                _directories[current] = new FakeDirectory(PathText.GetLeaf(current), current, IsReparsePoint: false, DefaultTime);
            }

            current = PathText.GetParent(current) ?? string.Empty;
        }
    }

    private sealed record FakeDirectory(string Name, string Path, bool IsReparsePoint, DateTime LastWriteUtc);

    private sealed record FakeFile(string Name, string Path, long SizeBytes, DateTime LastWriteUtc, string? Text = null);

    private sealed class MeasureState
    {
        public long SizeBytes { get; set; }

        public int FileCount { get; set; }

        public DateTime? LastWriteUtc { get; set; }

        public bool ContainsProtectedContent { get; set; }

        public string? ProtectedContentDetail { get; set; }

        public bool ContainsReparsePoint { get; set; }

        public string? ReparsePointDetail { get; set; }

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
