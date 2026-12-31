using DevCleaner.Application.Test.Fakes;
using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Application.Test;

public sealed class CleanupActivityTests
{
    private const string Root = @"C:\test\root";

    [Fact]
    public void Execute_reports_the_started_item_and_its_running_recycle_counts_before_completion()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 100);
        AddFile(fs, @"C:\test\root\obj\b.dll", 200);
        var recycleBin = new ReportingRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var progress = new RecordingProgress<CleanupProgress>();
        var activity = new RecordingProgress<CleanupActivity>();

        var result = handler.Execute(
            Request(
                AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle),
                AnalyzedFinding(fs, @"C:\test\root\obj", CleanupDecision.Recycle)),
            progress,
            CancellationToken.None,
            activity: activity);

        result.RecycledCount.Should().Be(2);
        activity.Reports.Should().Equal(
            new CleanupActivity(1, 2, @"C:\test\root\bin", CleanupItemStage.Started),
            new CleanupActivity(1, 2, @"C:\test\root\bin", CleanupItemStage.Recycling, 1, 2),
            new CleanupActivity(1, 2, @"C:\test\root\bin", CleanupItemStage.Recycling, 2, 2),
            new CleanupActivity(2, 2, @"C:\test\root\obj", CleanupItemStage.Started),
            new CleanupActivity(2, 2, @"C:\test\root\obj", CleanupItemStage.Recycling, 1, 2),
            new CleanupActivity(2, 2, @"C:\test\root\obj", CleanupItemStage.Recycling, 2, 2));
        progress.Reports.Should().Equal(
            new CleanupProgress(1, 2, @"C:\test\root\bin", ActionOutcome.Recycled, null),
            new CleanupProgress(2, 2, @"C:\test\root\obj", ActionOutcome.Recycled, null));
    }

    [Fact]
    public void Execute_reports_the_started_item_before_its_verification_begins()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 100);
        var recycleBin = new ReportingRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var activity = new RecordingProgress<CleanupActivity>();
        var activityAtRecycle = activity.Reports.Count;

        recycleBin.OnRecycling = () => activityAtRecycle = activity.Reports.Count;
        handler.Execute(
            Request(AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle)),
            null,
            CancellationToken.None,
            activity: activity);

        activityAtRecycle.Should().Be(1);
        activity.Reports[0].Should().Be(
            new CleanupActivity(1, 1, @"C:\test\root\bin", CleanupItemStage.Started));
    }

    [Fact]
    public void Execute_does_not_report_activity_for_an_item_cancelled_before_processing()
    {
        var fs = new FakeFileSystem();
        AddFile(fs, @"C:\test\root\bin\a.dll", 100);
        var recycleBin = new ReportingRecycleBin();
        var handler = CreateHandler(fs, recycleBin);
        var activity = new RecordingProgress<CleanupActivity>();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = handler.Execute(
            Request(AnalyzedFinding(fs, @"C:\test\root\bin", CleanupDecision.Recycle)),
            null,
            cts.Token,
            activity: activity);

        result.WasCancelled.Should().BeTrue();
        activity.Reports.Should().BeEmpty();
        recycleBin.RecycledPaths.Should().BeEmpty();
    }

    private static CleanupHandler CreateHandler(FakeFileSystem fs, IRecycleBin recycleBin)
    {
        return new CleanupHandler(
            fs,
            recycleBin,
            new FakePermanentDeletion(),
            new FakeArchiveService(),
            new InMemoryHistoryStore(),
            new ArchiveHandler(new FakeEnvironment()),
            new FakeClock(),
            NullLogger<CleanupHandler>.Instance);
    }

    private static void AddFile(FakeFileSystem fs, string path, long size)
    {
        fs.AddFile(path, size, new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc));
    }

    private static Finding AnalyzedFinding(FakeFileSystem fs, string path, CleanupDecision decision)
    {
        var measure = fs.MeasureDirectory(path, ProtectedContentCheck.Full, CancellationToken.None);
        return new Finding
        {
            Path = path,
            RootPath = Root,
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
            IsConfirmed = true,
            IsGeneratedOutput = false,
            IsFullyAnalyzed = true,
            Status = FindingStatus.Discovered,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = decision,
            SizeBytes = measure.SizeBytes,
            FileCount = measure.FileCount,
            LastWriteUtc = measure.LastWriteUtc,
            Warnings = [],
        };
    }

    private static Profile Profile()
    {
        return new Profile
        {
            Id = "p",
            Name = "My profile",
            Roots = [new RootConfiguration { Path = Root }],
        };
    }

    private static CleanupRequest Request(params Finding[] findings)
    {
        return new CleanupRequest
        {
            Profile = Profile(),
            Settings = new UserSettings(),
            Findings = findings,
            PermanentDeletionAcknowledged = false,
        };
    }

    private sealed class ReportingRecycleBin : IRecycleBin
    {
        public List<string> RecycledPaths { get; } = [];

        public Action? OnRecycling { get; set; }

        public OperationResult Recycle(string path, IProgress<RecycleProgress>? progress = null)
        {
            RecycledPaths.Add(path);
            OnRecycling?.Invoke();
            progress?.Report(new RecycleProgress(1, 2));
            progress?.Report(new RecycleProgress(2, 2));
            return OperationResult.Ok();
        }
    }
}
