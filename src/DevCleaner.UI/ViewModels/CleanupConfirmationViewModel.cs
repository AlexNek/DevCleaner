using CommunityToolkit.Mvvm.ComponentModel;
using DevCleaner.Application;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Single explicit cleanup confirmation: action breakdown, archive destination and validation,
/// space note, warnings and the separate permanent-deletion acknowledgment.
/// </summary>
public sealed partial class CleanupConfirmationViewModel : ObservableObject
{
    private readonly CleanupConfirmation _confirmation;

    public CleanupConfirmationViewModel(CleanupConfirmation confirmation)
    {
        _confirmation = confirmation;
    }

    public int ArchiveCount => _confirmation.ArchiveCount;

    public int RecycleCount => _confirmation.RecycleCount;

    public int PermanentDeleteCount => _confirmation.PermanentDeleteCount;

    public int CoveredNestedCount => _confirmation.CoveredNestedCount;

    public string TotalSizeText => DisplayFormat.Bytes(_confirmation.TotalSizeBytes);

    public string RecycleBreakdown => $"{RecycleCount} to the Recycle Bin (recoverable)";

    public string ArchiveBreakdown => ArchiveCount == 0
        ? "No archive moves"
        : $"{ArchiveCount} moved to the archive directory";

    public string PermanentBreakdown => $"{PermanentDeleteCount} permanently deleted (not recoverable)";

    public string CoveredNestedText => CoveredNestedCount == 0
        ? string.Empty
        : CoveredNestedCount == 1
            ? "1 nested finding is counted in the action of the outer folder that contains it and is handled with that folder, not processed separately."
            : $"{CoveredNestedCount:N0} nested findings are counted in the action of the outer folders that contain them and are handled with those folders, not processed separately.";

    public bool HasCoveredNested => CoveredNestedCount > 0;

    public bool HasArchiveActions => ArchiveCount > 0;

    public string ArchiveDirectory => _confirmation.ArchiveDirectory ?? "Not configured";

    public string ArchiveValidationError => _confirmation.ArchiveValidationError ?? string.Empty;

    public bool HasArchiveValidationError => !string.IsNullOrWhiteSpace(_confirmation.ArchiveValidationError);

    public string SpaceNote => _confirmation.SpaceNote ?? string.Empty;

    public bool HasSpaceNote => !string.IsNullOrWhiteSpace(_confirmation.SpaceNote);

    public bool RequiresPermanentAcknowledgment => _confirmation.RequiresPermanentAcknowledgment;

    public IReadOnlyList<string> Warnings => _confirmation.Warnings;

    public bool HasWarnings => _confirmation.Warnings.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    private bool _permanentAcknowledged;

    public bool CanConfirm =>
        (ArchiveCount == 0 || !HasArchiveValidationError)
        && (!RequiresPermanentAcknowledgment || PermanentAcknowledged);
}
