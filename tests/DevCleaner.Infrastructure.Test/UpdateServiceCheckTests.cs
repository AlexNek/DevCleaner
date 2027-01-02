using AutoUpdaterDotNET;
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
        UpdateFeedParser.InstalledVersionFrom("1.2.3+abc", "4.5.6").Should().Be(new Version(1, 2, 3));
        UpdateFeedParser.InstalledVersionFrom("not a version", "4.5.6").Should().Be(new Version(4, 5, 6));
        UpdateFeedParser.InstalledVersionFrom(null, null).Should().BeNull();
    }

    [Fact]
    public void Check_starts_the_gateway_with_the_configured_feed_and_the_installed_version()
    {
        var gateway = new FakeAutoUpdaterGateway();
        var service = CreateService(gateway);

        service.CheckForUpdates(reportErrors: true);

        gateway.StartedUrls.Should().Equal("https://test.example.com/releases/latest");
        gateway.ReportedErrorFlags.Should().Equal(true);
        gateway.InstalledVersions.Should().HaveCount(1);
        gateway.InstalledVersions[0].Should().NotBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_start_that_throws_ends_the_check_in_a_reported_error(bool reportErrors)
    {
        var gateway = new FakeAutoUpdaterGateway { StartException = new InvalidOperationException("feed unreachable") };
        var service = CreateService(gateway);
        var events = new List<UpdateCheckCompletedEventArgs>();
        service.UpdateCheckCompleted += (_, args) => events.Add(args);

        service.CheckForUpdates(reportErrors);

        service.LastCheck.Should().NotBeNull();
        service.LastCheck!.ErrorMessage.Should().Be("feed unreachable");
        service.LastCheck.IsUpdateAvailable.Should().BeFalse();
        events.Should().HaveCount(1);
        events[0].IsError.Should().BeTrue();
        events[0].ReportErrors.Should().Be(reportErrors);
        events[0].Result.Should().BeSameAs(service.LastCheck);
    }

    [Fact]
    public void Check_completion_callback_reports_the_update_the_feed_selected()
    {
        var gateway = new FakeAutoUpdaterGateway();
        var service = CreateService(gateway);
        UpdateCheckCompletedEventArgs? received = null;
        service.UpdateCheckCompleted += (_, args) => received = args;

        gateway.RaiseCheckForUpdate(new UpdateInfoEventArgs
        {
            IsUpdateAvailable = true,
            CurrentVersion = "9.9.9",
            DownloadURL = "https://test.example.com/fictional-installer.exe",
            ChangelogURL = "https://test.example.com/releases/tag/v9.9.9"
        });

        service.LastCheck.Should().NotBeNull();
        service.LastCheck!.IsUpdateAvailable.Should().BeTrue();
        service.LastCheck.Version.Should().Be(new Version(9, 9, 9));
        service.LastCheck.DownloadUrl.Should().Be("https://test.example.com/fictional-installer.exe");
        received.Should().NotBeNull();
        received!.IsError.Should().BeFalse();
        received.Result.Should().BeSameAs(service.LastCheck);
    }

    [Fact]
    public void Feed_without_an_update_clears_the_previous_result()
    {
        var gateway = new FakeAutoUpdaterGateway();
        var service = CreateService(gateway);
        gateway.RaiseCheckForUpdate(new UpdateInfoEventArgs
        {
            IsUpdateAvailable = true,
            CurrentVersion = "9.9.9",
            DownloadURL = "https://test.example.com/fictional-installer.exe"
        });

        gateway.RaiseCheckForUpdate(new UpdateInfoEventArgs { IsUpdateAvailable = false });

        service.LastCheck!.IsUpdateAvailable.Should().BeFalse();
        service.LastCheck.DownloadUrl.Should().BeNull();
    }

    private static UpdateService CreateService(string url)
    {
        return new UpdateService(NullLogger<UpdateService>.Instance, url, new FakeApplicationLifetime());
    }

    private static UpdateService CreateService(FakeAutoUpdaterGateway gateway)
    {
        return new UpdateService(
            NullLogger<UpdateService>.Instance,
            " https://test.example.com/releases/latest ",
            new FakeApplicationLifetime(),
            gateway);
    }
}
