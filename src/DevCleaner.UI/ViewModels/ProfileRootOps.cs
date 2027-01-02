using DevCleaner.UI.Services;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The root and archive edits behind <see cref="ProfileEditorViewModel"/>'s sidebar commands: adding and
/// removing scan roots through the fields, persisting each change while keeping its status message, and
/// browsing for the archive directory.
/// </summary>
public sealed class ProfileRootOps(ProfileEditorViewModel owner, IDialogService dialogs)
{
    public async Task AddRootAsync()
    {
        var picked = dialogs.PickFolder();
        if (picked is null) return;

        // Capture the profile this click belongs to and queue the mutation together with its persistence, so a
        // transition that starts while the write is held cannot reload the fields onto a different profile and
        // drop the addition.
        var profileId = owner.CurrentProfile()?.Id;
        if (profileId is null) return;
        await owner.MutateRootsAndSaveAsync(profileId, () =>
        {
            if (!owner.Fields.AddRootPath(picked)) return (false, null);
            return (true, owner.Fields.StatusMessage);
        }).ConfigureAwait(true);
    }

    public async Task RemoveRootAsync(RootItemViewModel? root)
    {
        if (root is null) return;

        var profileId = owner.CurrentProfile()?.Id;
        if (profileId is null) return;
        await owner.MutateRootsAndSaveAsync(profileId, () =>
        {
            if (!owner.Fields.Roots.Remove(root)) return (false, null);
            return (true, $"Removed root '{root.Path}' from the profile.");
        }).ConfigureAwait(true);
    }

    public void BrowseArchive()
    {
        var picked = dialogs.PickFolder(string.IsNullOrWhiteSpace(owner.Fields.ArchiveDirectory) ? null : owner.Fields.ArchiveDirectory);
        if (picked is not null)
        {
            owner.Fields.ArchiveDirectory = picked;
        }
    }
}
