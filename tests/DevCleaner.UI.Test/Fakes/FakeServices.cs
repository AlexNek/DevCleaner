using DevCleaner.Domain;

namespace DevCleaner.UI.Test.Fakes;

public sealed class FakeClock : IClock
{
    public DateTime UtcNow { get; set; } = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
}

public sealed class FakeEnvironment : ISystemEnvironment
{
    public string UserProfilePath { get; set; } = @"C:\test\profile";

    public string GetUserProfilePath() => UserProfilePath;

    public string GetVolumeRoot(string path) => PathText.GetVolumeRootText(path);
}

public sealed class FakeRecycleBin : IRecycleBin
{
    public List<string> RecycledPaths { get; } = [];

    public OperationResult Result { get; set; } = OperationResult.Ok();

    public Action<IProgress<RecycleProgress>?>? OnRecycle { get; set; }

    public OperationResult Recycle(string path, IProgress<RecycleProgress>? progress = null)
    {
        RecycledPaths.Add(path);
        OnRecycle?.Invoke(progress);
        return Result;
    }
}

public sealed class FakePermanentDeletion : IPermanentDeletionService
{
    public List<string> DeletedPaths { get; } = [];

    public OperationResult Result { get; set; } = OperationResult.Ok();

    public OperationResult DeletePermanently(string path)
    {
        DeletedPaths.Add(path);
        return Result;
    }
}

public sealed class FakeArchiveService : IArchiveService
{
    public List<(string Source, string Destination)> Moves { get; } = [];

    public ArchiveMoveResult Result { get; set; } = ArchiveMoveResult.Ok();

    public ArchiveMoveResult Move(string sourcePath, string destinationPath)
    {
        Moves.Add((sourcePath, destinationPath));
        return Result;
    }
}

public sealed class FakeShellService : IShellService
{
    public List<string> OpenedContainers { get; } = [];

    public List<string> OpenedFiles { get; } = [];

    public List<string> OpenedUrls { get; } = [];

    public string? FailureMessage { get; set; }

    public OperationResult OpenContainingFolder(string path)
    {
        return FailOrRecord(OpenedContainers, path);
    }

    public OperationResult OpenFile(string path)
    {
        return FailOrRecord(OpenedFiles, path);
    }

    public OperationResult OpenUrl(string url)
    {
        return FailOrRecord(OpenedUrls, url);
    }

    private OperationResult FailOrRecord(List<string> opened, string target)
    {
        if (FailureMessage is not null)
        {
            return OperationResult.Fail(FailureMessage);
        }

        opened.Add(target);
        return OperationResult.Ok();
    }
}

public sealed class ThrowingFileSystem : IFileSystemEnumerator
{
    private readonly FakeFileSystem _inner = new();

    public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

    public bool FileExists(string path) => _inner.FileExists(path);

    public DirectoryListing ListDirectory(string path) => throw new InvalidOperationException("list failed");

    public DateTime? GetDirectoryLastWriteTimeUtc(string path) => _inner.GetDirectoryLastWriteTimeUtc(path);

    public string? ReadTextFile(string path, int maxLength) => _inner.ReadTextFile(path, maxLength);

    public DirectoryMeasure MeasureDirectory(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken,
        IReadOnlySet<string>? excludedDirectories = null)
    {
        return _inner.MeasureDirectory(path, check, cancellationToken, excludedDirectories);
    }

    public DirectoryMeasure VerifyDirectory(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken)
    {
        return _inner.VerifyDirectory(path, check, cancellationToken);
    }

    public IReadOnlyList<FileEntryInfo> FindLargestFiles(string rootPath, int maxResults, CancellationToken cancellationToken)
    {
        throw new InvalidOperationException("largest failed");
    }
}

public sealed class FakeReportExporter : IReportExporter
{
    public List<(CleanupRunRecord Run, ReportFormat Format, string DestinationPath)> Exports { get; } = [];

    public OperationResult Result { get; set; } = OperationResult.Ok();

    public OperationResult Export(CleanupRunRecord run, ReportFormat format, string destinationPath)
    {
        Exports.Add((run, format, destinationPath));
        return Result;
    }
}
