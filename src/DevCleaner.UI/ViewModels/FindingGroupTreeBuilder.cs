namespace DevCleaner.UI.ViewModels;

/// <summary>
/// Builds the folder overview tree from the full findings list: a raw folder trie per root,
/// single-child chains compressed into one node and children sorted by total size descending.
/// </summary>
internal static class FindingGroupTreeBuilder
{
    private static readonly char[] Separators = ['\\', '/'];

    public static FindingGroupViewModel Build(
        IReadOnlyList<FindingRowViewModel> rows,
        string allTitle,
        Action<FindingGroupViewModel> onSelected)
    {
        var root = new RawNode(allTitle, string.Empty);
        foreach (var row in rows)
        {
            AddRow(root, row);
        }

        var all = ConvertNode(root, onSelected);
        foreach (var child in root.Children.Values)
        {
            var vm = ConvertChild(child, compress: false, onSelected);
            vm.Parent = all;
            all.Children.Add(vm);
        }

        all.RefreshRollups();
        SortChildren(all);
        return all;
    }

    private static void AddRow(RawNode root, FindingRowViewModel row)
    {
        var rootPath = NormalizeRoot(row.RootPath);
        var rootNode = root.GetOrAddChild(rootPath, rootPath);
        var underRoot = StartsWithRoot(row.Path, rootPath);
        var segments = (underRoot ? row.Path[rootPath.Length..] : row.Path)
            .Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        var node = rootNode;
        var fullPath = underRoot ? rootPath : string.Empty;
        foreach (var segment in segments)
        {
            fullPath = fullPath.Length == 0 ? segment : $"{fullPath}\\{segment}";
            node = node.GetOrAddChild(segment, fullPath);
        }

        node.DirectRows.Add(row);
    }

    private static string NormalizeRoot(string rootPath)
    {
        var trimmed = rootPath.Trim().TrimEnd('\\', '/');
        return trimmed.Length == 0 ? "(no root)" : trimmed;
    }

    private static bool StartsWithRoot(string path, string rootPath)
    {
        if (path.Equals(rootPath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return path.Length > rootPath.Length
            && path.StartsWith(rootPath, StringComparison.OrdinalIgnoreCase)
            && path[rootPath.Length] is '\\' or '/';
    }

    private static FindingGroupViewModel ConvertNode(RawNode raw, Action<FindingGroupViewModel> onSelected)
    {
        var node = new FindingGroupViewModel(raw.Name, raw.FullPath, onSelected);
        node.DirectRows.AddRange(raw.DirectRows);
        return node;
    }

    private static FindingGroupViewModel ConvertChild(
        RawNode raw,
        bool compress,
        Action<FindingGroupViewModel> onSelected)
    {
        var name = raw.Name;
        var fullPath = raw.FullPath;
        var current = raw;
        while (compress && current.DirectRows.Count == 0 && current.Children.Count == 1)
        {
            var only = current.Children.Values.First();
            name = $"{name}\\{only.Name}";
            fullPath = only.FullPath;
            current = only;
        }

        var node = new FindingGroupViewModel(name, fullPath, onSelected);
        node.DirectRows.AddRange(current.DirectRows);
        foreach (var child in current.Children.Values)
        {
            var vm = ConvertChild(child, compress: true, onSelected);
            vm.Parent = node;
            node.Children.Add(vm);
        }

        return node;
    }

    private static void SortChildren(FindingGroupViewModel node)
    {
        var sorted = node.Children
            .OrderByDescending(child => child.TotalSizeBytes)
            .ThenBy(child => child.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        for (var i = 0; i < sorted.Count; i++)
        {
            var index = node.Children.IndexOf(sorted[i]);
            if (index != i)
            {
                node.Children.Move(index, i);
            }
        }

        foreach (var child in node.Children)
        {
            SortChildren(child);
        }
    }

    private sealed class RawNode(string name, string fullPath)
    {
        public string Name { get; } = name;

        public string FullPath { get; } = fullPath;

        public Dictionary<string, RawNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<FindingRowViewModel> DirectRows { get; } = [];

        public RawNode GetOrAddChild(string key, string childFullPath)
        {
            if (!Children.TryGetValue(key, out var child))
            {
                child = new RawNode(key, childFullPath);
                Children[key] = child;
            }

            return child;
        }
    }
}
