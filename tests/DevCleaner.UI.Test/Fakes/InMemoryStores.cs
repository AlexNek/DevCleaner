using DevCleaner.Domain;
using FluentAssertions;

namespace DevCleaner.UI.Test.Fakes;

public sealed class InMemoryRuleStore : IRuleStore
{
    public List<CleanupTemplate> BuiltInTemplates { get; } = [];

    public List<CleanupTemplate> UserTemplates { get; } = [];

    public List<CustomRule> CustomRules { get; } = [];

    public int SaveUserTemplateCalls { get; private set; }

    public int SaveCustomRuleCalls { get; private set; }

    public List<CleanupTemplate> SavedTemplates { get; } = [];

    public List<CustomRule> SavedRules { get; } = [];

    public List<string> DeletedTemplates { get; } = [];

    public List<string> DeletedRules { get; } = [];

    public IReadOnlyList<CleanupTemplate> LoadBuiltInTemplates() => BuiltInTemplates.ToList();

    public IReadOnlyList<CleanupTemplate> LoadUserTemplates() => UserTemplates.ToList();

    public IReadOnlyList<CustomRule> LoadCustomRules() => CustomRules.ToList();

    public void SaveUserTemplate(CleanupTemplate template)
    {
        SaveUserTemplateCalls++;
        SavedTemplates.Add(template);
        UserTemplates.RemoveAll(item => string.Equals(item.Id, template.Id, StringComparison.OrdinalIgnoreCase));
        UserTemplates.Add(template);
    }

    public void DeleteUserTemplate(string templateId)
    {
        DeletedTemplates.Add(templateId);
        UserTemplates.RemoveAll(item => string.Equals(item.Id, templateId, StringComparison.OrdinalIgnoreCase));
    }

    public void SaveCustomRule(CustomRule rule)
    {
        SaveCustomRuleCalls++;
        SavedRules.Add(rule);
        CustomRules.RemoveAll(item => string.Equals(item.Id, rule.Id, StringComparison.OrdinalIgnoreCase));
        CustomRules.Add(rule);
    }

    public void DeleteCustomRule(string ruleId)
    {
        DeletedRules.Add(ruleId);
        CustomRules.RemoveAll(item => string.Equals(item.Id, ruleId, StringComparison.OrdinalIgnoreCase));
    }

    public static InMemoryRuleStore WithDotnetAndRules()
    {
        var store = new InMemoryRuleStore();
        store.BuiltInTemplates.Add(new CleanupTemplate
        {
            Id = "dotnet",
            Name = ".NET / C#",
            Description = "Build outputs.",
            Consequence = "Requires rebuild.",
            Warning = "Build outputs may be regenerated.",
            CandidateDirectoryNames = ["bin", "obj"],
            MarkerPatterns = ["*.csproj", "*.sln"],
            IsBuiltIn = true,
        });
        store.BuiltInTemplates.Add(new CleanupTemplate
        {
            Id = "javascript-typescript",
            Name = "JavaScript / TypeScript",
            Description = "Dependency and build folders.",
            CandidateDirectoryNames = ["node_modules"],
            MarkerPatterns = ["package.json"],
            IsDependencyFolder = true,
            IsBuiltIn = true,
        });
        store.UserTemplates.Add(new CleanupTemplate
        {
            Id = "user-a",
            Name = "My cache",
            Description = "User cache folders.",
            CandidateDirectoryNames = ["cache"],
            MarkerPatterns = ["custom.marker"],
        });
        store.CustomRules.Add(new CustomRule
        {
            Id = "rule-1",
            Name = "Rule 1",
            Description = "Custom rule description.",
            DirectoryName = "cache",
            RequiredProjectMarkers = ["package.json"],
            Warning = "Custom rule warning.",
        });
        return store;
    }
}

public sealed class InMemoryProfileStore : IProfileStore
{
    public List<Profile> Profiles { get; } = [];

    public int SaveCalls { get; private set; }

    public List<Profile> SavedProfiles { get; } = [];

    public IReadOnlyList<Profile> LoadProfiles() => Profiles.ToList();

    public void SaveProfile(Profile profile)
    {
        SaveCalls++;
        SavedProfiles.Add(profile);
        Profiles.RemoveAll(item => string.Equals(item.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
        Profiles.Add(profile);
    }

    public void DeleteProfile(string profileId)
    {
        Profiles.RemoveAll(item => string.Equals(item.Id, profileId, StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class InMemorySettingsStore : ISettingsStore
{
    public UserSettings Settings { get; set; } = new();

    public int SaveCalls { get; private set; }

    public UserSettings Load() => Settings;

    public void Save(UserSettings settings)
    {
        SaveCalls++;
        Settings = settings;
    }
}

public sealed class InMemoryScanSessionStore : IScanSessionStore
{
    public Dictionary<string, ScanSession> Sessions { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> DeletedProfileIds { get; } = [];

    public int SaveCalls { get; private set; }

    public ScanSession? Load(string profileId)
    {
        return Sessions.TryGetValue(profileId, out var session) ? session : null;
    }

    public void Save(ScanSession session)
    {
        SaveCalls++;
        Sessions[session.ProfileId] = session;
    }

    public void Delete(string profileId)
    {
        DeletedProfileIds.Add(profileId);
        Sessions.Remove(profileId);
    }
}

public sealed class InMemoryScanIndexStore : IScanIndexStore
{
    public Dictionary<string, ScanDirectoryIndex> Indexes { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> DeletedProfileIds { get; } = [];

    public int SaveCalls { get; private set; }

    public ScanDirectoryIndex? Load(string profileId)
    {
        return Indexes.TryGetValue(profileId, out var index) ? index : null;
    }

    public void Save(string profileId, ScanDirectoryIndex index)
    {
        SaveCalls++;
        Indexes[profileId] = index;
    }

    public void Delete(string profileId)
    {
        DeletedProfileIds.Add(profileId);
        Indexes.Remove(profileId);
    }
}

public sealed class InMemoryHistoryStore : IHistoryStore
{
    private readonly List<CleanupRunRecord> _runs = [];

    public List<int> RetentionArguments { get; } = [];

    public HashSet<string> UnloadableRunIds { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? AppendFailureMessage { get; set; }

    public IReadOnlyList<CleanupRunRecord> Runs => _runs;

    public void AppendRun(CleanupRunRecord run, int retentionRuns)
    {
        if (AppendFailureMessage is not null)
        {
            throw new InvalidOperationException(AppendFailureMessage);
        }

        RetentionArguments.Add(retentionRuns);
        _runs.RemoveAll(record => string.Equals(record.Id, run.Id, StringComparison.OrdinalIgnoreCase));
        _runs.Insert(0, run);
        var retention = retentionRuns <= 0 ? 200 : retentionRuns;
        while (_runs.Count > retention)
        {
            _runs.RemoveAt(_runs.Count - 1);
        }
    }

    public IReadOnlyList<HistoryRunSummary> LoadIndex()
    {
        return _runs
            .OrderByDescending(run => run.StartedUtc)
            .Select(Summarize)
            .ToList();
    }

    public CleanupRunRecord? LoadRun(string runId)
    {
        if (UnloadableRunIds.Contains(runId))
        {
            return null;
        }

        return _runs.FirstOrDefault(run => string.Equals(run.Id, runId, StringComparison.OrdinalIgnoreCase));
    }

    public void DeleteRun(string runId)
    {
        _runs.RemoveAll(run => string.Equals(run.Id, runId, StringComparison.OrdinalIgnoreCase));
    }

    public void Clear()
    {
        _runs.Clear();
    }

    private static HistoryRunSummary Summarize(CleanupRunRecord run)
    {
        return new HistoryRunSummary
        {
            Id = run.Id,
            StartedUtc = run.StartedUtc,
            CompletedUtc = run.CompletedUtc,
            ProfileName = run.ProfileName,
            EntryCount = run.Entries.Count,
            RecycledCount = run.Entries.Count(entry => entry.Outcome == ActionOutcome.Recycled),
            MovedCount = run.Entries.Count(entry => entry.Outcome == ActionOutcome.Moved),
            RemovedCount = run.Entries.Count(entry => entry.Outcome == ActionOutcome.Removed),
            SkippedCount = run.Entries.Count(entry => entry.Outcome == ActionOutcome.Skipped),
            FailedCount = run.Entries.Count(entry => entry.Outcome == ActionOutcome.Failed),
            CancelledCount = run.Entries.Count(entry => entry.Outcome == ActionOutcome.Cancelled),
            TotalSizeBytes = run.Entries.Sum(entry => entry.SizeBytes),
        };
    }
}

/// <summary>
/// Wraps a rule store and can hold the first armed template/rule write or delete so a test controls what the editor
/// does while its own persistence is still in flight (refactors/05 pass 12: a save or delete that completes must not
/// write back over a draft the user typed, or a selection the user moved, during that window).
/// </summary>
public sealed class GatedRuleStore : IRuleStore, IDisposable
{
    private readonly IRuleStore _inner;
    private int _heldSave;
    private int _heldDelete;

    public GatedRuleStore(IRuleStore inner)
    {
        _inner = inner;
    }

    public bool ArmSaves { get; set; }

    public bool ArmDeletes { get; set; }

    public ManualResetEventSlim SaveEntered { get; } = new(false);

    public ManualResetEventSlim SaveRelease { get; } = new(false);

    public ManualResetEventSlim DeleteEntered { get; } = new(false);

    public ManualResetEventSlim DeleteRelease { get; } = new(false);

    public IReadOnlyList<CleanupTemplate> LoadBuiltInTemplates() => _inner.LoadBuiltInTemplates();

    public IReadOnlyList<CleanupTemplate> LoadUserTemplates() => _inner.LoadUserTemplates();

    public IReadOnlyList<CustomRule> LoadCustomRules() => _inner.LoadCustomRules();

    public void SaveUserTemplate(CleanupTemplate template)
    {
        HoldFirstSave();
        _inner.SaveUserTemplate(template);
    }

    public void DeleteUserTemplate(string templateId)
    {
        HoldFirstDelete();
        _inner.DeleteUserTemplate(templateId);
    }

    public void SaveCustomRule(CustomRule rule)
    {
        HoldFirstSave();
        _inner.SaveCustomRule(rule);
    }

    public void DeleteCustomRule(string ruleId)
    {
        HoldFirstDelete();
        _inner.DeleteCustomRule(ruleId);
    }

    public void Dispose()
    {
        SaveEntered.Dispose();
        SaveRelease.Dispose();
        DeleteEntered.Dispose();
        DeleteRelease.Dispose();
    }

    private void HoldFirstSave()
    {
        if (ArmSaves && Interlocked.Exchange(ref _heldSave, 1) == 0)
        {
            SaveEntered.Set();
            SaveRelease.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue(
                "the test must release the held save; proceeding without the release would let the write run unheld and skip the overlap the test exercises");
        }
    }

    private void HoldFirstDelete()
    {
        if (ArmDeletes && Interlocked.Exchange(ref _heldDelete, 1) == 0)
        {
            DeleteEntered.Set();
            DeleteRelease.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue(
                "the test must release the held delete; proceeding without the release would let the write run unheld and skip the overlap the test exercises");
        }
    }
}
