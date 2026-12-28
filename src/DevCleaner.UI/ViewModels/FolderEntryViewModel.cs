using DevCleaner.Application;

namespace DevCleaner.UI.ViewModels;

/// <summary>Display row for one immediate entry in the investigation browser.</summary>
public sealed class FolderEntryViewModel
{
    public FolderEntryViewModel(FolderContentEntry entry, DateTime nowUtc)
    {
        Entry = entry;
        AgeText = DisplayFormat.Age(entry.LastWriteUtc, nowUtc);
    }

    /// <summary>The underlying folder content entry.</summary>
    public FolderContentEntry Entry { get; }

    public string Name => Entry.Name;

    public string Path => Entry.Path;

    public bool IsDirectory => Entry.IsDirectory;

    public bool IsReparsePoint => Entry.IsReparsePoint;

    public string KindText => Entry.IsDirectory
        ? Entry.IsReparsePoint ? "Folder (reparse point)" : "Folder"
        : "File";

    public string SizeText
    {
        get
        {
            if (Entry.IsReparsePoint)
            {
                return "—";
            }

            var size = DisplayFormat.Bytes(Entry.SizeBytes);
            return Entry.IsSizeIncomplete ? size + " (lower bound)" : size;
        }
    }

    public string FileCountText => Entry.FileCount?.ToString() ?? "—";

    public string AgeText { get; }

    public string LastWriteText => DisplayFormat.LocalTime(Entry.LastWriteUtc);
}
