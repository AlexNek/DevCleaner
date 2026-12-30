using System.IO;
using System.Security;
using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// Walks a folder tree keeping only the largest files seen: a bounded heap, largest-first ordering, and
/// no reparse points followed.
/// </summary>
internal static class LargestFileFinder
{
    internal static IReadOnlyList<FileEntryInfo> FindLargestFiles(
        string rootPath,
        int maxResults,
        CancellationToken cancellationToken)
    {
        if (maxResults <= 0)
        {
            return [];
        }

        var normalized = PathText.Normalize(rootPath);
        var heap = new PriorityQueue<FileEntryInfo, long>();
        var stack = new Stack<string>();
        stack.Push(normalized);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directoryPath = stack.Pop();
            try
            {
                var info = new DirectoryInfo(directoryPath);
                if (!info.Exists || DirectoryChecks.TryGetReparse(info))
                {
                    continue;
                }

                CollectEntries(info, heap, stack, maxResults, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                // Skip unreadable directory.
            }
        }

        return LargestFirst(heap, maxResults);
    }

    private static void CollectEntries(
        DirectoryInfo info,
        PriorityQueue<FileEntryInfo, long> heap,
        Stack<string> stack,
        int maxResults,
        CancellationToken cancellationToken)
    {
        foreach (var entry in info.EnumerateFileSystemInfos("*", DirectoryChecks.ImmediateEntries))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (entry is DirectoryInfo directory)
                {
                    if (!DirectoryChecks.TryGetReparse(directory))
                    {
                        stack.Push(directory.FullName);
                    }
                }
                else if (entry is FileInfo file)
                {
                    OfferCandidate(heap, new FileEntryInfo(file.FullName, file.Name, file.Length, file.LastWriteTimeUtc), maxResults);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Skip unreadable entry.
            }
        }
    }

    private static IReadOnlyList<FileEntryInfo> LargestFirst(PriorityQueue<FileEntryInfo, long> heap, int maxResults)
    {
        return heap.UnorderedItems
            .Select(item => item.Element)
            .OrderByDescending(file => file.SizeBytes)
            .ThenBy(file => file.Path, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults)
            .ToList();
    }

    private static void OfferCandidate(
        PriorityQueue<FileEntryInfo, long> heap,
        FileEntryInfo candidate,
        int maxResults)
    {
        if (heap.Count < maxResults)
        {
            heap.Enqueue(candidate, candidate.SizeBytes);
            return;
        }

        if (heap.TryPeek(out _, out var smallest) && candidate.SizeBytes > smallest)
        {
            heap.DequeueEnqueue(candidate, candidate.SizeBytes);
        }
    }
}
