using DevCleaner.Application.Test.Fakes;
using DevCleaner.Domain;
using FluentAssertions;
using Xunit;

namespace DevCleaner.Application.Test;

public sealed class ProfileHandlerTests
{
    [Fact]
    public void LoadProfiles_returns_saved_profiles()
    {
        var store = new InMemoryProfileStore();
        store.Profiles.Add(Profile("p1", "First"));
        store.Profiles.Add(Profile("p2", "Second"));

        var loaded = new ProfileHandler(store).LoadProfiles();

        loaded.Select(profile => profile.Id).Should().Equal("p1", "p2");
    }

    [Fact]
    public void CreateProfile_trims_name_generates_identifier_and_uses_safe_defaults()
    {
        var first = ProfileHandler.CreateProfile("  My profile  ");
        var second = ProfileHandler.CreateProfile("My profile");

        first.Name.Should().Be("My profile");
        first.Id.Should().MatchRegex("^[0-9a-f]{32}$");
        second.Id.Should().NotBe(first.Id);
        first.AllowPermanentDeletion.Should().BeFalse();
        first.Roots.Should().BeEmpty();
        first.CustomRuleIds.Should().BeEmpty();
        first.Exclusions.Should().BeEmpty();
        first.ArchiveDirectory.Should().BeNull();
        first.AgeThresholdDays.Should().BeNull();
    }

    [Fact]
    public void CreateProfile_uses_default_name_for_blank_input()
    {
        ProfileHandler.CreateProfile("   ").Name.Should().Be("New profile");
        ProfileHandler.CreateProfile(string.Empty).Name.Should().Be("New profile");
    }

    [Fact]
    public async Task SaveProfile_and_DeleteProfile_delegate_to_the_store()
    {
        var store = new InMemoryProfileStore();
        var handler = new ProfileHandler(store);
        var profile = Profile("p1", "First");

        await handler.SaveProfileAsync(profile);
        store.SaveCalls.Should().Be(1);
        store.Profiles.Should().ContainSingle().Which.Should().Be(profile);

        await handler.DeleteProfileAsync("p1");
        store.Profiles.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteProfile_also_deletes_the_saved_discovery_session()
    {
        var profileStore = new InMemoryProfileStore();
        var sessionStore = new InMemoryScanSessionStore();
        profileStore.SaveProfile(Profile("p1", "First"));
        sessionStore.Save(new ScanSession { ProfileId = "p1" });
        var handler = new ProfileHandler(profileStore, sessionStore);

        await handler.DeleteProfileAsync("p1");

        profileStore.Profiles.Should().BeEmpty();
        sessionStore.Load("p1").Should().BeNull();
        sessionStore.DeletedProfileIds.Should().Equal("p1");
    }

    [Fact]
    public async Task DeleteProfile_also_deletes_the_saved_discovery_index()
    {
        var profileStore = new InMemoryProfileStore();
        var indexStore = new InMemoryScanIndexStore();
        profileStore.SaveProfile(Profile("p1", "First"));
        indexStore.Save("p1", new ScanDirectoryIndex { Signature = "sig" });
        var handler = new ProfileHandler(profileStore, null, indexStore);

        await handler.DeleteProfileAsync("p1");

        profileStore.Profiles.Should().BeEmpty();
        indexStore.Load("p1").Should().BeNull();
        indexStore.DeletedProfileIds.Should().Equal("p1");
    }

    [Fact]
    public void SaveProfile_rejects_null_profile()
    {
        var handler = new ProfileHandler(new InMemoryProfileStore());

        Action act = () => handler.SaveProfileAsync(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    private static Profile Profile(string id, string name)
    {
        return new Profile { Id = id, Name = name };
    }
}

public sealed class RuleAuthoringHandlerTests
{
    private const string BuiltInRejection =
        "Built-in templates cannot be overwritten; duplicate it into a user template first.";

    [Fact]
    public async Task LoadTemplates_returns_built_in_templates_followed_by_user_templates()
    {
        var store = new InMemoryRuleStore();
        store.BuiltInTemplates.Add(Template("dotnet", ".NET / C#", isBuiltIn: true));
        store.UserTemplates.Add(Template("user-1", "My template", isBuiltIn: false));
        var handler = new RuleAuthoringHandler(store);

        var templates = await handler.LoadTemplatesAsync();

        templates.Select(template => template.Id).Should().Equal("dotnet", "user-1");
    }

    [Fact]
    public async Task LoadCustomRules_returns_store_rules()
    {
        var store = new InMemoryRuleStore();
        store.CustomRules.Add(Rule("rule-1", "Rule 1"));
        var handler = new RuleAuthoringHandler(store);

        (await handler.LoadCustomRulesAsync()).Should().ContainSingle().Which.Id.Should().Be("rule-1");
    }

    [Fact]
    public void DuplicateTemplate_creates_editable_user_copy()
    {
        var source = Template("dotnet", ".NET / C#", isBuiltIn: true) with
        {
            Description = "Build outputs.",
            Warning = "Regenerated on build.",
            MarkerPatterns = ["*.csproj"],
        };

        var copy = RuleAuthoringHandler.DuplicateTemplate(source);

        copy.Id.Should().MatchRegex("^user-[0-9a-f]{32}$");
        copy.Name.Should().Be(".NET / C# (copy)");
        copy.IsBuiltIn.Should().BeFalse();
        copy.Description.Should().Be("Build outputs.");
        copy.Warning.Should().Be("Regenerated on build.");
        copy.CandidateDirectoryNames.Should().Equal("bin", "obj");
        copy.MarkerPatterns.Should().Equal("*.csproj");
        source.IsBuiltIn.Should().BeTrue();
        source.Id.Should().Be("dotnet");
        copy.Id.Should().NotBe(source.Id);
    }

    [Fact]
    public async Task SaveTemplate_rejects_built_in_templates_without_saving()
    {
        var store = new InMemoryRuleStore();
        var handler = new RuleAuthoringHandler(store);

        var result = await handler.SaveTemplateAsync(Template("dotnet", ".NET / C#", isBuiltIn: true));

        result.Saved.Should().BeFalse();
        result.Errors.Should().Equal(BuiltInRejection);
        store.SaveUserTemplateCalls.Should().Be(0);
    }

    [Fact]
    public async Task SaveTemplate_reports_validation_errors_without_saving()
    {
        var store = new InMemoryRuleStore();
        var handler = new RuleAuthoringHandler(store);
        var invalid = new CleanupTemplate { Id = "user-1", Name = " ", CandidateDirectoryNames = [] };

        var result = await handler.SaveTemplateAsync(invalid);

        result.Saved.Should().BeFalse();
        result.Errors.Should().Equal(
            "Name is required.",
            "A template needs at least one candidate directory name.");
        store.SaveUserTemplateCalls.Should().Be(0);
    }

    [Fact]
    public async Task SaveTemplate_saves_valid_user_template()
    {
        var store = new InMemoryRuleStore();
        var handler = new RuleAuthoringHandler(store);
        var template = Template("user-1", "My template", isBuiltIn: false);

        var result = await handler.SaveTemplateAsync(template);

        result.Saved.Should().BeTrue();
        result.Errors.Should().BeEmpty();
        store.SaveUserTemplateCalls.Should().Be(1);
        store.UserTemplates.Should().ContainSingle().Which.Should().Be(template);
    }

    [Fact]
    public async Task SaveCustomRule_reports_validation_errors_without_saving()
    {
        var store = new InMemoryRuleStore();
        var handler = new RuleAuthoringHandler(store);
        var invalid = new CustomRule { Id = "rule-1", Name = "My rule" };

        var withNoTarget = await handler.SaveCustomRuleAsync(invalid);
        var withBothTargets = await handler.SaveCustomRuleAsync(invalid with
        {
            DirectoryName = "cache",
            RelativePathPattern = "build/*",
        });
        var withBadSegment = await handler.SaveCustomRuleAsync(invalid with { DirectoryName = "a/b" });

        withNoTarget.Saved.Should().BeFalse();
        withNoTarget.Errors.Should().Equal(
            "A rule must define exactly one of: an exact directory name or a relative-path pattern.");
        withBothTargets.Errors.Should().Equal(
            "A rule must define exactly one of: an exact directory name or a relative-path pattern.");
        withBadSegment.Errors.Should().Equal(
            "Directory name 'a/b' must be a single directory name without path separators.");
        store.SaveCustomRuleCalls.Should().Be(0);
    }

    [Fact]
    public async Task SaveCustomRule_saves_valid_rule()
    {
        var store = new InMemoryRuleStore();
        var handler = new RuleAuthoringHandler(store);
        var rule = Rule("rule-1", "Rule 1");

        var result = await handler.SaveCustomRuleAsync(rule);

        result.Saved.Should().BeTrue();
        result.Errors.Should().BeEmpty();
        store.SaveCustomRuleCalls.Should().Be(1);
        store.CustomRules.Should().ContainSingle().Which.Should().Be(rule);
    }

    [Fact]
    public async Task Delete_methods_delegate_to_the_store()
    {
        var store = new InMemoryRuleStore();
        store.UserTemplates.Add(Template("user-1", "My template", isBuiltIn: false));
        store.CustomRules.Add(Rule("rule-1", "Rule 1"));
        var handler = new RuleAuthoringHandler(store);

        await handler.DeleteUserTemplateAsync("user-1");
        await handler.DeleteCustomRuleAsync("rule-1");

        store.DeletedTemplates.Should().Equal("user-1");
        store.DeletedRules.Should().Equal("rule-1");
        store.UserTemplates.Should().BeEmpty();
        store.CustomRules.Should().BeEmpty();
    }

    private static CleanupTemplate Template(string id, string name, bool isBuiltIn)
    {
        return new CleanupTemplate
        {
            Id = id,
            Name = name,
            CandidateDirectoryNames = ["bin", "obj"],
            IsBuiltIn = isBuiltIn,
        };
    }

    private static CustomRule Rule(string id, string name)
    {
        return new CustomRule
        {
            Id = id,
            Name = name,
            DirectoryName = "cache",
            Scope = TemplateScope.DirectProjectChild,
        };
    }
}

public sealed class SettingsHandlerTests
{
    [Fact]
    public async Task Load_returns_store_settings_and_Save_persists_them()
    {
        var store = new InMemorySettingsStore
        {
            Settings = new UserSettings { AgeThresholdDays = 30, DefaultArchiveDirectory = @"D:\archive" },
        };
        var handler = new SettingsHandler(store);

        var loaded = await handler.LoadAsync();
        loaded.AgeThresholdDays.Should().Be(30);
        loaded.DefaultArchiveDirectory.Should().Be(@"D:\archive");

        var updated = loaded with { HistoryRetentionRuns = 50 };
        await handler.SaveAsync(updated);

        store.Settings.Should().Be(updated);
    }

    [Fact]
    public void Save_rejects_null_settings()
    {
        var handler = new SettingsHandler(new InMemorySettingsStore());

        Action act = () => handler.SaveAsync(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task ASaveSubmittedBehindAnUpdateThatIsStillWritingIsTheValueThatEndsOnDisk()
    {
        var store = new GatedSettingsStore { Settings = new UserSettings { AgeThresholdDays = 30 } };
        var handler = new SettingsHandler(store);

        var update = handler.UpdateAsync(latest => latest with { HistoryRetentionRuns = 7 });
        store.Entered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

        // The whole-record save is submitted second, so it is the newest value and must be the one that lands.
        var newest = store.Settings with { DiscoverySessionDirectory = @"D:\test\sessions" };
        var save = handler.SaveAsync(newest);

        // The first write is held, so a handler that does not queue its writes lets this one reach the store beside
        // it and land first. A handler that does queue them leaves the wait empty, and the release orders the two.
        store.SecondWriteLanded.Wait(TimeSpan.FromMilliseconds(500));
        store.Release.Set();
        await Task.WhenAll(update, save);

        store.Settings.Should().Be(newest, "the settings the app reads back have to be the newest that were submitted");
        store.Saved.Select(settings => settings.DiscoverySessionDirectory).Should()
            .Equal(new string?[] { null, @"D:\test\sessions" }, "the writes reach the store in the order they were submitted");
    }

    /// <summary>
    /// A refused write (full drive, held file, cache that withholds publication) must not be surfaced to the caller
    /// as if it had landed. The <see cref="SettingsHandler.UpdateAsync"/> contract is "the record the store now
    /// holds", so the caller can carry that as its own copy without starting from a value the file never accepted.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_returns_the_record_the_store_holds_when_the_write_is_refused()
    {
        var store = new RefusingSettingsStore { Settings = new UserSettings { AgeThresholdDays = 30 } };
        var handler = new SettingsHandler(store);

        var returned = await handler.UpdateAsync(latest => latest with { AgeThresholdDays = 90 });

        returned.AgeThresholdDays.Should().Be(30,
            "the caller must not carry the rejected proposal as its copy — a downstream reader of that value would show a change that never landed");
        store.Settings.AgeThresholdDays.Should().Be(30);
    }

    /// <summary>Settings store that drops every Save; models a decorator (or a drive) that refuses the write.</summary>
    private sealed class RefusingSettingsStore : ISettingsStore
    {
        public UserSettings Settings { get; set; } = new();

        public UserSettings Load() => Settings;

        public void Save(UserSettings settings)
        {
            // The write never reaches the record — the store keeps what it had.
        }
    }

    /// <summary>A settings store that can hold one write mid-flight, so a test controls which write lands first.</summary>
    private sealed class GatedSettingsStore : ISettingsStore
    {
        private readonly ManualResetEventSlim _entered = new(false);
        private readonly ManualResetEventSlim _release = new(false);
        private readonly ManualResetEventSlim _secondWriteLanded = new(false);
        private readonly List<UserSettings> _saved = [];
        private int _calls;

        public UserSettings Settings { get; set; } = new();

        public ManualResetEventSlim Entered => _entered;

        public ManualResetEventSlim Release => _release;

        /// <summary>Set once a second write has committed while the first one is still held.</summary>
        public ManualResetEventSlim SecondWriteLanded => _secondWriteLanded;

        /// <summary>The record of every settings write that reached the store, in the order they committed.</summary>
        public List<UserSettings> Saved
        {
            get
            {
                lock (_saved)
                {
                    return [.. _saved];
                }
            }
        }

        public UserSettings Load() => Settings;

        public void Save(UserSettings settings)
        {
            var call = Interlocked.Increment(ref _calls);
            if (call == 1)
            {
                _entered.Set();
                _release.Wait(TimeSpan.FromSeconds(10));
            }

            lock (_saved)
            {
                _saved.Add(settings);
            }

            Settings = settings;

            if (call == 2)
            {
                _secondWriteLanded.Set();
            }
        }
    }
}

public sealed class HistoryHandlerTests
{
    [Fact]
    public async Task LoadRuns_returns_runs_newest_first()
    {
        var history = new InMemoryHistoryStore();
        history.AppendRun(Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        history.AppendRun(Run("run-2", new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        var handler = new HistoryHandler(history, new FakeReportExporter());

        var runs = await handler.LoadRunsAsync();

        runs.Select(run => run.Id).Should().Equal("run-2", "run-1");
        var newest = runs[0];
        newest.ProfileName.Should().Be("My profile");
        newest.EntryCount.Should().Be(2);
        newest.RecycledCount.Should().Be(1);
        newest.FailedCount.Should().Be(1);
        newest.TotalSizeBytes.Should().Be(300);
    }

    [Fact]
    public async Task LoadRun_DeleteRun_and_Clear_delegate_to_the_store()
    {
        var history = new InMemoryHistoryStore();
        history.AppendRun(Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        history.AppendRun(Run("run-2", new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        var handler = new HistoryHandler(history, new FakeReportExporter());

        (await handler.LoadRunAsync("RUN-1")).Should().NotBeNull();
        (await handler.LoadRunAsync("missing")).Should().BeNull();

        await handler.DeleteRunAsync("run-1");
        history.Runs.Select(run => run.Id).Should().Equal("run-2");

        await handler.ClearAsync();
        history.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task ExportRun_fails_when_run_is_missing()
    {
        var exporter = new FakeReportExporter();
        var handler = new HistoryHandler(new InMemoryHistoryStore(), exporter);

        var result = await handler.ExportRunAsync("run-missing", ReportFormat.Html, @"C:\test\report.html");

        result.Should().Be(OperationResult.Fail("Run 'run-missing' was not found in history."));
        exporter.Exports.Should().BeEmpty();
    }

    [Fact]
    public async Task ExportRun_delegates_existing_run_to_exporter()
    {
        var history = new InMemoryHistoryStore();
        var run = Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        history.AppendRun(run, 10);
        var exporter = new FakeReportExporter();
        var handler = new HistoryHandler(history, exporter);

        var result = await handler.ExportRunAsync("run-1", ReportFormat.Csv, @"C:\test\report.csv");

        result.Should().Be(OperationResult.Ok());
        var export = exporter.Exports.Should().ContainSingle().Subject;
        export.Run.Should().Be(run);
        export.Format.Should().Be(ReportFormat.Csv);
        export.DestinationPath.Should().Be(@"C:\test\report.csv");
    }

    [Fact]
    public async Task ExportRun_returns_exporter_failure()
    {
        var history = new InMemoryHistoryStore();
        history.AppendRun(Run("run-1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 10);
        var exporter = new FakeReportExporter { Result = OperationResult.Fail("Export failed: denied.") };
        var handler = new HistoryHandler(history, exporter);

        (await handler.ExportRunAsync("run-1", ReportFormat.Html, @"C:\test\report.html"))
            .Should().Be(OperationResult.Fail("Export failed: denied."));
    }

    private static CleanupRunRecord Run(string id, DateTime startedUtc)
    {
        return new CleanupRunRecord
        {
            Id = id,
            StartedUtc = startedUtc,
            CompletedUtc = startedUtc.AddMinutes(1),
            ProfileName = "My profile",
            Entries =
            [
                new HistoryEntry
                {
                    TimestampUtc = startedUtc,
                    RootPath = @"C:\test\root",
                    CandidatePath = @"C:\test\root\bin",
                    SourceName = ".NET / C#",
                    Decision = CleanupDecision.Recycle,
                    Outcome = ActionOutcome.Recycled,
                    SizeBytes = 100,
                    FileCount = 1,
                },
                new HistoryEntry
                {
                    TimestampUtc = startedUtc,
                    RootPath = @"C:\test\root",
                    CandidatePath = @"C:\test\root\obj",
                    SourceName = ".NET / C#",
                    Decision = CleanupDecision.Recycle,
                    Outcome = ActionOutcome.Failed,
                    SizeBytes = 200,
                    FileCount = 2,
                    FailureReason = "Recycle Bin failed.",
                },
            ],
        };
    }
}

public sealed class ArchiveHandlerTests
{
    private const string DifferentVolumeNote =
        "The archive is on a different volume for at least one root: archiving frees space on that source volume.";

    private const string SameVolumeNote =
        "The archive is on the same volume as the scanned root(s): archiving reorganizes files but does not free disk space.";

    [Fact]
    public void ResolveArchiveDirectory_prefers_profile_then_settings_then_null()
    {
        var profileWithArchive = Profile() with { ArchiveDirectory = @"D:\archive" };
        var profileWithoutArchive = Profile() with { ArchiveDirectory = "  " };
        var settings = new UserSettings { DefaultArchiveDirectory = @"E:\default-archive" };

        ArchiveHandler.ResolveArchiveDirectory(profileWithArchive, settings).Should().Be(@"D:\archive");
        ArchiveHandler.ResolveArchiveDirectory(profileWithoutArchive, settings).Should().Be(@"E:\default-archive");
        ArchiveHandler.ResolveArchiveDirectory(profileWithoutArchive, new UserSettings()).Should().BeNull();
    }

    [Fact]
    public void ValidateLocation_returns_null_when_no_archive_is_configured()
    {
        ArchiveHandler.ValidateLocation(Profile(), new UserSettings()).Should().BeNull();
    }

    [Fact]
    public void ValidateLocation_uses_resolved_archive_directory_and_exclusions()
    {
        var profile = Profile();
        var insideRootNotExcluded = new UserSettings { DefaultArchiveDirectory = @"C:\test\root\archive" };
        var insideRootExcluded = new UserSettings { DefaultArchiveDirectory = @"C:\test\root\archive" };
        var profileExcludingArchive = profile with { Exclusions = [@"C:\test\root\archive"] };
        var archiveAtParent = new UserSettings { DefaultArchiveDirectory = @"C:\test\root" };
        var profileWithRootInsideArchive = Profile() with { Roots = [new RootConfiguration { Path = @"C:\test\root\app" }] };

        ArchiveHandler.ValidateLocation(profile, insideRootNotExcluded).Should().Be(
            @"Archive directory is inside scanned root 'C:\test\root' but is not excluded; add it to exclusions or choose another location.");
        ArchiveHandler.ValidateLocation(profileExcludingArchive, insideRootExcluded).Should().BeNull();
        ArchiveHandler.ValidateLocation(profileWithRootInsideArchive, archiveAtParent).Should().Be(
            @"Archive directory cannot be the scanned root itself or a parent of it ('C:\test\root\app').");
        ArchiveHandler.ValidateLocation(profile, new UserSettings { DefaultArchiveDirectory = "archive" }).Should().Be(
            "Archive directory must be an absolute path.");
        ArchiveHandler.ValidateLocation(profile, new UserSettings { DefaultArchiveDirectory = @"C:\" }).Should().Be(
            "Archive directory must not be a filesystem root.");
    }

    [Fact]
    public void GetDestination_places_candidate_under_archive_root_folder()
    {
        var finding = Finding(@"C:\test\root\app\dist");

        ArchiveHandler.GetDestination(@"D:\archive", finding).Should().Be(@"D:\archive\root\app\dist");
        ArchiveHandler.GetDestination(@"D:/archive/", finding).Should().Be(@"D:\archive\root\app\dist");
        ArchiveHandler.GetDestination("  ", finding).Should().BeNull();
        ArchiveHandler.GetDestination(@"D:\archive", finding with { Path = @"C:\test\root" }).Should().BeNull();
    }

    [Fact]
    public void DescribeSpaceImpact_explains_different_and_same_volume_archives()
    {
        var handler = new ArchiveHandler(new FakeEnvironment());

        handler.DescribeSpaceImpact(@"D:\archive", [@"C:\test\root"]).Should().Be(DifferentVolumeNote);
        handler.DescribeSpaceImpact(@"C:\archive", [@"C:\test\root"]).Should().Be(SameVolumeNote);
        handler.DescribeSpaceImpact(@"C:\archive", [@"C:\test\root", @"D:\test\other"]).Should().Be(DifferentVolumeNote);
    }

    [Fact]
    public void DescribeSpaceImpact_returns_null_without_archive_or_roots()
    {
        var handler = new ArchiveHandler(new FakeEnvironment());

        handler.DescribeSpaceImpact(null, [@"C:\test\root"]).Should().BeNull();
        handler.DescribeSpaceImpact("  ", [@"C:\test\root"]).Should().BeNull();
        handler.DescribeSpaceImpact(@"D:\archive", []).Should().BeNull();
    }

    private static Profile Profile()
    {
        return new Profile
        {
            Id = "p",
            Name = "Profile",
            Roots = [new RootConfiguration { Path = @"C:\test\root" }],
        };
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
