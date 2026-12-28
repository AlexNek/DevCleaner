using DevCleaner.Domain;

namespace DevCleaner.Application.Test.Fakes;

public sealed class InMemoryRuleStore : IRuleStore
{
    public List<CleanupTemplate> BuiltInTemplates { get; } = [];

    public List<CleanupTemplate> UserTemplates { get; } = [];

    public List<CustomRule> CustomRules { get; } = [];

    public int SaveUserTemplateCalls { get; private set; }

    public int SaveCustomRuleCalls { get; private set; }

    public List<string> DeletedTemplates { get; } = [];

    public List<string> DeletedRules { get; } = [];

    public IReadOnlyList<CleanupTemplate> LoadBuiltInTemplates() => BuiltInTemplates.ToList();

    public IReadOnlyList<CleanupTemplate> LoadUserTemplates() => UserTemplates.ToList();

    public IReadOnlyList<CustomRule> LoadCustomRules() => CustomRules.ToList();

    public void SaveUserTemplate(CleanupTemplate template)
    {
        SaveUserTemplateCalls++;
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
        CustomRules.RemoveAll(item => string.Equals(item.Id, rule.Id, StringComparison.OrdinalIgnoreCase));
        CustomRules.Add(rule);
    }

    public void DeleteCustomRule(string ruleId)
    {
        DeletedRules.Add(ruleId);
        CustomRules.RemoveAll(item => string.Equals(item.Id, ruleId, StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class InMemoryProfileStore : IProfileStore
{
    public List<Profile> Profiles { get; } = [];

    public int SaveCalls { get; private set; }

    public IReadOnlyList<Profile> LoadProfiles() => Profiles.ToList();

    public void SaveProfile(Profile profile)
    {
        SaveCalls++;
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

    public UserSettings Load() => Settings;

    public void Save(UserSettings settings) => Settings = settings;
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

    public IReadOnlyList<CleanupRunRecord> Runs => _runs;

    public void AppendRun(CleanupRunRecord run, int retentionRuns)
    {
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
