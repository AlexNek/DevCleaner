using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Investigation view of one finding: match evidence, content browser that never follows reparse
/// points, largest files, opening items externally and the single profile decision the window
/// may record — excluding a false positive.
/// </summary>
public sealed partial class InvestigationViewModel : ObservableObject
{
    private const int LargestFileLimit = 50;
    private readonly InvestigateHandler _handler;
    private readonly Func<Finding, CleanupDecision, Finding>? _applyDecision;
    private CancellationTokenSource? _contentsCancellation;
    private Finding _finding;

    public InvestigationViewModel(
        Finding finding,
        InvestigateHandler handler,
        Func<Finding, CleanupDecision, Finding>? applyDecision = null)
    {
        _finding = finding;
        _handler = handler;
        _applyDecision = applyDecision;
        Details = handler.GetDetails(finding);
        _currentPath = finding.Path;
    }

    /// <summary>Raised when an action resolved the finding and the window should close.</summary>
    public event Action? RequestClose;

    /// <summary>Match evidence and rule context for the finding.</summary>
    public InvestigationDetails Details { get; }

    public string FolderPath => _finding.Path;

    public string RootPath => _finding.RootPath;

    public string TemplateName => _finding.TemplateName;

    public string ProjectText => _finding.ProjectPath ?? string.Empty;

    public string ParentText => _finding.ParentCandidatePath ?? string.Empty;

    public bool HasProject => !string.IsNullOrWhiteSpace(ProjectText);

    public bool HasParent => !string.IsNullOrWhiteSpace(ParentText);

    public string SizeText => DisplayFormat.Bytes(_finding.SizeBytes)
        + (_finding.SizeIsIncomplete ? " (lower bound)" : string.Empty);

    public string FileCountText => _finding.FileCount?.ToString() ?? "—";

    public string AgeText => DisplayFormat.Age(_finding.LastWriteUtc, DateTime.UtcNow);

    public string LastWriteText => DisplayFormat.LocalTime(_finding.LastWriteUtc);

    public string DecisionText => DisplayFormat.DecisionLabel(_finding.Decision);

    public string SuggestedText => DisplayFormat.DecisionLabel(_finding.SuggestedDecision);

    public string StatusText => DisplayFormat.StatusLabel(_finding.Status);

    /// <summary>True when the window can exclude the folder as a false positive.</summary>
    public bool CanAct => _applyDecision is not null;

    /// <summary>Outcome text of the last action when it did not resolve the finding.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActionMessage))]
    private string _actionMessage = string.Empty;

    public bool HasActionMessage => ActionMessage.Length > 0;

    /// <summary>Headline: the suggested decision and, when it differs, the current decision.</summary>
    public string VerdictText => DecisionText == SuggestedText
        ? $"Suggested: {SuggestedText}"
        : $"Suggested: {SuggestedText} · Current decision: {DecisionText}";

    /// <summary>Rule that flagged the folder, with its short confirmation when the match is confirmed.</summary>
    public string RuleText => ConfirmationText.Length == 0
        ? $"Rule: {TemplateName}"
        : $"Rule: {TemplateName} — {ConfirmationText}";

    public string TemplateDescriptionText => Details.TemplateDescription;

    public bool HasTemplateDescription => !string.IsNullOrWhiteSpace(Details.TemplateDescription);

    public string ConsequenceText => Details.Consequence;

    public bool HasConsequence => !string.IsNullOrWhiteSpace(Details.Consequence) && _finding.FileCount != 0;

    public string RuleWarningText => Details.RuleWarning;

    public bool HasRuleWarning => !string.IsNullOrWhiteSpace(Details.RuleWarning);

    public string ConfirmationText => Details.ConfirmationExplanation;

    public string EvidenceText => Details.EvidenceExplanation;

    public bool HasEvidence => EvidenceText.Length > 0;

    public string VerificationText => Details.VerificationExplanation;

    public bool HasVerification => VerificationText.Length > 0;

    /// <summary>One-line folder statistics: size · files · age · last write.</summary>
    public string StatsText
    {
        get
        {
            var parts = new List<string> { SizeText };
            if (_finding.FileCount is { } fileCount)
            {
                parts.Add(fileCount == 1 ? "1 file" : $"{fileCount} files");
            }

            if (_finding.LastWriteUtc is not null)
            {
                parts.Add($"{AgeText} old");
                parts.Add($"last write {LastWriteText}");
            }

            return string.Join(" · ", parts);
        }
    }

    /// <summary>Evidence-based cautions about this specific finding.</summary>
    public IReadOnlyList<string> Warnings => _finding.Warnings;

    public bool HasWarnings => _finding.Warnings.Count > 0;

    public ObservableCollection<FolderEntryViewModel> Entries { get; } = [];

    public ObservableCollection<LargestFileViewModel> LargestFiles { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoUp))]
    private string _currentPath = string.Empty;

    [ObservableProperty]
    private string _entriesStatus = string.Empty;

    [ObservableProperty]
    private string _largestStatus = "Largest files not loaded yet.";

    [ObservableProperty]
    private bool _isLoadingContents;

    [ObservableProperty]
    private bool _isLoadingLargest;

    public bool CanGoUp => PathText.IsWithin(_finding.Path, CurrentPath);

    /// <summary>Marks the folder as a false positive: excluded from cleanup and skipped in future scans.</summary>
    [RelayCommand]
    private void Exclude()
    {
        if (_applyDecision is null)
        {
            return;
        }

        var updated = _applyDecision(_finding, CleanupDecision.Exclude);
        if (ReferenceEquals(updated, _finding))
        {
            ActionMessage = "Exclude was not applied; check the main window status for details.";
            return;
        }

        _finding = updated;
        OnPropertyChanged(string.Empty);
        RequestClose?.Invoke();
    }

    /// <summary>Loads the finding folder's immediate contents.</summary>
    public async Task InitializeAsync()
    {
        await LoadContentsAsync(_finding.Path).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task GoUpAsync()
    {
        if (!CanGoUp)
        {
            return;
        }

        var parent = PathText.GetParent(CurrentPath);
        if (parent is null || !PathText.IsSameOrWithin(_finding.Path, parent))
        {
            return;
        }

        await LoadContentsAsync(parent).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        var target = PathText.IsSameOrWithin(_finding.Path, CurrentPath) ? CurrentPath : _finding.Path;
        await LoadContentsAsync(target).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task OpenEntryAsync(FolderEntryViewModel? entry)
    {
        if (entry is null)
        {
            return;
        }

        if (!entry.IsDirectory)
        {
            OpenFileAt(entry.Path);
            return;
        }

        if (entry.IsReparsePoint)
        {
            EntriesStatus = $"'{entry.Name}' is a reparse point and is never followed.";
            return;
        }

        await LoadContentsAsync(entry.Path).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task LoadLargestFilesAsync()
    {
        IsLoadingLargest = true;
        LargestStatus = "Scanning for largest files…";
        try
        {
            var files = await Task.Run(() => _handler.GetLargestFiles(_finding.Path, LargestFileLimit, CancellationToken.None))
                .ConfigureAwait(true);
            LargestFiles.Clear();
            var now = DateTime.UtcNow;
            foreach (var file in files)
            {
                LargestFiles.Add(new LargestFileViewModel(file, now));
            }

            LargestStatus = LargestFiles.Count == 0
                ? "No files found beneath this folder."
                : $"{LargestFiles.Count} largest files.";
        }
        catch (Exception ex)
        {
            LargestStatus = $"Could not scan files: {ex.Message}";
        }
        finally
        {
            IsLoadingLargest = false;
        }
    }

    [RelayCommand]
    private void OpenFileAt(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            _handler.OpenFile(path);
        }
        catch (Exception ex)
        {
            EntriesStatus = $"Could not open file: {ex.Message}";
        }
    }

    [RelayCommand]
    private void OpenContainingFolder(string? path)
    {
        var target = string.IsNullOrWhiteSpace(path) ? CurrentPath : path;
        try
        {
            _handler.OpenContainingFolder(target);
        }
        catch (Exception ex)
        {
            EntriesStatus = $"Could not open folder: {ex.Message}";
        }
    }

    private async Task LoadContentsAsync(string path)
    {
        _contentsCancellation?.Cancel();
        _contentsCancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        _contentsCancellation = cancellation;
        IsLoadingContents = true;
        EntriesStatus = "Loading…";
        try
        {
            var result = await Task.Run(() => _handler.GetContents(path, cancellation.Token), cancellation.Token)
                .ConfigureAwait(true);
            if (cancellation.IsCancellationRequested)
            {
                return;
            }

            CurrentPath = result.Path;
            Entries.Clear();
            if (result.AccessError is not null)
            {
                EntriesStatus = $"Cannot read folder: {result.AccessError}";
                return;
            }

            var now = DateTime.UtcNow;
            foreach (var entry in result.Entries)
            {
                Entries.Add(new FolderEntryViewModel(entry, now));
            }

            EntriesStatus = $"{Entries.Count} entries.";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!cancellation.IsCancellationRequested)
            {
                EntriesStatus = $"Cannot read folder: {ex.Message}";
            }
        }
        finally
        {
            if (ReferenceEquals(_contentsCancellation, cancellation))
            {
                IsLoadingContents = false;
            }
        }
    }
}
