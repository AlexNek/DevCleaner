using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>Display row for one of the largest files reported by investigation.</summary>
public sealed class LargestFileViewModel
{
    public LargestFileViewModel(FileEntryInfo file, DateTime nowUtc)
    {
        File = file;
        AgeText = DisplayFormat.Age(file.LastWriteUtc, nowUtc);
    }

    /// <summary>The underlying file entry.</summary>
    public FileEntryInfo File { get; }

    public string Name => File.Name;

    public string Path => File.Path;

    public string SizeText => DisplayFormat.Bytes(File.SizeBytes);

    public string AgeText { get; }

    public string LastWriteText => DisplayFormat.LocalTime(File.LastWriteUtc);
}
