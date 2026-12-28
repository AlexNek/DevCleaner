using System.ComponentModel;
using DevCleaner.Application;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class CleanupConfirmationViewModelTests
{
    [Fact]
    public void Displays_counts_size_archive_details_warnings_and_nested_note()
    {
        var confirmation = new CleanupConfirmation
        {
            ArchiveCount = 2,
            RecycleCount = 3,
            PermanentDeleteCount = 1,
            CoveredNestedCount = 4,
            TotalSizeBytes = 2_097_152,
            ArchiveDirectory = @"D:\test\archive",
            ArchiveValidationError = "Archive directory is inside scanned root.",
            SpaceNote = "The archive is on a different volume.",
            RequiresPermanentAcknowledgment = true,
            Warnings = ["Build outputs may be regenerated.", "Second warning."],
        };

        var vm = new CleanupConfirmationViewModel(confirmation);

        vm.ArchiveCount.Should().Be(2);
        vm.RecycleCount.Should().Be(3);
        vm.PermanentDeleteCount.Should().Be(1);
        vm.CoveredNestedCount.Should().Be(4);
        vm.TotalSizeText.Should().Be("2.0 MB");
        vm.RecycleBreakdown.Should().Be("3 to the Recycle Bin (recoverable)");
        vm.ArchiveBreakdown.Should().Be("2 moved to the archive directory");
        vm.PermanentBreakdown.Should().Be("1 permanently deleted (not recoverable)");
        vm.CoveredNestedText.Should().Be("4 nested findings are counted in the action of the outer folders that contain them and are handled with those folders, not processed separately.");
        vm.HasCoveredNested.Should().BeTrue();
        vm.HasArchiveActions.Should().BeTrue();
        vm.ArchiveDirectory.Should().Be(@"D:\test\archive");
        vm.ArchiveValidationError.Should().Be("Archive directory is inside scanned root.");
        vm.HasArchiveValidationError.Should().BeTrue();
        vm.SpaceNote.Should().Be("The archive is on a different volume.");
        vm.HasSpaceNote.Should().BeTrue();
        vm.RequiresPermanentAcknowledgment.Should().BeTrue();
        vm.Warnings.Should().Equal("Build outputs may be regenerated.", "Second warning.");
        vm.HasWarnings.Should().BeTrue();
        vm.CanConfirm.Should().BeFalse();
    }

    [Fact]
    public void Single_covered_nested_finding_note_uses_singular_wording()
    {
        var vm = new CleanupConfirmationViewModel(new CleanupConfirmation { RecycleCount = 2, CoveredNestedCount = 1 });

        vm.CoveredNestedText.Should().Be(
            "1 nested finding is counted in the action of the outer folder that contains it and is handled with that folder, not processed separately.");
    }

    [Fact]
    public void Defaults_for_an_empty_confirmation_are_confirmable()
    {
        var vm = new CleanupConfirmationViewModel(new CleanupConfirmation());

        vm.TotalSizeText.Should().Be("0 B");
        vm.RecycleBreakdown.Should().Be("0 to the Recycle Bin (recoverable)");
        vm.ArchiveBreakdown.Should().Be("No archive moves");
        vm.PermanentBreakdown.Should().Be("0 permanently deleted (not recoverable)");
        vm.CoveredNestedText.Should().BeEmpty();
        vm.HasCoveredNested.Should().BeFalse();
        vm.HasArchiveActions.Should().BeFalse();
        vm.ArchiveDirectory.Should().Be("Not configured");
        vm.ArchiveValidationError.Should().BeEmpty();
        vm.HasArchiveValidationError.Should().BeFalse();
        vm.SpaceNote.Should().BeEmpty();
        vm.HasSpaceNote.Should().BeFalse();
        vm.RequiresPermanentAcknowledgment.Should().BeFalse();
        vm.Warnings.Should().BeEmpty();
        vm.HasWarnings.Should().BeFalse();
        vm.CanConfirm.Should().BeTrue();
    }

    [Fact]
    public void CanConfirm_requires_the_permanent_acknowledgment_only_when_required_and_notifies()
    {
        var vm = new CleanupConfirmationViewModel(new CleanupConfirmation
        {
            RecycleCount = 1,
            RequiresPermanentAcknowledgment = true,
        });
        var changed = new List<string?>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        vm.CanConfirm.Should().BeFalse();

        vm.PermanentAcknowledged = true;

        vm.CanConfirm.Should().BeTrue();
        changed.Should().Contain(nameof(CleanupConfirmationViewModel.CanConfirm));
        changed.Should().Contain(nameof(CleanupConfirmationViewModel.PermanentAcknowledged));
    }

    [Fact]
    public void CanConfirm_blocks_archive_validation_errors_even_when_permanent_is_acknowledged()
    {
        var blocked = new CleanupConfirmationViewModel(new CleanupConfirmation
        {
            ArchiveCount = 1,
            ArchiveValidationError = "Archive directory is inside scanned root.",
            RequiresPermanentAcknowledgment = false,
        });
        blocked.PermanentAcknowledged = true;
        blocked.CanConfirm.Should().BeFalse();

        var allowed = new CleanupConfirmationViewModel(new CleanupConfirmation
        {
            ArchiveCount = 1,
            ArchiveDirectory = @"D:\test\archive",
            RequiresPermanentAcknowledgment = false,
        });
        allowed.CanConfirm.Should().BeTrue();
    }
}
