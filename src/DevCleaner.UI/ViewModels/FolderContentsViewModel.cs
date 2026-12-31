using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevCleaner.Application;
using DevCleaner.Domain;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The content browser of an investigation: the folder entries grid, the largest-files grid, the current
/// path with its navigation, and the shell open actions — reading the folder root through the parent's
/// selector so a re-excluded finding reloads it. Never follows reparse points.
/// </summary>
public sealed partial class FolderContentsViewModel : ObservableObject
{
    private const int LargestFileLimit = 50;
    private readonly InvestigateHandler _handler;
    private readonly Func<string> _rootPathSelector;
    private CancellationTokenSource? _contentsCancellation;

    public FolderContentsViewModel(InvestigateHandler handler, Func<string> rootPathSelector)
    {
        _handler = handler;
        _rootPathSelector = rootPathSelector;
        _currentPath = rootPathSelector();
    }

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

    public bool CanGoUp => PathText.IsWithin(_rootPathSelector(), CurrentPath);

    public Task LoadAsync() => LoadContentsAsync(_rootPathSelector());

    public void ResetToRoot() => _ = LoadContentsAsync(_rootPathSelector());

    [RelayCommand]
    private async Task GoUpAsync()
    {
        if (!CanGoUp)
        {
            return;
        }

        var parent = PathText.GetParent(CurrentPath);
        if (parent is null || !PathText.IsSameOrWithin(_rootPathSelector(), parent))
        {
            return;
        }

        await LoadContentsAsync(parent).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        var target = PathText.IsSameOrWithin(_rootPathSelector(), CurrentPath) ? CurrentPath : _rootPathSelector();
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
            var files = await Task.Run(() => _handler.GetLargestFiles(_rootPathSelector(), LargestFileLimit, CancellationToken.None))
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

        RunShell(() => _handler.OpenFile(path), "Could not open file");
    }

    [RelayCommand]
    private void OpenContainingFolder(string? path)
    {
        var target = string.IsNullOrWhiteSpace(path) ? CurrentPath : path;
        RunShell(() => _handler.OpenContainingFolder(target), "Could not open folder");
    }

    private void RunShell(Action action, string failurePrefix)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            EntriesStatus = $"{failurePrefix}: {ex.Message}";
        }
    }

    private async Task LoadContentsAsync(string path)
    {
        var cancellation = BeginLoad();
        try
        {
            var result = await Task.Run(() => _handler.GetContents(path, cancellation.Token), cancellation.Token)
                .ConfigureAwait(true);
            if (!cancellation.IsCancellationRequested)
            {
                ApplyContent(result);
            }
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

    private CancellationTokenSource BeginLoad()
    {
        _contentsCancellation?.Cancel();
        _contentsCancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        _contentsCancellation = cancellation;
        IsLoadingContents = true;
        EntriesStatus = "Loading…";
        return cancellation;
    }

    private void ApplyContent(FolderContentsResult result)
    {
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
}
