using System.Collections.ObjectModel;

namespace DevCleaner.UI.ViewModels;

/// <summary>
/// The shared "replace the matching item or append, then select and reload its fields" step that both
/// rule editors repeat, keeping the suppress-selection guard around the collection mutation.
/// </summary>
public static class EditorCollection
{
    public static void ReplaceAndSelect<TItem>(
        ObservableCollection<TItem> items,
        TItem item,
        Func<TItem, string> idOf,
        Action<bool> setSuppressSelectionChanged,
        Action<TItem> select,
        Action<TItem> loadFields)
    {
        var index = -1;
        for (var i = 0; i < items.Count; i++)
        {
            if (string.Equals(idOf(items[i]), idOf(item), StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        setSuppressSelectionChanged(true);
        try
        {
            if (index >= 0)
            {
                items[index] = item;
            }
            else
            {
                items.Add(item);
            }

            select(item);
        }
        finally
        {
            setSuppressSelectionChanged(false);
        }

        loadFields(item);
    }
}
