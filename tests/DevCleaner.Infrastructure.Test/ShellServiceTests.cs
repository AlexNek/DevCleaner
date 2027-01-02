using System.Diagnostics;
using System.IO;
using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Infrastructure.Test;

/// <summary>
/// Hermetic coverage of <see cref="ShellService"/>: the Explorer arguments it builds, the folder fallback,
/// the http/https allow-list and how each outcome maps onto <see cref="OperationResult"/>. Nothing is launched.
/// </summary>
public sealed class ShellServiceTests
{
    [Fact]
    public void An_existing_file_is_opened_in_explorer_with_the_select_switch()
    {
        using var temp = new TempDirectory();
        var file = temp.Combine("app.dll");
        File.WriteAllText(file, "x");
        var (service, launcher) = Create();

        var result = service.OpenContainingFolder(file);

        result.Success.Should().BeTrue();
        var start = launcher.Single();
        start.FileName.Should().Be("explorer.exe");
        start.Arguments.Should().Be($"/select,\"{file}\"");
        start.UseShellExecute.Should().BeTrue();
    }

    [Fact]
    public void An_existing_folder_is_opened_in_explorer_without_the_select_switch()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("bin");
        Directory.CreateDirectory(folder);
        var (service, launcher) = Create();

        var result = service.OpenContainingFolder(folder);

        result.Success.Should().BeTrue();
        var start = launcher.Single();
        start.FileName.Should().Be("explorer.exe");
        start.Arguments.Should().Be($"\"{folder}\"");
    }

    [Fact]
    public void A_missing_path_falls_back_to_the_parent_folder_that_exists()
    {
        using var temp = new TempDirectory();
        var missing = temp.Combine("gone.dll");
        var (service, launcher) = Create();

        var result = service.OpenContainingFolder(missing);

        result.Success.Should().BeTrue();
        launcher.Single().Arguments.Should().Be($"\"{temp.Path}\"");
    }

    [Fact]
    public void A_path_with_no_existing_folder_fails_without_launching_anything()
    {
        using var temp = new TempDirectory();
        var deep = Path.Combine(temp.Path, "missing", "deeper", "gone.dll");
        var (service, launcher) = Create();

        var result = service.OpenContainingFolder(deep);

        result.Success.Should().BeFalse();
        result.Error.Should().Be($"Folder not found: {deep}");
        launcher.Launches.Should().BeEmpty();
    }

    [Fact]
    public void An_existing_file_is_opened_with_its_associated_application()
    {
        using var temp = new TempDirectory();
        var file = temp.Combine("report.pdf");
        File.WriteAllText(file, "x");
        var (service, launcher) = Create();

        var result = service.OpenFile(file);

        result.Success.Should().BeTrue();
        launcher.Single().FileName.Should().Be(file);
        launcher.Single().UseShellExecute.Should().BeTrue();
    }

    [Fact]
    public void A_missing_file_fails_without_launching_anything()
    {
        using var temp = new TempDirectory();
        var missing = temp.Combine("gone.dll");
        var (service, launcher) = Create();

        var result = service.OpenFile(missing);

        result.Success.Should().BeFalse();
        result.Error.Should().Be($"File not found: {missing}");
        launcher.Launches.Should().BeEmpty();
    }

    [Theory]
    [InlineData("https://test.example.com/releases/latest")]
    [InlineData("http://test.example.com/releases/latest")]
    public void A_web_link_is_opened_as_the_parsed_absolute_uri(string url)
    {
        var (service, launcher) = Create();

        var result = service.OpenUrl(url);

        result.Success.Should().BeTrue();
        launcher.Single().FileName.Should().Be(new Uri(url).AbsoluteUri);
        launcher.Single().UseShellExecute.Should().BeTrue();
    }

    [Theory]
    [InlineData("file:///C:/test/root/app/bin")]
    [InlineData("mailto:someone@test.example.com")]
    public void A_non_web_link_is_refused_and_never_launched(string url)
    {
        var (service, launcher, logger) = CreateWithLogger();

        var result = service.OpenUrl(url);

        result.Success.Should().BeFalse();
        result.Error.Should().Be("Only http and https links can be opened.");
        launcher.Launches.Should().BeEmpty();
        logger.Messages.Should().Contain($"Refused to open a non-web link: {url}");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void A_blank_link_fails_without_launching_anything(string? url)
    {
        var (service, launcher) = Create();

        var result = service.OpenUrl(url!);

        result.Success.Should().BeFalse();
        result.Error.Should().Be("No link was given.");
        launcher.Launches.Should().BeEmpty();
    }

    [Fact]
    public void Surrounding_whitespace_is_trimmed_before_a_link_is_parsed()
    {
        var (service, launcher) = Create();

        service.OpenUrl("  https://test.example.com/releases/latest  ");

        launcher.Single().FileName.Should().Be("https://test.example.com/releases/latest");
    }

    [Fact]
    public void A_launcher_failure_becomes_the_reported_reason_and_stays_in_the_log()
    {
        using var temp = new TempDirectory();
        var file = temp.Combine("report.pdf");
        File.WriteAllText(file, "x");
        var (service, launcher, logger) = CreateWithLogger();
        launcher.ThrowOnLaunch = new System.ComponentModel.Win32Exception(1223, "no application is associated");

        var result = service.OpenFile(file);

        result.Success.Should().BeFalse();
        result.Error.Should().Be("no application is associated");
        launcher.Launches.Should().HaveCount(1);
        logger.Messages.Should().Contain($"Could not open file {file}");
    }

    [Fact]
    public void A_link_the_launcher_cannot_open_becomes_the_reported_reason()
    {
        var (service, launcher) = Create();
        launcher.ThrowOnLaunch = new System.ComponentModel.Win32Exception(2, "no browser is registered");

        var result = service.OpenUrl("https://test.example.com/releases/latest");

        result.Success.Should().BeFalse();
        result.Error.Should().Be("no browser is registered");
        launcher.Launches.Should().HaveCount(1);
    }

    /// <summary>
    /// The case the old type-filtered catch let escape to the caller: a type outside
    /// InvalidOperationException / Win32Exception / IOException still has to end as a reported reason now that
    /// no view model catches around the shell any more.
    /// </summary>
    [Fact]
    public void An_exception_outside_the_old_type_filter_still_becomes_a_reported_reason()
    {
        var (service, launcher, logger) = CreateWithLogger();
        launcher.ThrowOnLaunch = new NotSupportedException("shell execute is unavailable");

        var result = service.OpenUrl("https://test.example.com/releases/latest");

        result.Success.Should().BeFalse();
        result.Error.Should().Be("shell execute is unavailable");
        logger.Messages.Should().Contain("Could not open link https://test.example.com/releases/latest");
    }

    [Fact]
    public void A_folder_open_failing_outside_the_old_type_filter_becomes_a_reported_reason()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("bin");
        Directory.CreateDirectory(folder);
        var (service, launcher) = Create();
        launcher.ThrowOnLaunch = new InvalidOperationException("explorer is not available");

        var result = service.OpenContainingFolder(folder);

        result.Success.Should().BeFalse();
        result.Error.Should().Be("explorer is not available");
    }

    private static (ShellService Service, FakeShellProcessLauncher Launcher) Create()
    {
        var launcher = new FakeShellProcessLauncher();
        return (new ShellService(NullLogger<ShellService>.Instance, launcher), launcher);
    }

    private static (ShellService Service, FakeShellProcessLauncher Launcher, ListLogger<ShellService> Logger) CreateWithLogger()
    {
        var launcher = new FakeShellProcessLauncher();
        var logger = new ListLogger<ShellService>();
        return (new ShellService(logger, launcher), launcher, logger);
    }

    /// <summary>Records every start request and can be told to fail the launch.</summary>
    private sealed class FakeShellProcessLauncher : IShellProcessLauncher
    {
        public List<ProcessStartInfo> Launches { get; } = [];

        public Exception? ThrowOnLaunch { get; set; }

        public void Launch(ProcessStartInfo startInfo)
        {
            Launches.Add(startInfo);
            if (ThrowOnLaunch is not null)
            {
                throw ThrowOnLaunch;
            }
        }

        public ProcessStartInfo Single() => Launches.Single();
    }
}
