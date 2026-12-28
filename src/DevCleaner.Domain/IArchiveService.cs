namespace DevCleaner.Domain;

/// <summary>
/// Moves a finding into the archive directory. The destination is checked atomically: an
/// existing destination is a collision skip, never an overwrite.
/// </summary>
public interface IArchiveService
{
    /// <summary>Moves the source folder or file to the destination; failures and collisions are returned.</summary>
    ArchiveMoveResult Move(string sourcePath, string destinationPath);
}
