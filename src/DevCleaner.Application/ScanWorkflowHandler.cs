using DevCleaner.Domain;
using Microsoft.Extensions.Logging;

namespace DevCleaner.Application;

/// <summary>
/// Discovery workflow: loads templates and rules, warns about overly broad roots, discovers
/// candidates incrementally and analyzes size, age and protection asynchronously.
/// </summary>
public sealed class ScanWorkflowHandler
{
    private readonly IRuleStore _ruleStore;
    private readonly IFileSystemEnumerator _fileSystem;
    private readonly IClock _clock;
    private readonly ILogger<ScanWorkflowHandler> _logger;
    private readonly IScanIndexStore? _scanIndexStore;
    private readonly BroadRootAnalyzer _broadRootAnalyzer;
    private readonly ScanEngine _scanEngine;

    public ScanWorkflowHandler(
        IRuleStore ruleStore,
        IFileSystemEnumerator fileSystem,
        ISystemEnvironment environment,
        IClock clock,
        ILogger<ScanWorkflowHandler> logger,
        IScanIndexStore? scanIndexStore = null)
    {
        _ruleStore = ruleStore;
        _fileSystem = fileSystem;
        _clock = clock;
        _logger = logger;
        _scanIndexStore = scanIndexStore;
        _broadRootAnalyzer = new BroadRootAnalyzer(fileSystem, environment);
        _scanEngine = new ScanEngine(fileSystem, logger);
    }

    /// <summary>Runs a discovery scan for the profile; reports findings incrementally.</summary>
    public async Task<ScanResult> ScanAsync(
        Profile profile,
        UserSettings settings,
        IProgress<Finding>? findingProgress,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(settings);
        var startedUtc = _clock.UtcNow;

        var hiddenBuiltIns = settings.HiddenBuiltInTemplateIds ?? [];
        var templates = _ruleStore.LoadBuiltInTemplates()
            .Where(template => !hiddenBuiltIns.Contains(template.Id, StringComparer.OrdinalIgnoreCase))
            .Concat(_ruleStore.LoadUserTemplates())
            .GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
        var rules = _ruleStore.LoadCustomRules();
        var templatesById = templates.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);

        var activeRules = rules
            .Where(rule => profile.CustomRuleIds.Contains(rule.Id, StringComparer.OrdinalIgnoreCase))
            .ToList();
        var archiveDirectory = ResolveArchiveDirectory(profile, settings);
        var signature = ScanIndexSignature.Compute(profile, templates, activeRules, archiveDirectory);
        var cachedIndex = LoadIndex(profile.Id, profile, templates, activeRules, archiveDirectory);

        var rootWarnings = _broadRootAnalyzer.Analyze(profile, cancellationToken);
        var traversal = new ScanTraversal(
            _fileSystem,
            profile,
            templates,
            activeRules,
            archiveDirectory,
            findingProgress,
            progress,
            cachedIndex);
        var discovery = traversal.Run(templates, cancellationToken);
        if (!discovery.WasCancelled)
        {
            SaveIndex(profile.Id, traversal.BuildIndex(signature));
        }

        var thresholdDays = profile.AgeThresholdDays ?? settings.AgeThresholdDays;
        var analysis = await _scanEngine.AnalyzeAsync(
            discovery.Candidates,
            templatesById,
            profile.ProtectionLevel,
            thresholdDays,
            _clock.UtcNow,
            findingProgress,
            progress,
            discovery.DirectoriesVisited,
            cancellationToken).ConfigureAwait(false);

        var warnings = discovery.Warnings
            .Concat(rootWarnings.Select(warning => warning.Message))
            .ToList();
        var completedUtc = _clock.UtcNow;
        var elapsed = completedUtc > startedUtc ? completedUtc - startedUtc : TimeSpan.Zero;

        _logger.LogInformation(
            "Scan completed: {Findings} findings, {Warnings} warnings, cancelled={Cancelled}, elapsed={ElapsedSeconds:0.0}s",
            analysis.Findings.Count,
            warnings.Count,
            discovery.WasCancelled || analysis.WasCancelled,
            elapsed.TotalSeconds);

        return new ScanResult
        {
            Findings = analysis.Findings,
            RootWarnings = rootWarnings,
            Warnings = warnings,
            WasCancelled = discovery.WasCancelled || analysis.WasCancelled,
            Elapsed = elapsed,
        };
    }

    private ScanDirectoryIndex? LoadIndex(
        string profileId,
        Profile profile,
        IReadOnlyList<CleanupTemplate> templates,
        IReadOnlyList<CustomRule> activeRules,
        string? archiveDirectory)
    {
        if (_scanIndexStore is null || string.IsNullOrWhiteSpace(profileId))
        {
            return null;
        }

        try
        {
            var index = _scanIndexStore.Load(profileId);
            return index is not null
                && ScanIndexSignature.Matches(index.Signature, profile, templates, activeRules, archiveDirectory)
                ? index
                : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load the discovery index for profile {ProfileId}", profileId);
            return null;
        }
    }

    private void SaveIndex(string profileId, ScanDirectoryIndex index)
    {
        if (_scanIndexStore is null || string.IsNullOrWhiteSpace(profileId))
        {
            return;
        }

        try
        {
            _scanIndexStore.Save(profileId, index);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not save the discovery index for profile {ProfileId}", profileId);
        }
    }

    private static string? ResolveArchiveDirectory(Profile profile, UserSettings settings)
    {
        return string.IsNullOrWhiteSpace(profile.ArchiveDirectory)
            ? settings.DefaultArchiveDirectory
            : profile.ArchiveDirectory;
    }
}
