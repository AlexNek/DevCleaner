using DevCleaner.Domain;

namespace DevCleaner.Application;

/// <summary>
/// Investigation workflow: match evidence, content browser, largest files and
/// opening items externally. Never changes a finding's decision.
/// </summary>
public sealed class InvestigateHandler
{
    private readonly IFileSystemEnumerator _fileSystem;
    private readonly IShellService _shell;
    private readonly IRuleStore _ruleStore;

    public InvestigateHandler(IFileSystemEnumerator fileSystem, IShellService shell, IRuleStore ruleStore)
    {
        _fileSystem = fileSystem;
        _shell = shell;
        _ruleStore = ruleStore;
    }

    /// <summary>Builds the match-evidence view for a finding.</summary>
    public InvestigationDetails GetDetails(Finding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);

        var template = finding.CustomRuleId is null
            ? _ruleStore.LoadBuiltInTemplates()
                .Concat(_ruleStore.LoadUserTemplates())
                .FirstOrDefault(t => string.Equals(t.Id, finding.TemplateId, StringComparison.OrdinalIgnoreCase))
            : null;
        var rule = finding.CustomRuleId is null
            ? null
            : _ruleStore.LoadCustomRules()
                .FirstOrDefault(r => string.Equals(r.Id, finding.CustomRuleId, StringComparison.OrdinalIgnoreCase));

        return new InvestigationDetails
        {
            Finding = finding,
            TemplateDescription = template?.Description ?? rule?.Description ?? string.Empty,
            Consequence = template?.Consequence ?? string.Empty,
            RuleWarning = template?.Warning ?? rule?.Warning ?? string.Empty,
            ConfirmationExplanation = DescribeConfirmation(finding),
            EvidenceExplanation = DescribeEvidence(finding, template),
            VerificationExplanation = DescribeVerification(finding),
        };
    }

    /// <summary>Lists a folder's immediate contents with per-folder sizes; never follows reparse points.</summary>
    public FolderContentsResult GetContents(string folderPath, CancellationToken cancellationToken)
    {
        var path = PathText.Normalize(folderPath);
        var listing = _fileSystem.ListDirectory(path);
        if (listing.AccessError is not null)
        {
            return new FolderContentsResult { Path = path, AccessError = listing.AccessError };
        }

        var entries = new List<FolderContentEntry>(listing.Directories.Count + listing.Files.Count);
        foreach (var directory in listing.Directories)
        {
            cancellationToken.ThrowIfCancellationRequested();
            entries.Add(BuildDirectoryEntry(directory, cancellationToken));
        }

        foreach (var file in listing.Files)
        {
            entries.Add(new FolderContentEntry
            {
                Path = PathText.Normalize(file.Path),
                Name = file.Name,
                IsDirectory = false,
                SizeBytes = file.SizeBytes,
                LastWriteUtc = file.LastWriteUtc,
            });
        }

        return new FolderContentsResult { Path = path, Entries = entries };
    }

    /// <summary>Returns the largest files beneath a folder, largest first.</summary>
    public IReadOnlyList<FileEntryInfo> GetLargestFiles(string folderPath, int maxResults, CancellationToken cancellationToken)
    {
        return _fileSystem.FindLargestFiles(PathText.Normalize(folderPath), maxResults, cancellationToken);
    }

    /// <summary>Opens the containing folder in Explorer, selecting the item when possible.</summary>
    public void OpenContainingFolder(string path)
    {
        _shell.OpenContainingFolder(PathText.Normalize(path));
    }

    /// <summary>Opens a file with its associated application; the app holds no lock on the file.</summary>
    public void OpenFile(string path)
    {
        _shell.OpenFile(PathText.Normalize(path));
    }

    private FolderContentEntry BuildDirectoryEntry(DirectoryEntryInfo directory, CancellationToken cancellationToken)
    {
        var path = PathText.Normalize(directory.Path);
        if (directory.IsReparsePoint)
        {
            return new FolderContentEntry
            {
                Path = path,
                Name = directory.Name,
                IsDirectory = true,
                IsReparsePoint = true,
                LastWriteUtc = directory.LastWriteUtc,
            };
        }

        var measure = _fileSystem.MeasureDirectory(path, ProtectedContentCheck.DependencyFolder, cancellationToken);
        return new FolderContentEntry
        {
            Path = path,
            Name = directory.Name,
            IsDirectory = true,
            SizeBytes = measure.IsAccessible ? measure.SizeBytes : null,
            FileCount = measure.IsAccessible ? measure.FileCount : null,
            LastWriteUtc = measure.LastWriteUtc ?? directory.LastWriteUtc,
            IsSizeIncomplete = measure.IsIncomplete,
        };
    }

    private static string DescribeConfirmation(Finding finding)
    {
        if (!finding.IsConfirmed)
        {
            return string.Empty;
        }

        return finding.MarkerMatched is null
            ? "No project marker required."
            : $"Confirmed by project marker '{finding.MarkerMatched}'.";
    }

    private static string DescribeEvidence(Finding finding, CleanupTemplate? template)
    {
        if (template?.RequiresOutputEvidence != true || finding.OutputEvidence is null)
        {
            return string.Empty;
        }

        var evidence = finding.OutputEvidence;
        return OutputEvidencePolicy.Classify(evidence) switch
        {
            OutputEvidenceVerdict.Output when evidence.GeneratedFileCount == 0 && evidence.DeclaredByConfig is not null =>
                $"Build output folder: declared by project build configuration '{evidence.DeclaredByConfig}'.",
            OutputEvidenceVerdict.Output =>
                $"Build output found: {DescribeCount(evidence.GeneratedFileCount, "generated file")}, for example '{evidence.GeneratedSample}'.",
            OutputEvidenceVerdict.AuthoredOnly =>
                "Hand-written files only: no generated build output was found.",
            _ => string.Empty,
        };
    }

    private static string DescribeVerification(Finding finding)
    {
        if (!finding.IsFullyAnalyzed)
        {
            return string.Empty;
        }

        var checks = new List<string>();
        if (!finding.ContainsProtectedContent)
        {
            checks.Add("no protected content");
        }

        if (!finding.ContainsReparsePoint)
        {
            checks.Add("no reparse points");
        }

        if (!finding.SizeIsIncomplete && finding.SizeBytes is not null)
        {
            checks.Add("size fully measured");
        }

        return checks.Count == 0 ? string.Empty : $"Verified: {string.Join(" · ", checks)}.";
    }

    private static string DescribeCount(int count, string singular)
    {
        return count == 1 ? $"1 {singular}" : $"{count} {singular}s";
    }
}
