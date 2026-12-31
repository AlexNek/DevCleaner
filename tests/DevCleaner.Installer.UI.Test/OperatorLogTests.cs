using System.IO;
using DevCleaner.Installer.Services;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Installer.UI.Test;

/// <summary>
/// The operator channel of the update flow, pointed at the test's own temp folder — the
/// shipped <c>%TEMP%\devcleaner-relaunch.log</c> is never written by a test (<c>E5</c>).
/// </summary>
public sealed class OperatorLogTests
{
    [Fact]
    public void Append_writes_one_iso_8601_prefixed_line_per_call()
    {
        using var temp = new TempFolder();
        var path = Path.Combine(temp.Path, "operator.log");
        var log = new OperatorLog(path);

        log.Append("first line");
        log.Append("second line");

        var lines = File.ReadAllLines(path);
        lines.Should().HaveCount(2);
        lines[0].Should().MatchRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{7}[+-]\d{2}:\d{2} first line$");
        lines[1].Should().MatchRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{7}[+-]\d{2}:\d{2} second line$");
    }

    [Fact]
    public void Append_ends_every_line_with_the_newline_the_reader_splits_on()
    {
        using var temp = new TempFolder();
        var path = Path.Combine(temp.Path, "operator.log");

        new OperatorLog(path).Append("relaunch started via cmd.");

        File.ReadAllText(path).Should().EndWith("relaunch started via cmd.\n");
    }

    [Fact]
    public void Append_never_throws_when_the_path_cannot_be_written()
    {
        using var temp = new TempFolder();
        // A directory where a file has to be created: the write fails and must stay invisible.
        var log = new OperatorLog(temp.Path);

        var call = () => log.Append("diagnostic");

        call.Should().NotThrow();
    }

    [Fact]
    public void The_default_path_is_the_operator_file_in_the_system_temp_folder()
    {
        // The shipped name is what the update flow's operator reads; constructing must not write.
        var expected = Path.Combine(Path.GetTempPath(), "devcleaner-relaunch.log");
        var existedBefore = File.Exists(expected);

        var log = new OperatorLog();

        log.LogPath.Should().Be(expected);
        File.Exists(expected).Should().Be(existedBefore);
    }
}
