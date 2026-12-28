namespace DevCleaner.Domain;

/// <summary>
/// Permanently deletes a folder or file. Only called for an opt-in decision with a separate
/// acknowledgment; there is no application-level undo.
/// </summary>
public interface IPermanentDeletionService
{
    /// <summary>Permanently deletes the given folder or file; failures are reported, never thrown.</summary>
    OperationResult DeletePermanently(string path);
}
