using System.IO;
using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Infrastructure.Test;

public sealed class FileSystemEnumeratorTests
{
    private static readonly DateTime Early = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Middle = new(2025, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Late = new(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void DirectoryExists_and_FileExists_report_presence()
    {
        using var temp = new TempDirectory();
        var file = Path.Combine(temp.Path, "a.txt");
        File.WriteAllText(file, "a");
        var enumerator = new FileSystemEnumerator();

        enumerator.DirectoryExists(temp.Path).Should().BeTrue();
        enumerator.DirectoryExists(Path.Combine(temp.Path, "missing")).Should().BeFalse();
        enumerator.FileExists(file).Should().BeTrue();
        enumerator.FileExists(Path.Combine(temp.Path, "missing.txt")).Should().BeFalse();
    }

    [Fact]
    public void ListDirectory_lists_immediate_directories_and_files_with_metadata()
    {
        using var temp = new TempDirectory();
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, "alpha"));
        Directory.CreateDirectory(Path.Combine(root, "beta"));
        var a = Path.Combine(root, "a.txt");
        var b = Path.Combine(root, "b.bin");
        File.WriteAllBytes(a, new byte[3]);
        File.WriteAllBytes(b, new byte[5]);
        File.SetLastWriteTimeUtc(a, Early);
        var enumerator = new FileSystemEnumerator();

        var listing = enumerator.ListDirectory(root);

        listing.Path.Should().Be(root);
        listing.AccessError.Should().BeNull();
        listing.Directories.Select(entry => entry.Name).Should().BeEquivalentTo("alpha", "beta");
        listing.Directories.Should().OnlyContain(entry => !entry.IsReparsePoint && entry.Path.StartsWith(root, StringComparison.OrdinalIgnoreCase));
        listing.Files.Should().HaveCount(2);
        var fileA = listing.Files.Single(entry => entry.Name == "a.txt");
        fileA.Path.Should().Be(a);
        fileA.SizeBytes.Should().Be(3);
        fileA.LastWriteUtc.Should().Be(Early);
        listing.Files.Single(entry => entry.Name == "b.bin").SizeBytes.Should().Be(5);
    }

    [Fact]
    public void ListDirectory_reports_missing_directory_as_access_error()
    {
        using var temp = new TempDirectory();
        var missing = Path.Combine(temp.Path, "missing");
        var enumerator = new FileSystemEnumerator();

        var listing = enumerator.ListDirectory(missing);

        listing.Path.Should().Be(missing);
        listing.AccessError.Should().Be("Directory not found.");
        listing.Directories.Should().BeEmpty();
        listing.Files.Should().BeEmpty();
    }

    [Fact]
    public void MeasureDirectory_sums_sizes_count_and_newest_write_time_recursively()
    {
        using var temp = new TempDirectory();
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, "sub", "deep"));
        var a = Path.Combine(root, "a.txt");
        var b = Path.Combine(root, "sub", "b.txt");
        var c = Path.Combine(root, "sub", "deep", "c.txt");
        File.WriteAllBytes(a, new byte[10]);
        File.WriteAllBytes(b, new byte[20]);
        File.WriteAllBytes(c, new byte[30]);
        File.SetLastWriteTimeUtc(a, Early);
        File.SetLastWriteTimeUtc(b, Late);
        File.SetLastWriteTimeUtc(c, Middle);
        var enumerator = new FileSystemEnumerator();

        var measure = enumerator.MeasureDirectory(root, ProtectedContentCheck.Full, CancellationToken.None);

        measure.SizeBytes.Should().Be(60);
        measure.FileCount.Should().Be(3);
        measure.LastWriteUtc.Should().Be(Late);
        measure.ContainsProtectedContent.Should().BeFalse();
        measure.ContainsReparsePoint.Should().BeFalse();
        measure.IsAccessible.Should().BeTrue();
        measure.IsIncomplete.Should().BeFalse();
        measure.ErrorReason.Should().BeNull();
    }

    [Fact]
    public void MeasureDirectory_returns_empty_measure_for_empty_folder()
    {
        using var temp = new TempDirectory();
        var enumerator = new FileSystemEnumerator();

        var measure = enumerator.MeasureDirectory(temp.Path, ProtectedContentCheck.Full, CancellationToken.None);

        measure.SizeBytes.Should().Be(0);
        measure.FileCount.Should().Be(0);
        measure.LastWriteUtc.Should().BeNull();
        measure.IsAccessible.Should().BeTrue();
        measure.IsIncomplete.Should().BeFalse();
        measure.ContainsProtectedContent.Should().BeFalse();
    }

    [Fact]
    public void MeasureDirectory_detects_project_files_and_version_control_metadata()
    {
        using var temp = new TempDirectory();
        var root = temp.Path;
        var projectFile = Path.Combine(root, "App.csproj");
        File.WriteAllText(projectFile, "<Project />");
        var gitDirectory = Path.Combine(root, ".git");
        Directory.CreateDirectory(gitDirectory);
        File.WriteAllText(Path.Combine(gitDirectory, "HEAD"), "ref: refs/heads/main");
        var enumerator = new FileSystemEnumerator();

        var projectMeasure = enumerator.MeasureDirectory(root, ProtectedContentCheck.Full, CancellationToken.None);

        projectMeasure.ContainsProtectedContent.Should().BeTrue();
        projectMeasure.ProtectedContentDetail.Should().StartWith("project/solution file 'App.csproj' at '");
        projectMeasure.ProtectedContentDetail.Should().EndWith("App.csproj'");

        var gitOnly = temp.Combine("git-only");
        Directory.CreateDirectory(Path.Combine(gitOnly, ".git"));
        File.WriteAllText(Path.Combine(gitOnly, ".git", "HEAD"), "ref: refs/heads/main");
        var gitMeasure = enumerator.MeasureDirectory(gitOnly, ProtectedContentCheck.Full, CancellationToken.None);

        gitMeasure.ContainsProtectedContent.Should().BeTrue();
        gitMeasure.ProtectedContentDetail.Should().StartWith("version-control metadata '.git' at '");
        gitMeasure.ProtectedContentDetail.Should().EndWith(".git'");
    }

    [Fact]
    public void MeasureDirectory_ignores_tool_generated_project_and_source_files()
    {
        using var temp = new TempDirectory();
        var root = temp.Path;
        File.WriteAllText(Path.Combine(root, "App.csproj.nuget.g.props"), "<Project />");
        File.WriteAllText(Path.Combine(root, "App.csproj.nuget.g.targets"), "<Project />");
        File.WriteAllText(Path.Combine(root, "App.AssemblyInfo.cs"), "// generated");
        File.WriteAllText(Path.Combine(root, "App.GlobalUsings.g.cs"), "// generated");
        File.WriteAllText(Path.Combine(root, ".NETCoreApp,Version=v11.0.AssemblyAttributes.cs"), "// generated");
        var enumerator = new FileSystemEnumerator();

        var generatedOnly = enumerator.MeasureDirectory(root, ProtectedContentCheck.Full, CancellationToken.None);

        generatedOnly.ContainsProtectedContent.Should().BeFalse();
        generatedOnly.ProtectedContentDetail.Should().BeNull();

        var withProjectFile = temp.Combine("with-project-file");
        Directory.CreateDirectory(withProjectFile);
        File.WriteAllText(Path.Combine(withProjectFile, "Directory.Build.props"), "<Project />");

        var projectFileMeasure = enumerator.MeasureDirectory(withProjectFile, ProtectedContentCheck.Full, CancellationToken.None);

        projectFileMeasure.ContainsProtectedContent.Should().BeTrue();
        projectFileMeasure.ProtectedContentDetail.Should().StartWith("project/solution file 'Directory.Build.props' at '");

        var withSourceFile = temp.Combine("with-source-file");
        Directory.CreateDirectory(withSourceFile);
        File.WriteAllText(Path.Combine(withSourceFile, "AssemblyInfo.cs"), "// hand-authored");

        var sourceFileMeasure = enumerator.MeasureDirectory(withSourceFile, ProtectedContentCheck.Full, CancellationToken.None);

        sourceFileMeasure.ContainsProtectedContent.Should().BeTrue();
        sourceFileMeasure.ProtectedContentDetail.Should().StartWith("source file 'AssemblyInfo.cs' at '");
    }

    [Fact]
    public void MeasureDirectory_dependency_and_generated_output_modes_apply_their_content_rules()
    {
        using var temp = new TempDirectory();
        var root = temp.Path;
        File.WriteAllText(Path.Combine(root, "Program.cs"), "class Program {}");
        var enumerator = new FileSystemEnumerator();

        var fullMeasure = enumerator.MeasureDirectory(root, ProtectedContentCheck.Full, CancellationToken.None);
        var dependencyMeasure = enumerator.MeasureDirectory(root, ProtectedContentCheck.DependencyFolder, CancellationToken.None);
        var generatedMeasure = enumerator.MeasureDirectory(root, ProtectedContentCheck.GeneratedOutput, CancellationToken.None);

        fullMeasure.ContainsProtectedContent.Should().BeTrue();
        fullMeasure.ProtectedContentDetail.Should().StartWith("source file 'Program.cs' at '");
        dependencyMeasure.ContainsProtectedContent.Should().BeFalse();
        dependencyMeasure.ProtectedContentDetail.Should().BeNull();
        generatedMeasure.ContainsProtectedContent.Should().BeFalse();
        generatedMeasure.ProtectedContentDetail.Should().BeNull();
        generatedMeasure.SizeBytes.Should().Be(fullMeasure.SizeBytes);
        generatedMeasure.FileCount.Should().Be(1);
    }

    [Fact]
    public void MeasureDirectory_generated_output_mode_skips_project_and_source_files_but_keeps_version_control_metadata()
    {
        using var temp = new TempDirectory();
        var root = temp.Path;
        File.WriteAllText(Path.Combine(root, "Directory.Build.props"), "<Project />");
        File.WriteAllText(Path.Combine(root, "App.csproj.nuget.g.props"), "<Project />");
        File.WriteAllText(Path.Combine(root, "App.cs"), "class App {}");
        var enumerator = new FileSystemEnumerator();

        var outputMeasure = enumerator.MeasureDirectory(root, ProtectedContentCheck.GeneratedOutput, CancellationToken.None);

        outputMeasure.ContainsProtectedContent.Should().BeFalse();
        outputMeasure.ProtectedContentDetail.Should().BeNull();

        var withSvn = temp.Combine("with-svn");
        Directory.CreateDirectory(Path.Combine(withSvn, ".svn"));
        File.WriteAllText(Path.Combine(withSvn, ".svn", "entries"), "entries");

        var svnMeasure = enumerator.MeasureDirectory(withSvn, ProtectedContentCheck.GeneratedOutput, CancellationToken.None);

        svnMeasure.ContainsProtectedContent.Should().BeTrue();
        svnMeasure.ProtectedContentDetail.Should().StartWith("version-control metadata '.svn' at '");
    }

    [Fact]
    public void MeasureDirectory_reports_missing_root_as_inaccessible()
    {
        using var temp = new TempDirectory();
        var enumerator = new FileSystemEnumerator();

        var measure = enumerator.MeasureDirectory(Path.Combine(temp.Path, "missing"), ProtectedContentCheck.Full, CancellationToken.None);

        measure.IsAccessible.Should().BeFalse();
        measure.IsIncomplete.Should().BeTrue();
        measure.ErrorReason.Should().Be("Directory not found.");
        measure.SizeBytes.Should().Be(0);
        measure.FileCount.Should().Be(0);
    }

    [Fact]
    public void MeasureDirectory_honors_cancellation()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(Path.Combine(temp.Path, "a.txt"), "a");
        var enumerator = new FileSystemEnumerator();

        Action act = () => enumerator.MeasureDirectory(
            temp.Path, ProtectedContentCheck.Full, new CancellationToken(canceled: true));

        act.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void FindLargestFiles_returns_largest_first_with_path_tie_break_and_limit()
    {
        using var temp = new TempDirectory();
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, "sub"));
        var a = Path.Combine(root, "a.bin");
        var b = Path.Combine(root, "sub", "b.bin");
        var c = Path.Combine(root, "c.bin");
        var d = Path.Combine(root, "sub", "d.bin");
        File.WriteAllBytes(a, new byte[300]);
        File.WriteAllBytes(b, new byte[300]);
        File.WriteAllBytes(c, new byte[200]);
        File.WriteAllBytes(d, new byte[100]);
        var enumerator = new FileSystemEnumerator();

        var all = enumerator.FindLargestFiles(root, 10, CancellationToken.None);
        var limited = enumerator.FindLargestFiles(root, 2, CancellationToken.None);

        all.Select(file => file.Path).Should().Equal(a, b, c, d);
        all.Select(file => file.SizeBytes).Should().Equal(300, 300, 200, 100);
        limited.Select(file => file.Path).Should().Equal(a, b);
    }

    [Fact]
    public void FindLargestFiles_returns_empty_for_non_positive_limit_or_missing_root()
    {
        using var temp = new TempDirectory();
        File.WriteAllBytes(Path.Combine(temp.Path, "a.bin"), new byte[10]);
        var enumerator = new FileSystemEnumerator();

        enumerator.FindLargestFiles(temp.Path, 0, CancellationToken.None).Should().BeEmpty();
        enumerator.FindLargestFiles(temp.Path, -1, CancellationToken.None).Should().BeEmpty();
        enumerator.FindLargestFiles(Path.Combine(temp.Path, "missing"), 5, CancellationToken.None).Should().BeEmpty();
    }

    [Fact]
    public void FindLargestFiles_honors_cancellation()
    {
        using var temp = new TempDirectory();
        var enumerator = new FileSystemEnumerator();

        Action act = () => enumerator.FindLargestFiles(
            temp.Path, 5, new CancellationToken(canceled: true));

        act.Should().Throw<OperationCanceledException>();
    }
}
