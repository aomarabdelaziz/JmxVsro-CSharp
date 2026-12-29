namespace JmxVsro.NavMesh.Loading;

/// <summary>
/// A reference-counted mesh cache with a list of the unused meshes (C++ <c>CRegionMeshCache</c> /
/// <c>CNavObjMeshCache</c>). A mesh is loaded on its first <see cref="Acquire"/>; a mesh nobody uses
/// goes to the unused list, and the oldest unused meshes are unloaded once the list reaches
/// <c>maxUnused</c> (so at most <c>maxUnused - 1</c> are kept). Without a limit a mesh is unloaded at once.
/// </summary>
internal sealed class MeshCache<TKey, TMesh>
    where TKey : notnull
    where TMesh : class
{
    private readonly Dictionary<TKey, Entry> _entries = [];
    private readonly LinkedList<TKey> _unused = new();
    private readonly Func<TKey, TMesh?> _load;
    private readonly Action<TMesh> _unload;
    private readonly int _maxUnused;
    private readonly IComparer<TKey> _order;

    /// <param name="order">The key order of <see cref="InKeyOrder"/> and <see cref="Clear"/> (ordinal for names).</param>
    public MeshCache(Func<TKey, TMesh?> load, Action<TMesh> unload, int maxUnused, IComparer<TKey>? order = null)
    {
        _load = load;
        _unload = unload;
        _maxUnused = maxUnused;
        _order = order ?? Comparer<TKey>.Default;
    }

    public int Count => _entries.Count;
    public int UnusedCount => _unused.Count;

    /// <summary>The loaded mesh of the key, or null.</summary>
    public TMesh? Find(TKey key) => _entries.TryGetValue(key, out Entry? entry) ? entry.Mesh : null;

    /// <summary>One more user of the mesh (loaded when it is not; null when the load fails).</summary>
    public TMesh? Acquire(TKey key)
    {
        if (!_entries.TryGetValue(key, out Entry? entry))
        {
            TMesh? mesh = _load(key);
            if (mesh is null)
                return null;
            _entries.Add(key, new Entry(mesh) { References = 1 });
            return mesh;
        }
        if (entry.References == 0 && entry.UnusedNode is not null)
        {
            _unused.Remove(entry.UnusedNode);
            entry.UnusedNode = null;
        }
        entry.References++;
        return entry.Mesh;
    }

    /// <summary>
    /// One user less; the users left. The original dereferences a missing key (here -1) and lowers the
    /// count of an entry its own release evicted (here 0).
    /// </summary>
    public int Release(TKey key)
    {
        if (!_entries.TryGetValue(key, out Entry? entry))
            return -1;
        if (_maxUnused != 0)
        {
            if (entry.References == 1)
            {
                entry.UnusedNode = _unused.AddLast(key);
                while (_unused.Count >= _maxUnused)
                {
                    TKey oldest = _unused.First!.Value;
                    _unused.RemoveFirst();
                    if (_entries.Remove(oldest, out Entry? evicted))
                    {
                        evicted.UnusedNode = null;
                        _unload(evicted.Mesh);
                        if (ReferenceEquals(evicted, entry))
                            return 0;
                    }
                }
            }
            return --entry.References;
        }
        if (entry.References == 1)
        {
            _unload(entry.Mesh);
            _entries.Remove(key);
            return 0;
        }
        return --entry.References;
    }

    /// <summary>Unloads every unused mesh, oldest first.</summary>
    public void FlushUnused()
    {
        while (_unused.First is { } node)
        {
            _unused.RemoveFirst();
            if (_entries.Remove(node.Value, out Entry? entry))
                _unload(entry.Mesh);
        }
    }

    /// <summary><see cref="FlushUnused"/>, then unloads every mesh (in key order).</summary>
    public void Clear()
    {
        FlushUnused();
        foreach (TKey key in SortedKeys())
        {
            if (_entries.Remove(key, out Entry? entry))
                _unload(entry.Mesh);
        }
    }

    /// <summary>The loaded meshes in key order (the order of the original's std::map).</summary>
    public IEnumerable<TMesh> InKeyOrder()
    {
        foreach (TKey key in SortedKeys())
        {
            if (_entries.TryGetValue(key, out Entry? entry))
                yield return entry.Mesh;
        }
    }

    private TKey[] SortedKeys()
    {
        TKey[] keys = [.. _entries.Keys];
        Array.Sort(keys, _order);
        return keys;
    }

    private sealed class Entry(TMesh mesh)
    {
        public TMesh Mesh { get; } = mesh;
        public int References;
        public LinkedListNode<TKey>? UnusedNode;
    }
}
