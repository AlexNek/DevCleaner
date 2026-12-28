using DevCleaner.Application.Test.Fakes;
using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Application.Test;

public sealed class BroadRootAnalyzerTests
{
    [Fact]
    public void Drive_root_reports_warning()
    {
        var fs = new FakeFileSystem();
        fs.AddDirectory(@"C:\projects");
        fs.AddDirectory(@"C:\other");
        var analyzer = new BroadRootAnalyzer(fs, new FakeEnvironment { UserProfilePath = @"D:\users\test" });

        var warnings = analyzer.Analyze(ProfileWithRoot(@"C:\"));

        var warning = warnings.Should().ContainSingle().Subject;
        warning.RootPath.Should().Be(@"C:\");
        warning.Message.Should().Be(
            @"Root 'C:\' is an entire drive; scanning it may take a long time and surface unrelated matches.");
    }

    [Fact]
    public void User_profile_root_and_ancestor_report_profile_warning()
    {
        var fs = new FakeFileSystem();
        fs.AddDirectory(@"C:\test\profile");
        var analyzer = new BroadRootAnalyzer(fs, new FakeEnvironment { UserProfilePath = @"C:\test\profile" });

        var exact = analyzer.Analyze(ProfileWithRoot(@"C:\test\profile"))
            .Should().ContainSingle().Subject;
        exact.Message.Should().Be(
            @"Root 'C:\test\profile' is the user profile or contains it; it mixes many unrelated folders.");

        var ancestor = analyzer.Analyze(ProfileWithRoot(@"C:\test"))
            .Should().ContainSingle().Subject;
        ancestor.Message.Should().Be(
            @"Root 'C:\test' is the user profile or contains it; it mixes many unrelated folders.");
    }

    [Fact]
    public void Missing_user_profile_root_still_reports_profile_warning()
    {
        var fs = new FakeFileSystem();
        var analyzer = new BroadRootAnalyzer(fs, new FakeEnvironment { UserProfilePath = @"C:\test\profile" });

        var warning = analyzer.Analyze(ProfileWithRoot(@"C:\test\profile"))
            .Should().ContainSingle().Subject;
        warning.Message.Should().Be(
            @"Root 'C:\test\profile' is the user profile or contains it; it mixes many unrelated folders.");
    }

    [Fact]
    public void Mixed_personal_archive_is_detected()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\folder01\App.csproj", 10);
        for (var i = 2; i <= 21; i++)
        {
            fs.AddDirectory($@"C:\test\root\folder{i:00}");
        }

        for (var i = 1; i <= 31; i++)
        {
            fs.AddFile($@"C:\test\root\loose{i:00}.txt", 10);
        }

        var analyzer = new BroadRootAnalyzer(fs, new FakeEnvironment { UserProfilePath = @"D:\users\test" });

        var warning = analyzer.Analyze(ProfileWithRoot(@"C:\test\root"))
            .Should().ContainSingle().Subject;
        warning.Message.Should().Be(
            @"Root 'C:\test\root' looks like a mixed personal archive (21 top-level folders, 31 loose files); consider narrowing the scan.");
    }

    [Fact]
    public void Unreadable_root_is_reported()
    {
        var fs = new FakeFileSystem();
        fs.AddDirectory(@"C:\test\root");
        fs.SetReadError(@"C:\test\root", "Denied.");
        var analyzer = new BroadRootAnalyzer(fs, new FakeEnvironment { UserProfilePath = @"D:\users\test" });

        var warning = analyzer.Analyze(ProfileWithRoot(@"C:\test\root"))
            .Should().ContainSingle().Subject;
        warning.Message.Should().Be(@"Root 'C:\test\root' could not be read: Denied.");
    }

    [Fact]
    public void Normal_root_returns_no_warning()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\App.csproj", 10);
        fs.AddFile(@"C:\test\root\readme.txt", 10);
        var analyzer = new BroadRootAnalyzer(fs, new FakeEnvironment { UserProfilePath = @"D:\users\test" });

        analyzer.Analyze(ProfileWithRoot(@"C:\test\root")).Should().BeEmpty();
    }

    [Fact]
    public void Duplicate_roots_are_reported_once()
    {
        var fs = new FakeFileSystem();
        fs.AddDirectory(@"C:\projects");
        var analyzer = new BroadRootAnalyzer(fs, new FakeEnvironment { UserProfilePath = @"D:\users\test" });
        var profile = new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots =
            [
                new RootConfiguration { Path = @"C:\" },
                new RootConfiguration { Path = @"C:\" },
            ],
        };

        var warnings = analyzer.Analyze(profile);

        warnings.Should().ContainSingle();
    }

    [Fact]
    public void Cancelled_analysis_stops_without_warnings()
    {
        var fs = new FakeFileSystem();
        fs.AddDirectory(@"C:\projects");
        var analyzer = new BroadRootAnalyzer(fs, new FakeEnvironment { UserProfilePath = @"D:\users\test" });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var warnings = analyzer.Analyze(ProfileWithRoot(@"C:\"), cts.Token);

        warnings.Should().BeEmpty();
    }

    private static Profile ProfileWithRoot(string rootPath)
    {
        return new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = rootPath }],
        };
    }
}
