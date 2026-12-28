using DevCleaner.Application;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class ScanWarningsViewModelTests
{
    [Fact]
    public void Populate_copies_root_warnings_and_skips_messages_already_shown_as_root_warnings()
    {
        var vm = new ScanWarningsViewModel();
        var rootWarning = new RootWarning(@"C:\test\root", "Root 'C:\\test\\root' is an entire drive.");
        var result = new ScanResult
        {
            RootWarnings = [rootWarning],
            Warnings = ["Root 'C:\\test\\root' is an entire drive.", "General warning.", "root 'C:\\test\\root' is an entire drive."],
        };

        vm.Populate(result);

        vm.RootWarnings.Should().ContainSingle().Which.Should().BeSameAs(rootWarning);
        vm.ScanWarnings.Should().Equal("General warning.", "root 'C:\\test\\root' is an entire drive.");
    }

    [Fact]
    public void Populate_replaces_previous_content_and_Clear_empties_both_lists()
    {
        var vm = new ScanWarningsViewModel();
        vm.Populate(new ScanResult
        {
            RootWarnings = [new RootWarning(@"C:\test\root", "Broad root.")],
            Warnings = ["Broad root.", "General warning."],
        });

        vm.Populate(new ScanResult { Warnings = ["Only general."] });

        vm.RootWarnings.Should().BeEmpty();
        vm.ScanWarnings.Should().Equal("Only general.");

        vm.Clear();

        vm.RootWarnings.Should().BeEmpty();
        vm.ScanWarnings.Should().BeEmpty();
    }
}
