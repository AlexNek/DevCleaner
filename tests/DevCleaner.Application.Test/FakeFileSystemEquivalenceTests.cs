using DevCleaner.Application.Test.Fakes;
using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Application.Test;

public sealed class FakeFileSystemEquivalenceTests
{
    [Fact]
    public void VerifyDirectory_matches_MeasureDirectory_on_every_revalidation_field()
    {
        var fs = new FakeFileSystem();
        fs.AddFile(@"C:\test\root\app\bin\a.dll", 100, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        fs.AddFile(@"C:\test\root\app\bin\sub\b.pdb", 250, new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        fs.AddFile(@"C:\test\root\app\bin\node_modules\pkg\index.js", 50, new DateTime(2025, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        fs.AddFile(@"C:\test\root\app\bin\App.csproj", 10);
        fs.AddFile(@"C:\test\root\app\bin\.git\HEAD", 5);
        fs.AddFile(@"C:\test\root\app\bin\App.GlobalUsings.g.cs", 5);
        fs.AddReparseDirectory(@"C:\test\root\app\bin\link");
        fs.AddDirectory(@"C:\test\root\empty");
        fs.AddFile(@"C:\test\root\denied\inner.txt", 10);
        fs.SetReadError(@"C:\test\root\denied\locked", "Denied.");
        fs.AddFile(@"C:\test\root\unreadable\file.txt", 10);
        fs.SetReadError(@"C:\test\root\unreadable", "Root denied.");

        var paths = new[]
        {
            @"C:\test\root\app\bin",
            @"C:\test\root\app\bin\sub",
            @"C:\test\root\app\bin\node_modules",
            @"C:\test\root\app\bin\link",
            @"C:\test\root\empty",
            @"C:\test\root\denied",
            @"C:\test\root\denied\locked",
            @"C:\test\root\unreadable",
            @"C:\test\root\missing",
        };

        foreach (var path in paths)
        {
            foreach (var check in Enum.GetValues<ProtectedContentCheck>())
            {
                AssertVerifyMatchesMeasure(fs, path, check);
            }
        }
    }

    private static void AssertVerifyMatchesMeasure(FakeFileSystem fs, string path, ProtectedContentCheck check)
    {
        var expected = fs.MeasureDirectory(path, check, CancellationToken.None);
        var actual = fs.VerifyDirectory(path, check, CancellationToken.None);

        actual.SizeBytes.Should().Be(expected.SizeBytes, $"{path} ({check}) SizeBytes");
        actual.FileCount.Should().Be(expected.FileCount, $"{path} ({check}) FileCount");
        actual.LastWriteUtc.Should().Be(expected.LastWriteUtc, $"{path} ({check}) LastWriteUtc");
        actual.IsAccessible.Should().Be(expected.IsAccessible, $"{path} ({check}) IsAccessible");
        actual.IsIncomplete.Should().Be(expected.IsIncomplete, $"{path} ({check}) IsIncomplete");
        actual.ErrorReason.Should().Be(expected.ErrorReason, $"{path} ({check}) ErrorReason");
        actual.ContainsProtectedContent.Should().Be(expected.ContainsProtectedContent, $"{path} ({check}) ContainsProtectedContent");
        actual.ProtectedContentDetail.Should().Be(expected.ProtectedContentDetail, $"{path} ({check}) ProtectedContentDetail");
        actual.ContainsReparsePoint.Should().Be(expected.ContainsReparsePoint, $"{path} ({check}) ContainsReparsePoint");
        actual.ReparsePointDetail.Should().Be(expected.ReparsePointDetail, $"{path} ({check}) ReparsePointDetail");
    }
}
