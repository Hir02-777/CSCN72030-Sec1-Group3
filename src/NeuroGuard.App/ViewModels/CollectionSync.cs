using System.Collections.ObjectModel;

namespace NeuroGuard.App.ViewModels;

/// <summary>Updates a bound list in place, so a live table does not rebuild (and lose its scroll position) on every message.</summary>
public static class CollectionSync
{
    /// <summary>
    /// Makes <paramref name="rows"/> equal to <paramref name="desired"/> with removes and inserts only.
    /// Both lists must use the same ordering, which keeps the rows still wanted in order after the removes.
    /// </summary>
    public static void SyncTo<T>(this ObservableCollection<T> rows, IReadOnlyList<T> desired) where T : class
    {
        var keep = new HashSet<T>(desired, ReferenceEqualityComparer.Instance);
        for (var i = rows.Count - 1; i >= 0; i--)
            if (!keep.Contains(rows[i])) rows.RemoveAt(i);
        for (var i = 0; i < desired.Count; i++)
            if (i >= rows.Count || !ReferenceEquals(rows[i], desired[i])) rows.Insert(i, desired[i]);
    }
}
