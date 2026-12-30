using System.IO;
using System.IO.Enumeration;
using System.Security;
using DevCleaner.Domain;

namespace DevCleaner.Infrastructure;

/// <summary>
/// The cleanup walk that revalidates a candidate folder immediately before an action: same visit order,
/// same protection rules and same detail strings as the measuring walk, without classifying output evidence.
/// </summary>
internal static class DirectoryTreeVerifier
{
    internal static DirectoryMeasure VerifyDirectory(
        string path,
        ProtectedContentCheck check,
        CancellationToken cancellationToken)
    {
        var normalized = PathText.Normalize(path);
        var state = new DirectoryChecks.MeasureState();
        var stack = new Stack<string>();
        stack.Push(normalized);
        var first = true;

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directoryPath = stack.Pop();
            if (!DirectoryChecks.TryPrepareDirectory(directoryPath, first, state, out _))
            {
                first = false;
                continue;
            }

            try
            {
                var subdirectories = CollectVerifyEntries(directoryPath, check, state, cancellationToken);
                if (subdirectories is not null)
                {
                    foreach (var directory in subdirectories)
                    {
                        ProcessVerifySubdirectory(directory, state, stack);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                DirectoryChecks.RecordAccessFailure(state, ex.Message, first);
            }

            first = false;
        }

        return state.ToMeasure();
    }

    private static List<DirectoryChecks.PendingDirectory>? CollectVerifyEntries(
        string directoryPath,
        ProtectedContentCheck check,
        DirectoryChecks.MeasureState state,
        CancellationToken cancellationToken)
    {
        List<DirectoryChecks.PendingDirectory>? subdirectories = null;
        var entries = new FileSystemEnumerable<bool>(
            directoryPath,
            (ref FileSystemEntry entry) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.IsDirectory)
                {
                    (subdirectories ??= []).Add(new DirectoryChecks.PendingDirectory(
                        entry.ToFullPath().ToString(),
                        entry.FileName.ToString(),
                        (entry.Attributes & FileAttributes.ReparsePoint) != 0));
                }
                else
                {
                    ProcessVerifyFile(ref entry, check, state);
                }

                return false;
            },
            DirectoryChecks.ImmediateEntries);
        foreach (var _ in entries)
        {
        }

        return subdirectories;
    }

    private static void ProcessVerifyFile(
        ref FileSystemEntry entry,
        ProtectedContentCheck check,
        DirectoryChecks.MeasureState state)
    {
        var protectedDescription = DescribeVerifyProtectedFile(entry.FileName, check);
        if (protectedDescription is not null && !state.ContainsProtectedContent)
        {
            state.ContainsProtectedContent = true;
            state.ProtectedContentDetail = $"{protectedDescription} at '{entry.ToFullPath().ToString()}'";
        }

        try
        {
            var length = entry.Length;
            state.SizeBytes += length;
            state.FileCount++;
            var lastWrite = entry.LastWriteTimeUtc.UtcDateTime;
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

    private static void ProcessVerifySubdirectory(
        DirectoryChecks.PendingDirectory child,
        DirectoryChecks.MeasureState state,
        Stack<string> stack)
    {
        if (child.IsReparsePoint)
        {
            state.ContainsReparsePoint = true;
            state.ReparsePointDetail ??= $"reparse point '{child.FullPath}'";
            return;
        }

        var protectedDescription = ProtectedContentPolicy.DescribeProtectedDirectory(child.Name);
        if (protectedDescription is not null)
        {
            if (!state.ContainsProtectedContent)
            {
                state.ContainsProtectedContent = true;
                state.ProtectedContentDetail = $"{protectedDescription} at '{child.FullPath}'";
            }

            return;
        }

        stack.Push(child.FullPath);
    }

    private static string? DescribeVerifyProtectedFile(ReadOnlySpan<char> fileName, ProtectedContentCheck check)
    {
        var trimmed = fileName.Trim();
        if (trimmed.IsEmpty
            || trimmed.Contains('\\')
            || trimmed.Contains('/')
            || (trimmed.Length == 1 && trimmed[0] == '.')
            || (trimmed.Length == 2 && trimmed[0] == '.' && trimmed[1] == '.'))
        {
            return ProtectedContentPolicy.DescribeProtectedFile(fileName.ToString(), check);
        }

        if (DirectoryChecks.IsVersionControlName(trimmed))
        {
            return ProtectedContentPolicy.DescribeProtectedFile(fileName.ToString(), check);
        }

        if (check is ProtectedContentCheck.GeneratedOutput or ProtectedContentCheck.PackageContent)
        {
            return null;
        }

        var extension = DirectoryChecks.GetNameExtension(trimmed);
        if (extension.IsEmpty || !DirectoryChecks.ProtectedFileExtensions.Contains(extension))
        {
            return null;
        }

        return ProtectedContentPolicy.DescribeProtectedFile(fileName.ToString(), check);
    }
}
