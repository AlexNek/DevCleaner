using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Investigation view of one finding: match evidence and the single profile decision the window may
/// record — excluding a false positive. The content browser lives in <see cref="Contents"/>.
/// </summary>
public sealed partial class InvestigationViewModel : ObservableObject
{
    private readonly Func<Finding, CleanupDecision, Finding>? _applyDecision;
    private Finding _finding;

    public InvestigationViewModel(
        Finding finding,
        InvestigateHandler handler,
        Func<Finding, CleanupDecision, Finding>? applyDecision = null)
    {
        _finding = finding;
        _applyDecision = applyDecision;
        Details = handler.GetDetails(finding);
        Contents = new FolderContentsViewModel(handler, () => _finding.Path);
    }

    /// <summary>Raised when an action resolved the finding and the window should close.</summary>
    public event Action? RequestClose;

    /// <summary>Match evidence and rule context for the finding.</summary>
    public InvestigationDetails Details { get; }

    /// <summary>The folder content browser: entries, largest files, navigation and shell opens.</summary>
    public FolderContentsViewModel Contents { get; }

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
        Contents.ResetToRoot();
        RequestClose?.Invoke();
    }

    /// <summary>Loads the finding folder's immediate contents.</summary>
    public async Task InitializeAsync() => await Contents.LoadAsync().ConfigureAwait(true);
}
