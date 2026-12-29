namespace JmxVsro.ServerCommon.Reference;

/// <summary>
/// The std::multimap of the reference data: the rows of each key in insertion order (the order
/// <c>equal_range</c> gives). Lookups only: the game reads these tables by key, never in key order.
/// </summary>
public sealed class RefMultiMap<TKey, T> where TKey : notnull
{
    private readonly Dictionary<TKey, List<T>> _rows;

    internal RefMultiMap(IEqualityComparer<TKey>? comparer = null) => _rows = new Dictionary<TKey, List<T>>(comparer);

    /// <summary>The number of distinct keys.</summary>
    public int KeyCount => _rows.Count;

    /// <summary>The keys (in no particular order).</summary>
    public IEnumerable<TKey> Keys => _rows.Keys;

    /// <summary>The rows of a key (equal_range); empty for an unknown key.</summary>
    public IReadOnlyList<T> this[TKey key] => _rows.TryGetValue(key, out List<T>? rows) ? rows : [];

    public bool ContainsKey(TKey key) => _rows.ContainsKey(key);

    internal void Add(TKey key, T row)
    {
        if (!_rows.TryGetValue(key, out List<T>? rows))
        {
            rows = [];
            _rows.Add(key, rows);
        }
        rows.Add(row);
    }

    internal void Clear() => _rows.Clear();
}
