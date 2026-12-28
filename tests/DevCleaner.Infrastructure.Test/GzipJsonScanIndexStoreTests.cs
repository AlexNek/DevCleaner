using System.IO;
using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Infrastructure.Test;

public sealed class GzipJsonScanIndexStoreTests
{
    [Fact]
    public void Save_and_Load_round_trip_the_directory_index()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("sessions");
        var store = new GzipJsonScanIndexStore(() => directory, NullLogger.Instance);
        var index = Index("sig-1");

        store.Save("p1", index);

        File.Exists(Path.Combine(directory, "p1.index.json.gz")).Should().BeTrue();
        var loaded = store.Load("p1");
        loaded.Should().NotBeNull();
        loaded!.Signature.Should().Be("sig-1");
        loaded.Directories.Should().BeEquivalentTo(index.Directories);
    }

    [Fact]
    public void Load_returns_null_when_index_is_missing_or_corrupt()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("sessions");
        var store = new GzipJsonScanIndexStore(() => directory, NullLogger.Instance);

        store.Load("p1").Should().BeNull();
        store.Load("  ").Should().BeNull();

        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "p1.index.json.gz"), "not gzip");
        store.Load("p1").Should().BeNull();
    }

    [Fact]
    public void Delete_removes_the_index_and_ignores_missing_entries()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("sessions");
        var store = new GzipJsonScanIndexStore(() => directory, NullLogger.Instance);
        store.Save("p1", Index("sig-1"));

        store.Delete(" ");
        store.Delete("p1");
        store.Delete("p1");

        File.Exists(Path.Combine(directory, "p1.index.json.gz")).Should().BeFalse();
        store.Load("p1").Should().BeNull();
    }

    [Fact]
    public void Save_rejects_null_index_and_ignores_blank_profile_id()
    {
        using var temp = new TempDirectory();
        var directory = temp.Combine("sessions");
        var store = new GzipJsonScanIndexStore(() => directory, NullLogger.Instance);

        Action act = () => store.Save("p1", null!);

        act.Should().Throw<ArgumentNullException>();
        store.Save("  ", Index("sig-1"));
        Directory.Exists(directory).Should().BeFalse();
    }

    private static ScanDirectoryIndex Index(string signature)
    {
        return new ScanDirectoryIndex
        {
            Signature = signature,
            Directories =
            [
                new ScanDirectoryIndexEntry
                {
                    Path = @"C:\test\root\app",
                    LastWriteUtc = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc),
                    Directories =
                    [
                        new ScanDirectoryIndexChild { Name = "bin", IsReparsePoint = false },
                        new ScanDirectoryIndexChild { Name = "link", IsReparsePoint = true },
                    ],
                    MarkerPatterns = ["*.csproj"],
                },
            ],
        };
    }
}
