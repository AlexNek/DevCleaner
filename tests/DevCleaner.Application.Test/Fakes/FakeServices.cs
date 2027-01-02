using System.Collections.Concurrent;
using DevCleaner.Domain;

namespace DevCleaner.Application.Test.Fakes;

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

    public Action<string>? OnRecycle { get; set; }

    public OperationResult Recycle(string path, IProgress<RecycleProgress>? progress = null)
    {
        RecycledPaths.Add(path);
        OnRecycle?.Invoke(path);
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

    public Action<string, string>? OnMove { get; set; }

    public ArchiveMoveResult Move(string sourcePath, string destinationPath)
    {
        Moves.Add((sourcePath, destinationPath));
        OnMove?.Invoke(sourcePath, destinationPath);
        return Result;
    }
}

public sealed class FakeShellService : IShellService
{
    public List<string> OpenedContainers { get; } = [];

    public List<string> OpenedFiles { get; } = [];

    public List<string> OpenedUrls { get; } = [];

    public OperationResult OpenContainingFolder(string path)
    {
        OpenedContainers.Add(path);
        return OperationResult.Ok();
    }

    public OperationResult OpenFile(string path)
    {
        OpenedFiles.Add(path);
        return OperationResult.Ok();
    }

    public OperationResult OpenUrl(string url)
    {
        OpenedUrls.Add(url);
        return OperationResult.Ok();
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

public sealed class RecordingProgress<T> : IProgress<T>
{
    private readonly ConcurrentQueue<T> _reports = new();

    public IReadOnlyList<T> Reports => _reports.ToArray();

    public void Report(T value) => _reports.Enqueue(value);
}
