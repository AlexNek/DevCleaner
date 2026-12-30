using System.IO;
using System.Security;
using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// The scan's measuring walk: totals the size, file count and last-write of a candidate folder,
/// classifies its files as build output, and records protected content and reparse points without
/// ever following them.
/// </summary>
internal static class DirectoryTreeMeasurer
{
    internal static DirectoryMeasure MeasureDirectory(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken,
        IReadOnlySet<string>? excludedDirectories = null)
    {
        var normalized = PathText.Normalize(path);
        var exclusions = DirectoryChecks.NormalizeExclusions(excludedDirectories);
        var state = new DirectoryChecks.MeasureState();
        var stack = new Stack<string>();
        stack.Push(normalized);
        var first = true;

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directoryPath = stack.Pop();
            if (!DirectoryChecks.TryPrepareDirectory(directoryPath, first, state, out var info))
            {
                first = false;
                continue;
            }

            WalkDirectory(info, check, state, stack, exclusions, first, cancellationToken);
            first = false;
        }

        return state.ToMeasure();
    }

    private static void WalkDirectory(
        DirectoryInfo info,
        ProtectedContentCheck check,
        DirectoryChecks.MeasureState state,
        Stack<string> stack,
        IReadOnlySet<string>? exclusions,
        bool isRoot,
        CancellationToken cancellationToken)
    {
        try
        {
            List<DirectoryInfo>? subdirectories = null;
            foreach (var entry in info.EnumerateFileSystemInfos("*", DirectoryChecks.ImmediateEntries))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry is DirectoryInfo directory)
                {
                    (subdirectories ??= []).Add(directory);
                }
                else if (entry is FileInfo file)
                {
                    ProcessFile(file, check, state);
                }
            }

            if (subdirectories is not null)
            {
                foreach (var directory in subdirectories)
                {
                    ProcessSubdirectory(directory, state, stack, exclusions);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            DirectoryChecks.RecordAccessFailure(state, ex.Message, isRoot);
        }
    }

    private static void ProcessFile(FileInfo file, ProtectedContentCheck check, DirectoryChecks.MeasureState state)
    {
        state.AddEvidence(file.Name);
        var protectedDescription = ProtectedContentPolicy.DescribeProtectedFile(file.Name, check);
        if (protectedDescription is not null && !state.ContainsProtectedContent)
        {
            state.ContainsProtectedContent = true;
            state.ProtectedContentDetail = $"{protectedDescription} at '{file.FullName}'";
        }

        try
        {
            var length = file.Length;
            state.SizeBytes += length;
            state.FileCount++;
            var lastWrite = file.LastWriteTimeUtc;
            if (state.LastWriteUtc is null || lastWrite > state.LastWriteUtc)
            {
                state.LastWriteUtc = lastWrite;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            state.IsIncomplete = true;
            state.ErrorReason ??= ex.Message;
        }
    }

    private static void ProcessSubdirectory(
        DirectoryInfo child,
        DirectoryChecks.MeasureState state,
        Stack<string> stack,
        IReadOnlySet<string>? excludedDirectories)
    {
        if (excludedDirectories is not null && excludedDirectories.Contains(child.FullName))
        {
            return;
        }

        bool isReparse;
        try
        {
            isReparse = DirectoryChecks.TryGetReparse(child);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            state.IsIncomplete = true;
            state.ErrorReason ??= ex.Message;
            return;
        }

        if (isReparse)
        {
            state.ContainsReparsePoint = true;
            state.ReparsePointDetail ??= $"reparse point '{child.FullName}'";
            return;
        }

        var protectedDescription = ProtectedContentPolicy.DescribeProtectedDirectory(child.Name);
        if (protectedDescription is not null)
        {
            if (!state.ContainsProtectedContent)
            {
                state.ContainsProtectedContent = true;
                state.ProtectedContentDetail = $"{protectedDescription} at '{child.FullName}'";
            }

            return;
        }

        stack.Push(child.FullName);
    }
}
