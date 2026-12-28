using System.ComponentModel;
using DevCleaner.Domain;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class FindingRowViewModelTests
{
    [Fact]
    public void Displays_em_dashes_for_missing_fields()
    {
        var row = CreateRow(Finding(@"C:\test\root\bin"));

        row.Path.Should().Be(@"C:\test\root\bin");
        row.RootPath.Should().Be(@"C:\test\root");
        row.ProjectText.Should().Be("—");
        row.TemplateName.Should().Be(".NET / C#");
        row.MatchText.Should().Be("Unconfirmed");
        row.SizeBytes.Should().BeNull();
        row.SizeText.Should().Be("—");
        row.FileCount.Should().BeNull();
        row.FileCountText.Should().Be("—");
        row.LastWriteUtc.Should().BeNull();
        row.WarningsText.Should().BeEmpty();
        row.NotesText.Should().BeEmpty();
        row.DecisionText.Should().Be("Keep");
        row.SuggestedText.Should().Be("Recycle Bin");
        row.StatusText.Should().Be("Discovered");
    }

    [Fact]
    public void Match_text_distinguishes_confirmed_marker_self_confirming_and_unconfirmed()
    {
        CreateRow(Finding(@"C:\test\root\bin") with { IsConfirmed = true, MarkerMatched = "*.csproj" })
            .MatchText.Should().Be("Confirmed (*.csproj)");
        CreateRow(Finding(@"C:\test\root\bin") with { IsConfirmed = true, MarkerMatched = null })
            .MatchText.Should().Be("Self-confirming");
        CreateRow(Finding(@"C:\test\root\bin") with { IsConfirmed = false })
            .MatchText.Should().Be("Unconfirmed");
    }

    [Fact]
    public void Size_text_appends_measuring_and_lower_bound_markers()
    {
        var analyzed = Finding(@"C:\test\root\bin") with { SizeBytes = 2048, IsFullyAnalyzed = true };
        CreateRow(analyzed).SizeText.Should().Be("2.0 KB");

        CreateRow(analyzed with { IsFullyAnalyzed = false }).SizeText.Should().Be("2.0 KB (measuring…)");
        CreateRow(analyzed with { SizeIsIncomplete = true }).SizeText.Should().Be("2.0 KB (lower bound)");
        CreateRow(analyzed with { IsFullyAnalyzed = false, SizeIsIncomplete = true })
            .SizeText.Should().Be("2.0 KB (measuring…) (lower bound)");
    }

    [Fact]
    public void Warnings_and_notes_join_nested_and_failure_information()
    {
        var row = CreateRow(Finding(@"C:\test\root\app\bin") with
        {
            Warnings = ["Warning A", "Warning B"],
            ParentCandidatePath = @"C:\test\root\app",
            FailureReason = "Access denied.",
        });

        row.WarningsText.Should().Be("Warning A | Warning B");
        row.NotesText.Should().Be(@"Nested inside 'C:\test\root\app'. Access denied.");
        CreateRow(Finding(@"C:\test\root\app\bin") with { ParentCandidatePath = @"C:\test\root\app" })
            .NotesText.Should().Be(@"Nested inside 'C:\test\root\app'.");
        CreateRow(Finding(@"C:\test\root\app\bin") with { FailureReason = "Skipped." })
            .NotesText.Should().Be("Skipped.");
    }

    [Fact]
    public void Status_text_includes_failure_reason_only_for_inaccessible_findings()
    {
        CreateRow(Finding(@"C:\test\root\bin") with
        {
            Status = FindingStatus.Inaccessible,
            FailureReason = "Access denied.",
        }).StatusText.Should().Be("Inaccessible (Access denied.)");

        CreateRow(Finding(@"C:\test\root\bin") with
        {
            Status = FindingStatus.Inaccessible,
            FailureReason = null,
        }).StatusText.Should().Be("Inaccessible");

        CreateRow(Finding(@"C:\test\root\bin") with
        {
            Status = FindingStatus.Failed,
            FailureReason = "Boom",
        }).StatusText.Should().Be("Failed");
    }

    [Fact]
    public void Decision_setter_routes_changes_through_callback_only_when_value_differs()
    {
        var calls = new List<CleanupDecision>();
        var senders = new List<FindingRowViewModel>();
        var row = new FindingRowViewModel(
            Finding(@"C:\test\root\bin"),
            _ => false,
            (sender, decision) =>
            {
                senders.Add(sender);
                calls.Add(decision);
                sender.UpdateFinding(sender.Finding with { Decision = decision });
            });

        row.Decision = CleanupDecision.Keep;
        calls.Should().BeEmpty();

        row.Decision = CleanupDecision.Recycle;
        senders.Should().ContainSingle().Which.Should().BeSameAs(row);
        calls.Should().Equal(CleanupDecision.Recycle);
        row.Finding.Decision.Should().Be(CleanupDecision.Recycle);
        row.DecisionText.Should().Be("Recycle Bin");
    }

    [Fact]
    public void UpdateFinding_and_NotifyChanged_refresh_all_bindings()
    {
        var row = CreateRow(Finding(@"C:\test\root\bin"));
        var changed = new List<string?>();
        ((INotifyPropertyChanged)row).PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        var updated = Finding(@"C:\test\root\bin") with { SizeBytes = 1024, Decision = CleanupDecision.Archive };
        row.UpdateFinding(updated);

        row.Finding.Should().BeSameAs(updated);
        row.SizeText.Should().Be("1.0 KB");
        row.DecisionText.Should().Be("Move to Archive");
        changed.Should().Equal(string.Empty);

        changed.Clear();
        row.NotifyChanged();
        changed.Should().Equal(string.Empty);
    }

    private static FindingRowViewModel CreateRow(Finding finding)
    {
        return new FindingRowViewModel(finding, _ => false, (_, _) => { });
    }

    private static Finding Finding(string path)
    {
        return new Finding
        {
            Path = path,
            RootPath = @"C:\test\root",
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
            IsFullyAnalyzed = true,
            Status = FindingStatus.Discovered,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = CleanupDecision.Keep,
        };
    }
}
