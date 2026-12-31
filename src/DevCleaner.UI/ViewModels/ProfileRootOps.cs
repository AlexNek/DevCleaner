using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The root and archive edits behind <see cref="ProfileEditorViewModel"/>'s sidebar commands: adding and
/// removing scan roots through the fields, persisting each change while keeping its status message, and
/// browsing for the archive directory.
/// </summary>
public sealed class ProfileRootOps(ProfileEditorViewModel owner, IDialogService dialogs)
{
    public void AddRoot()
    {
        var picked = dialogs.PickFolder();
        if (picked is not null && owner.Fields.AddRootPath(picked))
        {
            SaveRootChange();
        }
    }

    public void RemoveRoot(RootItemViewModel? root)
    {
        if (root is not null && owner.Fields.Roots.Remove(root))
        {
            owner.Fields.StatusMessage = $"Removed root '{root.Path}' from the profile.";
            SaveRootChange();
        }
    }

    public void BrowseArchive()
    {
        var picked = dialogs.PickFolder(string.IsNullOrWhiteSpace(owner.Fields.ArchiveDirectory) ? null : owner.Fields.ArchiveDirectory);
        if (picked is not null)
        {
            owner.Fields.ArchiveDirectory = picked;
        }
    }

    /// <summary>Persists a root change made directly in the sidebar while keeping its status message.</summary>
    private void SaveRootChange()
    {
        var message = owner.Fields.StatusMessage;
        if (owner.SaveCurrent() is not null)
        {
            owner.Fields.StatusMessage = message;
        }
    }
}
