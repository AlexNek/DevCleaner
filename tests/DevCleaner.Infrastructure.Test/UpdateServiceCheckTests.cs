using DevCleaner.Domain;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevCleaner.Infrastructure.Test;

public sealed class UpdateServiceCheckTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_or_blank_url_reports_an_error_without_calling_the_feed(string url)
    {
        var service = CreateService(url);
        UpdateCheckCompletedEventArgs? received = null;
        service.UpdateCheckCompleted += (_, args) => received = args;

        service.CheckForUpdates(reportErrors: true);

        service.LastCheck.Should().NotBeNull();
        service.LastCheck!.IsUpdateAvailable.Should().BeFalse();
        service.LastCheck.ErrorMessage.Should().Be("No update feed URL is configured.");
        received.Should().NotBeNull();
        received!.IsError.Should().BeTrue();
        received.ReportErrors.Should().BeTrue();
        received.Result.Should().BeSameAs(service.LastCheck);
    }

    [Fact]
    public void Empty_url_result_is_reported_as_a_silent_error()
    {
        var service = CreateService("");
        var count = 0;
        service.UpdateCheckCompleted += (_, args) =>
        {
            count++;
            args.ReportErrors.Should().BeFalse();
            args.IsError.Should().BeTrue();
        };

        service.CheckForUpdates();

        count.Should().Be(1);
    }

    [Fact]
    public void InstallUpdate_without_a_completed_check_does_nothing()
    {
        var service = CreateService("");
        var notifications = 0;
        service.InstallProgressChanged += (_, _) => notifications++;

        service.InstallUpdate();

        notifications.Should().Be(0);
    }

    [Fact]
    public void Installed_version_prefers_informational_version_over_gitversion()
    {
        UpdateService.InstalledVersionFrom("1.2.3+abc", "4.5.6").Should().Be(new Version(1, 2, 3));
        UpdateService.InstalledVersionFrom("not a version", "4.5.6").Should().Be(new Version(4, 5, 6));
        UpdateService.InstalledVersionFrom(null, null).Should().BeNull();
    }

    private static UpdateService CreateService(string url)
    {
        return new UpdateService(NullLogger<UpdateService>.Instance, url, new FakeApplicationLifetime());
    }
}
