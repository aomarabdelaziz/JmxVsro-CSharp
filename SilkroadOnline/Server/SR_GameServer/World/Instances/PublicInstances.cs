using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.World.Instances;

/// <summary>
/// CPublicInstance (PublicInstance.cpp): the layer of a public instance world (a world with
/// m_dw3C 1) the shard manager opened, its key and its links to other public instances (the
/// fifth floor of Chin's tomb links "Chins_Floor6").
/// </summary>
public sealed class PublicInstance(uint dwKey)
{
    private readonly Dictionary<string, PublicInstance> _links = new(StringComparer.Ordinal);

    /// <summary>+34 / +36 the world (low WORD) and the layer (high WORD).</summary>
    public uint Key { get; } = dwKey;
    /// <summary>m_pWorld.</summary>
    public GameWorld? World { get; set; }
    /// <summary>m_pLayer.</summary>
    public GameWorldLayer? Layer { get; set; }

    /// <summary>CPublicInstance::LinkFloor6 (sub_6057B0): the link "Chins_Floor6"; a second one asserts.</summary>
    public bool LinkFloor6(PublicInstance to)
    {
        if (!_links.TryAdd("Chins_Floor6", to))
            Diagnostics.AssertFail("CPublicInstance::LinkFloor6: linked twice");
        return false;
    }

    /// <summary>CPublicInstance::FindLinked (sub_6059B0): "" or "this" is the instance itself, else the link (null without one).</summary>
    public PublicInstance? FindLinked(string name)
    {
        if (name.Length == 0 || name == "this")
            return this;
        return _links.GetValueOrDefault(name);
    }
}

/// <summary>
/// CPublicInstanceWorldMgr (PublicInstance.cpp, g_PublicInstanceWorldMgr): the public instances by
/// key and the layer each public world is bound to (the gate of Chin's tomb).
/// </summary>
/// <remarks>Deviation: an object of <see cref="GameWorldManager"/> instead of a global.</remarks>
public sealed class PublicInstanceManager
{
    private readonly SortedDictionary<uint, PublicInstance> _instances = [];
    private readonly SortedDictionary<ushort, ushort> _boundLayers = [];

    /// <summary>The instances by key.</summary>
    public IReadOnlyDictionary<uint, PublicInstance> Instances => _instances;
    /// <summary>The bound layer of each world.</summary>
    public IReadOnlyDictionary<ushort, ushort> BoundLayers => _boundLayers;

    /// <summary>CPublicInstanceWorldMgr::Clear (Game.cpp:502): the bound layers and every instance go.</summary>
    public void Clear()
    {
        _boundLayers.Clear();
        _instances.Clear();
    }

    /// <summary>sub_606C80 (Create): an instance of the key replaces one there.</summary>
    public PublicInstance Create(uint dwKey)
    {
        if (Find(dwKey) != null)
            Remove(dwKey);
        PublicInstance instance = new(dwKey);
        _instances.Add(dwKey, instance);
        return instance;
    }

    /// <summary>sub_606C10 (Find).</summary>
    public PublicInstance? Find(uint dwKey) => _instances.GetValueOrDefault(dwKey);

    /// <summary>sub_606D30 (Remove).</summary>
    public void Remove(uint dwKey) => _instances.Remove(dwKey);

    /// <summary>
    /// sub_606D80 (BindWorldLayer): the instance of the world / layer, when the world has no bound
    /// layer yet (it gets this one); otherwise asserted, null.
    /// </summary>
    public PublicInstance? BindWorldLayer(ushort wWorldID, ushort wLayerID)
    {
        if (wWorldID == 0xFFFF)
            Diagnostics.AssertFail("CPublicInstanceWorldMgr::BindWorldLayer: world 0xFFFF");
        if (Find(wWorldID | (uint)wLayerID << 16) is { } instance && !_boundLayers.ContainsKey(wWorldID))
        {
            _boundLayers.Add(wWorldID, wLayerID);
            return instance;
        }
        Diagnostics.AssertFail("CPublicInstanceWorldMgr::BindWorldLayer");
        return null;
    }

    /// <summary>sub_606E70 (GetBoundLayer): a world without one asserts.</summary>
    public bool GetBoundLayer(ushort wWorldID, out ushort wLayerID)
    {
        if (_boundLayers.TryGetValue(wWorldID, out wLayerID))
            return true;
        Diagnostics.AssertFail("CPublicInstanceWorldMgr::GetBoundLayer");
        return false;
    }

    /// <summary>sub_606E30 (CheckBoundLayer): the world is bound to the layer (else asserted).</summary>
    public bool CheckBoundLayer(ushort wWorldID, ushort wLayerID)
    {
        if (GetBoundLayer(wWorldID, out ushort wLayer) && wLayer == wLayerID)
            return true;
        Diagnostics.AssertFail("CPublicInstanceWorldMgr::CheckBoundLayer");
        return false;
    }

    /// <summary>sub_606EE0 (UnbindWorldLayer): the binding goes when it is that layer (else asserted).</summary>
    public bool UnbindWorldLayer(ushort wWorldID, ushort wLayerID)
    {
        if (CheckBoundLayer(wWorldID, wLayerID))
            return _boundLayers.Remove(wWorldID);
        Diagnostics.AssertFail("CPublicInstanceWorldMgr::UnbindWorldLayer");
        return false;
    }
}
