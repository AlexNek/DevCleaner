using System.IO;
using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Infrastructure.Test;

public sealed class ArchiveServiceTests
{
    [Fact]
    public void Move_directory_creates_parents_and_moves_tree_on_same_volume()
    {
        using var temp = new TempDirectory();
        var source = temp.Combine("source", "app", "dist");
        Directory.CreateDirectory(Path.Combine(source, "nested"));
        File.WriteAllText(Path.Combine(source, "a.txt"), "a");
        File.WriteAllText(Path.Combine(source, "nested", "b.txt"), "b");
        var destination = temp.Combine("archive", "root", "app", "dist");
        var service = CreateService();

        var result = service.Move(source, destination);

        result.Should().Be(ArchiveMoveResult.Ok());
        Directory.Exists(source).Should().BeFalse();
        File.ReadAllText(Path.Combine(destination, "a.txt")).Should().Be("a");
        File.ReadAllText(Path.Combine(destination, "nested", "b.txt")).Should().Be("b");
    }

    [Fact]
    public void Move_file_creates_parents_and_moves_file_on_same_volume()
    {
        using var temp = new TempDirectory();
        var source = temp.Combine("source", "file.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        File.WriteAllText(source, "content");
        var destination = temp.Combine("archive", "root", "file.txt");
        var service = CreateService();

        var result = service.Move(source, destination);

        result.Should().Be(ArchiveMoveResult.Ok());
        File.Exists(source).Should().BeFalse();
        File.ReadAllText(destination).Should().Be("content");
    }

    [Fact]
    public void Move_reports_collision_and_preserves_both_source_and_destination()
    {
        using var temp = new TempDirectory();
        var source = temp.Combine("source", "dist");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "new.txt"), "new");
        var destination = temp.Combine("archive", "root", "dist");
        Directory.CreateDirectory(destination);
        File.WriteAllText(Path.Combine(destination, "existing.txt"), "existing");
        var service = CreateService();

        var result = service.Move(source, destination);

        result.Success.Should().BeFalse();
        result.DestinationExists.Should().BeTrue();
        result.Error.Should().Be("Archive destination already exists; skipped (existing archive content is never overwritten).");
        File.ReadAllText(Path.Combine(source, "new.txt")).Should().Be("new");
        File.ReadAllText(Path.Combine(destination, "existing.txt")).Should().Be("existing");
        File.Exists(Path.Combine(destination, "new.txt")).Should().BeFalse();
    }

    [Fact]
    public void Move_rejects_destination_inside_or_equal_to_source()
    {
        using var temp = new TempDirectory();
        var source = temp.Combine("source", "dist");
        Directory.CreateDirectory(source);
        var service = CreateService();

        service.Move(source, source).Should().Be(ArchiveMoveResult.Fail("Archive destination cannot be inside the source."));
        service.Move(source, Path.Combine(source, "nested")).Should().Be(
            ArchiveMoveResult.Fail("Archive destination cannot be inside the source."));
        Directory.Exists(source).Should().BeTrue();
    }

    [Fact]
    public void Move_rejects_empty_and_relative_paths()
    {
        using var temp = new TempDirectory();
        var source = temp.Combine("source", "dist");
        Directory.CreateDirectory(source);
        var destination = temp.Combine("archive", "dist");
        var service = CreateService();

        service.Move(" ", destination).Should().Be(ArchiveMoveResult.Fail("Source or destination path is empty."));
        service.Move(source, string.Empty).Should().Be(ArchiveMoveResult.Fail("Source or destination path is empty."));
        service.Move("relative\\source", destination).Should().Be(
            ArchiveMoveResult.Fail("Archive source and destination must be absolute paths."));
        service.Move(source, "relative\\destination").Should().Be(
            ArchiveMoveResult.Fail("Archive source and destination must be absolute paths."));
    }

    [Fact]
    public void Move_reports_missing_source()
    {
        using var temp = new TempDirectory();
        var service = CreateService();

        var result = service.Move(temp.Combine("source", "missing"), temp.Combine("archive", "missing"));

        result.Should().Be(ArchiveMoveResult.Fail("Source no longer exists."));
    }

    [Fact]
    public void Move_returns_failure_when_destination_parent_cannot_be_created()
    {
        using var temp = new TempDirectory();
        var source = temp.Combine("source", "dist");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "a.txt"), "a");
        var blocker = temp.Combine("blocker");
        File.WriteAllText(blocker, "file blocks directory creation");
        var destination = Path.Combine(blocker, "nested", "dist");
        var service = CreateService();

        var result = service.Move(source, destination);

        result.Success.Should().BeFalse();
        result.DestinationExists.Should().BeFalse();
        result.Error.Should().StartWith("Archive move failed: ");
        File.Exists(Path.Combine(source, "a.txt")).Should().BeTrue();
    }

    private static ArchiveService CreateService()
    {
        return new ArchiveService(NullLogger<ArchiveService>.Instance, new SystemEnvironment());
    }
}

public sealed class PermanentDeletionServiceTests
{
    [Fact]
    public void DeletePermanently_removes_directory_recursively()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("junk");
        Directory.CreateDirectory(Path.Combine(directory, "nested"));
        File.WriteAllText(Path.Combine(directory, "a.bin"), "a");
        File.WriteAllText(Path.Combine(directory, "nested", "b.bin"), "b");
        var service = new PermanentDeletionService(NullLogger<PermanentDeletionService>.Instance);

        var result = service.DeletePermanently(directory);

        result.Should().Be(OperationResult.Ok());
        Directory.Exists(directory).Should().BeFalse();
    }

    [Fact]
    public void DeletePermanently_removes_file()
    {
        using var temp = new TempDirectory();
        var file = temp.Combine("junk.bin");
        File.WriteAllText(file, "a");
        var service = new PermanentDeletionService(NullLogger<PermanentDeletionService>.Instance);

        var result = service.DeletePermanently(file);

        result.Should().Be(OperationResult.Ok());
        File.Exists(file).Should().BeFalse();
    }

    [Fact]
    public void DeletePermanently_reports_missing_candidate()
    {
        using var temp = new TempDirectory();
        var service = new PermanentDeletionService(NullLogger<PermanentDeletionService>.Instance);

        service.DeletePermanently(temp.Combine("missing")).Should().Be(OperationResult.Fail("Candidate no longer exists."));
        service.DeletePermanently("  ").Should().Be(OperationResult.Fail("Candidate no longer exists."));
    }
}
