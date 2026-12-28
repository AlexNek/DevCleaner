using DevCleaner.Application;
using DevCleaner.Domain;
using DevCleaner.UI.Test.Fakes;
using DevCleaner.UI.ViewModels;
using FluentAssertions;
using Xunit;

namespace DevCleaner.UI.Test;

public sealed class InvestigationViewModelTests
{
    [Fact]
    public void Constructor_builds_details_and_read_only_summary()
    {
        var lastWrite = new DateTime(2026, 1, 10, 8, 30, 0, DateTimeKind.Utc);
        var finding = Finding() with
        {
            ProjectPath = @"C:\test\root\app",
            MarkerMatched = "*.csproj",
            IsConfirmed = true,
            SizeBytes = 2048,
            FileCount = 3,
            LastWriteUtc = lastWrite,
            Warnings = ["Build outputs may be regenerated."],
        };
        var harness = new Harness();

        var vm = harness.Create(finding);

        vm.Details.Finding.Should().BeSameAs(finding);
        vm.Details.TemplateDescription.Should().Be("Build outputs.");
        vm.Details.Consequence.Should().Be("Requires rebuild.");
        vm.Details.RuleWarning.Should().Be("Build outputs may be regenerated.");
        vm.Details.ConfirmationExplanation.Should().Be("Confirmed by project marker '*.csproj'.");
        vm.FolderPath.Should().Be(@"C:\test\root\app\bin");
        vm.RootPath.Should().Be(@"C:\test\root");
        vm.TemplateName.Should().Be(".NET / C#");
        vm.ProjectText.Should().Be(@"C:\test\root\app");
        vm.HasProject.Should().BeTrue();
        vm.ParentText.Should().BeEmpty();
        vm.HasParent.Should().BeFalse();
        vm.SizeText.Should().Be("2.0 KB");
        vm.FileCountText.Should().Be("3");
        vm.AgeText.Should().Be(DisplayFormat.Age(lastWrite, DateTime.UtcNow));
        vm.LastWriteText.Should().Be(DisplayFormat.LocalTime(lastWrite));
        vm.DecisionText.Should().Be("Recycle Bin");
        vm.SuggestedText.Should().Be("Recycle Bin");
        vm.StatusText.Should().Be("Discovered");
        vm.VerdictText.Should().Be("Suggested: Recycle Bin");
        vm.RuleText.Should().Be(
            "Rule: .NET / C# — Confirmed by project marker '*.csproj'.");
        vm.EvidenceText.Should().BeEmpty();
        vm.HasEvidence.Should().BeFalse();
        vm.VerificationText.Should().Be("Verified: no protected content · no reparse points · size fully measured.");
        vm.HasVerification.Should().BeTrue();
        vm.TemplateDescriptionText.Should().Be("Build outputs.");
        vm.HasTemplateDescription.Should().BeTrue();
        vm.ConsequenceText.Should().Be("Requires rebuild.");
        vm.HasConsequence.Should().BeTrue();
        vm.RuleWarningText.Should().Be("Build outputs may be regenerated.");
        vm.HasRuleWarning.Should().BeTrue();
        vm.ConfirmationText.Should().Be(vm.Details.ConfirmationExplanation);
        vm.StatsText.Should().Be($"2.0 KB · 3 files · {vm.AgeText} old · last write {vm.LastWriteText}");
        vm.Warnings.Should().Equal("Build outputs may be regenerated.");
        vm.HasWarnings.Should().BeTrue();
        vm.Entries.Should().BeEmpty();
        vm.LargestFiles.Should().BeEmpty();
        vm.CurrentPath.Should().Be(@"C:\test\root\app\bin");
        vm.EntriesStatus.Should().BeEmpty();
        vm.LargestStatus.Should().Be("Largest files not loaded yet.");
        vm.IsLoadingContents.Should().BeFalse();
        vm.IsLoadingLargest.Should().BeFalse();
        vm.CanGoUp.Should().BeFalse();
    }

    [Fact]
    public void Unconfirmed_finding_without_rule_context_hides_missing_details()
    {
        var finding = Finding() with
        {
            TemplateId = "missing-template",
            TemplateName = "Missing template",
            IsConfirmed = false,
            MarkerMatched = null,
            ProjectPath = null,
            ParentCandidatePath = null,
            SizeBytes = null,
            FileCount = null,
            LastWriteUtc = null,
            SizeIsIncomplete = true,
            Decision = CleanupDecision.Keep,
            SuggestedDecision = CleanupDecision.Keep,
            Warnings = [],
        };
        var harness = new Harness();

        var vm = harness.Create(finding);

        vm.Details.TemplateDescription.Should().BeEmpty();
        vm.TemplateDescriptionText.Should().BeEmpty();
        vm.HasTemplateDescription.Should().BeFalse();
        vm.ConsequenceText.Should().BeEmpty();
        vm.HasConsequence.Should().BeFalse();
        vm.RuleWarningText.Should().BeEmpty();
        vm.HasRuleWarning.Should().BeFalse();
        vm.ProjectText.Should().BeEmpty();
        vm.HasProject.Should().BeFalse();
        vm.ParentText.Should().BeEmpty();
        vm.HasParent.Should().BeFalse();
        vm.VerdictText.Should().Be("Suggested: Keep");
        vm.RuleText.Should().Be("Rule: Missing template");
        vm.EvidenceText.Should().BeEmpty();
        vm.HasEvidence.Should().BeFalse();
        vm.VerificationText.Should().Be("Verified: no protected content · no reparse points.");
        vm.HasVerification.Should().BeTrue();
        vm.SizeText.Should().Be("— (lower bound)");
        vm.FileCountText.Should().Be("—");
        vm.AgeText.Should().Be("—");
        vm.LastWriteText.Should().Be("—");
        vm.StatsText.Should().Be("— (lower bound)");
        vm.DecisionText.Should().Be("Keep");
        vm.SuggestedText.Should().Be("Keep");
        vm.StatusText.Should().Be("Discovered");
        vm.Warnings.Should().BeEmpty();
        vm.HasWarnings.Should().BeFalse();
        vm.ConfirmationText.Should().BeEmpty();
    }

    [Fact]
    public void Self_confirming_finding_reports_self_confirming_rule()
    {
        var harness = new Harness();

        var vm = harness.Create(Finding() with { IsConfirmed = true, MarkerMatched = null });

        vm.ConfirmationText.Should().Be("No project marker required.");
        vm.RuleText.Should().Be("Rule: .NET / C# — No project marker required.");
    }

    [Fact]
    public void Empty_folder_hides_the_removal_consequence()
    {
        var harness = new Harness();

        var empty = harness.Create(Finding() with { FileCount = 0, SizeBytes = 0 });
        empty.ConsequenceText.Should().Be("Requires rebuild.");
        empty.HasConsequence.Should().BeFalse();

        var withFiles = harness.Create(Finding() with { FileCount = 2 });
        withFiles.HasConsequence.Should().BeTrue();
    }

    [Fact]
    public void Verification_line_lists_only_the_checks_that_passed()
    {
        var harness = new Harness();

        var blocked = harness.Create(Finding() with { ContainsProtectedContent = true, SizeBytes = 2048 });
        blocked.VerificationText.Should().Be("Verified: no reparse points · size fully measured.");
        blocked.HasVerification.Should().BeTrue();

        var pending = harness.Create(Finding() with { IsFullyAnalyzed = false });
        pending.VerificationText.Should().BeEmpty();
        pending.HasVerification.Should().BeFalse();
    }

    [Fact]
    public void Verdict_shows_the_current_decision_when_it_differs_from_the_suggestion()
    {
        var harness = new Harness();

        var vm = harness.Create(Finding() with
        {
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = CleanupDecision.Keep,
        });

        vm.VerdictText.Should().Be("Suggested: Recycle Bin · Current decision: Keep");
    }

    [Fact]
    public void Evidence_required_template_shows_the_positive_evidence_sentence()
    {
        var harness = new Harness();
        harness.Rules.BuiltInTemplates.Add(new CleanupTemplate
        {
            Id = "generic-output",
            Name = "Generic output folders",
            Description = "Generic output.",
            Consequence = "May remove release archives.",
            CandidateDirectoryNames = ["dist"],
            MarkerPatterns = ["package.json"],
            RequiresOutputEvidence = true,
            IsBuiltIn = true,
        });
        var finding = Finding() with
        {
            Path = @"C:\test\root\app\dist",
            TemplateId = "generic-output",
            TemplateName = "Generic output folders",
            ProjectPath = @"C:\test\root\app",
            MarkerMatched = "package.json",
            IsConfirmed = true,
            OutputEvidence = new OutputEvidence { GeneratedFileCount = 46, GeneratedSample = "chunk-3VXGUNJR.js" },
        };

        var vm = harness.Create(finding);

        vm.RuleText.Should().Be(
            "Rule: Generic output folders — Confirmed by project marker 'package.json'.");
        vm.EvidenceText.Should().Be("Build output found: 46 generated files, for example 'chunk-3VXGUNJR.js'.");
        vm.HasEvidence.Should().BeTrue();
    }

    [Fact]
    public void Folder_and_largest_file_rows_format_kinds_sizes_and_ages()
    {
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var folder = new FolderEntryViewModel(
            new FolderContentEntry
            {
                Path = @"C:\test\root\app\bin\sub",
                Name = "sub",
                IsDirectory = true,
                SizeBytes = 10,
                FileCount = 2,
                LastWriteUtc = now.AddDays(-5),
                IsSizeIncomplete = true,
            },
            now);
        folder.Name.Should().Be("sub");
        folder.Path.Should().Be(@"C:\test\root\app\bin\sub");
        folder.IsDirectory.Should().BeTrue();
        folder.IsReparsePoint.Should().BeFalse();
        folder.KindText.Should().Be("Folder");
        folder.SizeText.Should().Be("10 B (lower bound)");
        folder.FileCountText.Should().Be("2");
        folder.AgeText.Should().Be("5 days");
        folder.LastWriteText.Should().Be(DisplayFormat.LocalTime(now.AddDays(-5)));

        var reparse = new FolderEntryViewModel(
            new FolderContentEntry
            {
                Path = @"C:\test\root\app\bin\link",
                Name = "link",
                IsDirectory = true,
                IsReparsePoint = true,
                SizeBytes = 999,
                FileCount = 3,
                LastWriteUtc = null,
            },
            now);
        reparse.KindText.Should().Be("Folder (reparse point)");
        reparse.SizeText.Should().Be("—");
        reparse.FileCountText.Should().Be("3");
        reparse.AgeText.Should().Be("—");
        reparse.LastWriteText.Should().Be("—");

        var file = new FolderEntryViewModel(
            new FolderContentEntry
            {
                Path = @"C:\test\root\app\bin\app.dll",
                Name = "app.dll",
                SizeBytes = 1024,
                LastWriteUtc = now.AddDays(-90),
            },
            now);
        file.KindText.Should().Be("File");
        file.SizeText.Should().Be("1.0 KB");
        file.FileCountText.Should().Be("—");
        file.AgeText.Should().Be("3 months");

        var lastWrite = now.AddDays(-2);
        var largest = new LargestFileViewModel(
            new FileEntryInfo(@"C:\test\root\app\bin\app.dll", "app.dll", 2048, lastWrite),
            now);
        largest.Name.Should().Be("app.dll");
        largest.Path.Should().Be(@"C:\test\root\app\bin\app.dll");
        largest.SizeText.Should().Be("2.0 KB");
        largest.AgeText.Should().Be("2 days");
        largest.LastWriteText.Should().Be(DisplayFormat.LocalTime(lastWrite));
    }

    [Fact]
    public async Task InitializeAsync_loads_immediate_entries_with_reparse_points_and_sizes()
    {
        var harness = new Harness();
        BuildBinTree(harness);
        var vm = harness.Create(Finding());

        await vm.InitializeAsync();

        vm.CurrentPath.Should().Be(@"C:\test\root\app\bin");
        vm.EntriesStatus.Should().Be("4 entries.");
        vm.IsLoadingContents.Should().BeFalse();
        vm.CanGoUp.Should().BeFalse();
        vm.Entries.Select(entry => entry.Name).Should().Equal("link", "sub", "app.dll", "app.pdb");
        vm.Entries[0].KindText.Should().Be("Folder (reparse point)");
        vm.Entries[0].IsReparsePoint.Should().BeTrue();
        vm.Entries[0].SizeText.Should().Be("—");
        vm.Entries[1].KindText.Should().Be("Folder");
        vm.Entries[1].SizeText.Should().Be("10 B");
        vm.Entries[1].FileCountText.Should().Be("1");
        vm.Entries[1].AgeText.Should().NotBe("—");
        vm.Entries[2].KindText.Should().Be("File");
        vm.Entries[2].SizeText.Should().Be("1.0 KB");
        vm.Entries[2].FileCountText.Should().Be("—");
        vm.Entries[3].SizeText.Should().Be("512 B");
    }

    [Fact]
    public async Task OpenEntry_opens_files_in_the_shell_and_never_follows_reparse_points()
    {
        var harness = new Harness();
        BuildBinTree(harness);
        var vm = harness.Create(Finding());
        await vm.InitializeAsync();
        var link = vm.Entries[0];
        var sub = vm.Entries[1];
        var file = vm.Entries[2];

        await vm.OpenEntryCommand.ExecuteAsync(file);
        harness.Shell.OpenedFiles.Should().Equal(@"C:\test\root\app\bin\app.dll");
        vm.CurrentPath.Should().Be(@"C:\test\root\app\bin");

        await vm.OpenEntryCommand.ExecuteAsync(link);
        vm.EntriesStatus.Should().Be("'link' is a reparse point and is never followed.");
        vm.CurrentPath.Should().Be(@"C:\test\root\app\bin");

        await vm.OpenEntryCommand.ExecuteAsync(null);
        vm.EntriesStatus.Should().Be("'link' is a reparse point and is never followed.");
        vm.Entries.Should().HaveCount(4);

        await vm.OpenEntryCommand.ExecuteAsync(sub);
        vm.CurrentPath.Should().Be(@"C:\test\root\app\bin\sub");
        vm.EntriesStatus.Should().Be("1 entries.");
        vm.Entries.Select(entry => entry.Name).Should().Equal("x.txt");
        vm.CanGoUp.Should().BeTrue();

        await vm.GoUpCommand.ExecuteAsync(null);
        vm.CurrentPath.Should().Be(@"C:\test\root\app\bin");
        vm.Entries.Should().HaveCount(4);
        vm.CanGoUp.Should().BeFalse();
    }

    [Fact]
    public async Task Refresh_reloads_the_current_folder_and_resets_a_path_outside_the_finding()
    {
        var harness = new Harness();
        BuildBinTree(harness);
        var vm = harness.Create(Finding());
        await vm.InitializeAsync();
        await vm.OpenEntryCommand.ExecuteAsync(vm.Entries[1]);
        harness.FileSystem.AddFile(@"C:\test\root\app\bin\sub\y.txt", 5);

        await vm.RefreshCommand.ExecuteAsync(null);
        vm.Entries.Select(entry => entry.Name).Should().Equal("x.txt", "y.txt");
        vm.EntriesStatus.Should().Be("2 entries.");

        vm.CurrentPath = @"C:\test\elsewhere";
        await vm.RefreshCommand.ExecuteAsync(null);
        vm.CurrentPath.Should().Be(@"C:\test\root\app\bin");
        vm.Entries.Should().HaveCount(4);
    }

    [Fact]
    public async Task GoUp_is_ignored_at_the_finding_root_and_reports_unreadable_parents()
    {
        var harness = new Harness();
        BuildBinTree(harness);
        var vm = harness.Create(Finding());
        await vm.InitializeAsync();

        await vm.GoUpCommand.ExecuteAsync(null);
        vm.CurrentPath.Should().Be(@"C:\test\root\app\bin");
        vm.Entries.Should().HaveCount(4);

        vm.CurrentPath = @"C:\test\root\app\bin\ghost\deep";
        vm.CanGoUp.Should().BeTrue();

        await vm.GoUpCommand.ExecuteAsync(null);

        vm.CurrentPath.Should().Be(@"C:\test\root\app\bin\ghost");
        vm.Entries.Should().BeEmpty();
        vm.EntriesStatus.Should().Be("Cannot read folder: Directory not found.");
    }

    [Fact]
    public async Task LoadContents_reports_access_errors_and_exceptions()
    {
        var harness = new Harness();
        harness.FileSystem.AddDirectory(@"C:\test\root\app\bin");
        harness.FileSystem.SetReadError(@"C:\test\root\app\bin", "Access denied.");
        var vm = harness.Create(Finding());

        await vm.InitializeAsync();

        vm.CurrentPath.Should().Be(@"C:\test\root\app\bin");
        vm.Entries.Should().BeEmpty();
        vm.EntriesStatus.Should().Be("Cannot read folder: Access denied.");
        vm.IsLoadingContents.Should().BeFalse();

        var throwing = new InvestigationViewModel(
            Finding(),
            new InvestigateHandler(new ThrowingFileSystem(), new FakeShellService(), new InMemoryRuleStore()));
        await throwing.InitializeAsync();

        throwing.Entries.Should().BeEmpty();
        throwing.EntriesStatus.Should().Be("Cannot read folder: list failed");
        throwing.IsLoadingContents.Should().BeFalse();
    }

    [Fact]
    public async Task LoadLargestFiles_populates_sorted_rows_and_reports_empty_and_errors()
    {
        var harness = new Harness();
        BuildBinTree(harness);
        var vm = harness.Create(Finding());

        await vm.LoadLargestFilesCommand.ExecuteAsync(null);

        vm.LargestStatus.Should().Be("3 largest files.");
        vm.LargestFiles.Select(file => file.Name).Should().Equal("app.dll", "app.pdb", "x.txt");
        vm.LargestFiles.Select(file => file.SizeText).Should().Equal("1.0 KB", "512 B", "10 B");
        vm.LargestFiles[0].Path.Should().Be(@"C:\test\root\app\bin\app.dll");
        vm.IsLoadingLargest.Should().BeFalse();

        var empty = harness.Create(Finding() with { Path = @"C:\test\root\empty\bin" });
        await empty.LoadLargestFilesCommand.ExecuteAsync(null);
        empty.LargestFiles.Should().BeEmpty();
        empty.LargestStatus.Should().Be("No files found beneath this folder.");

        var throwing = new InvestigationViewModel(
            Finding(),
            new InvestigateHandler(new ThrowingFileSystem(), new FakeShellService(), new InMemoryRuleStore()));
        await throwing.LoadLargestFilesCommand.ExecuteAsync(null);
        throwing.LargestFiles.Should().BeEmpty();
        throwing.LargestStatus.Should().Be("Could not scan files: largest failed");
        throwing.IsLoadingLargest.Should().BeFalse();
    }

    [Fact]
    public async Task OpenFileAt_and_OpenContainingFolder_handle_blank_inputs_and_shell_failures()
    {
        var harness = new Harness();
        harness.FileSystem.AddDirectory(@"C:\test\root\app\bin");
        var vm = harness.Create(Finding());

        vm.OpenFileAtCommand.Execute(null);
        vm.OpenFileAtCommand.Execute("   ");
        harness.Shell.OpenedFiles.Should().BeEmpty();

        vm.OpenFileAtCommand.Execute(@"C:\test\root\app\bin\app.dll");
        harness.Shell.OpenedFiles.Should().Equal(@"C:\test\root\app\bin\app.dll");

        vm.OpenContainingFolderCommand.Execute(null);
        harness.Shell.OpenedContainers.Should().Equal(@"C:\test\root\app\bin");

        vm.OpenContainingFolderCommand.Execute(@"C:\test\root\app\bin\app.dll");
        harness.Shell.OpenedContainers.Should().Equal(@"C:\test\root\app\bin", @"C:\test\root\app\bin\app.dll");

        harness.Shell.FailureMessage = "boom";
        vm.OpenFileAtCommand.Execute(@"C:\test\root\app\bin\app.dll");
        vm.EntriesStatus.Should().Be("Could not open file: boom");

        vm.OpenContainingFolderCommand.Execute(null);
        vm.EntriesStatus.Should().Be("Could not open folder: boom");
    }

    [Fact]
    public void Exclude_command_marks_the_finding_and_closes_the_window()
    {
        var harness = new Harness();
        var applied = new List<CleanupDecision>();
        var closed = 0;
        var vm = new InvestigationViewModel(
            Finding(),
            new InvestigateHandler(harness.FileSystem, harness.Shell, harness.Rules),
            (current, decision) =>
            {
                applied.Add(decision);
                return current with { Decision = decision, Status = FindingStatus.Excluded };
            });
        vm.RequestClose += () => closed++;

        vm.ExcludeCommand.Execute(null);

        applied.Should().Equal(CleanupDecision.Exclude);
        closed.Should().Be(1);
        vm.CanAct.Should().BeTrue();
        vm.DecisionText.Should().Be("Exclude");
        vm.StatusText.Should().Be("Excluded");
        vm.VerdictText.Should().Be("Suggested: Recycle Bin · Current decision: Exclude");
        vm.HasActionMessage.Should().BeFalse();
    }

    [Fact]
    public void Exclude_denied_keeps_the_window_open_with_a_message()
    {
        var harness = new Harness();
        var closed = 0;
        var vm = new InvestigationViewModel(
            Finding(),
            new InvestigateHandler(harness.FileSystem, harness.Shell, harness.Rules),
            (current, _) => current);
        vm.RequestClose += () => closed++;

        vm.ExcludeCommand.Execute(null);

        closed.Should().Be(0);
        vm.DecisionText.Should().Be("Recycle Bin");
        vm.ActionMessage.Should().Be("Exclude was not applied; check the main window status for details.");
        vm.HasActionMessage.Should().BeTrue();
    }

    [Fact]
    public void Window_without_action_callbacks_has_no_actions()
    {
        var harness = new Harness();
        var closed = 0;
        var vm = harness.Create(Finding());
        vm.RequestClose += () => closed++;

        vm.CanAct.Should().BeFalse();
        vm.ExcludeCommand.Execute(null);

        closed.Should().Be(0);
        vm.DecisionText.Should().Be("Recycle Bin");
        vm.StatusText.Should().Be("Discovered");
        vm.HasActionMessage.Should().BeFalse();
    }

    private static Finding Finding()
    {
        return new Finding
        {
            Path = @"C:\test\root\app\bin",
            RootPath = @"C:\test\root",
            TemplateId = "dotnet",
            TemplateName = ".NET / C#",
            IsFullyAnalyzed = true,
            Status = FindingStatus.Discovered,
            SuggestedDecision = CleanupDecision.Recycle,
            Decision = CleanupDecision.Recycle,
        };
    }

    private static void BuildBinTree(Harness harness)
    {
        harness.FileSystem.AddFile(@"C:\test\root\app\bin\app.dll", 1024);
        harness.FileSystem.AddFile(@"C:\test\root\app\bin\app.pdb", 512);
        harness.FileSystem.AddFile(@"C:\test\root\app\bin\sub\x.txt", 10);
        harness.FileSystem.AddReparseDirectory(@"C:\test\root\app\bin\link");
    }

    private sealed class Harness
    {
        public FakeFileSystem FileSystem { get; } = new();

        public FakeShellService Shell { get; } = new();

        public InMemoryRuleStore Rules { get; } = InMemoryRuleStore.WithDotnetAndRules();

        public InvestigationViewModel Create(Finding finding)
        {
            return new InvestigationViewModel(finding, new InvestigateHandler(FileSystem, Shell, Rules));
        }
    }
}
