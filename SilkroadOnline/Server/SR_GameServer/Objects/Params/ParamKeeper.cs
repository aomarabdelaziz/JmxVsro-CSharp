using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.Params;

/// <summary>The calls of the parameter keeper into the character that owns it.</summary>
public interface IParamOwner
{
    /// <summary>CGObj::IsPC: the owner is a player (only a player is told of changed stats).</summary>
    bool IsPlayer { get; }

    /// <summary>CGObjChar::vf314: the walk / run speeds changed (0x30D0).</summary>
    void UpdateSpeed();

    /// <summary>CGObjChar::vf334: the stats of a player changed.</summary>
    void SendCharStats();
}

/// <summary>
/// The parameters of a character (CParamKeeper, 0x814 bytes, CGObjChar +0x1EC): a parameter by ID
/// (made from its definition when first used) and all of them in the order they were made.
/// </summary>
public sealed class ParamKeeper
{
    /// <summary>The first <see cref="Param.LinkKey"/>; the order of making is added to it.</summary>
    public const uint LinkKeyBase = 0xFFFF0000;

    // The place of each parameter in _order plus 1, 0 when it is not made (a byte per ID instead of a
    // reference: most characters use some 20 of the 512 IDs, and there are fewer than 255 definitions).
    private readonly byte[] _index = new byte[ParamID.Max];
    private readonly List<Param> _order = [];
    private IParamOwner? _owner;
    private bool _dirty;

    /// <summary>+810 a parameter changed since the last <see cref="Update"/>.</summary>
    public bool IsDirty => _dirty;

    /// <summary>The parameters in the order they were made.</summary>
    public IReadOnlyList<Param> Params => _order;

    /// <summary>sub_4B3450 (CGObjChar::vf212): the owner, not dirty.</summary>
    public void Init(IParamOwner owner)
    {
        _dirty = false;
        _owner = owner;
    }

    /// <summary>sub_4B3460 (CGObjChar::vf214): every parameter goes, the owner too.</summary>
    public void Reset()
    {
        foreach (Param param in _order)
            _index[param.ID] = 0;
        _order.Clear();
        _dirty = false;
        _owner = null;
    }

    /// <summary>sub_4B3510: sets the modifier of the key in the category of the parameter.</summary>
    public void Set(ushort wID, ParamCategory kind, uint dwKey, float fValue)
    {
        GetParam(wID)?.SetModifier(kind, dwKey, fValue);
        _dirty = true;
    }

    /// <summary>sub_4B3540: links the target parameter to the parameter (its category <paramref name="kind"/>).</summary>
    public void Link(ushort wID, ushort wTargetID, ParamCategory kind)
    {
        Param? param = GetParam(wID);
        Param? target = GetParam(wTargetID);
        if (param != null && target != null)
            param.AddLink(target, kind);
    }

    /// <summary>
    /// sub_4B3570: drops the modifiers of the key from the parameter (asserted to exist). A changed
    /// speed (0x17 / 0x18, a key other than 6) updates the speeds; a change tells a player owner
    /// its stats.
    /// </summary>
    public void Remove(ushort wID, uint dwKey)
    {
        if (wID >= ParamID.Max)
        {
            Diagnostics.AssertFail("CParamKeeper::Remove: ID");
            return;
        }
        if (Find(wID) is not { } param)
        {
            Diagnostics.AssertFail("CParamKeeper::Remove: no parameter");
            return;
        }
        bool bRemoved = param.Remove(dwKey);
        if (dwKey != 6 && (wID == ParamID.RunSpeed || wID == ParamID.WalkSpeed))
        {
            if (!bRemoved)
            {
                _dirty = true;
                return;
            }
            _owner?.UpdateSpeed();
        }
        if (bRemoved && _owner is { IsPlayer: true } owner)
            owner.SendCharStats();
        _dirty = true;
    }

    /// <summary>sub_4B3600: drops the modifiers of the key from every parameter.</summary>
    public void RemoveFromAll(uint dwKey)
    {
        foreach (Param param in _order)
            param.Remove(dwKey);
        _dirty = true;
    }

    /// <summary>
    /// sub_4B3660: drops the modifiers of the key from every parameter, then updates the speeds when
    /// one of them changed (a key other than 6) and tells a player owner its stats once.
    /// </summary>
    public void RemoveFromAllAndNotify(uint dwKey)
    {
        bool bChanged = false, bSpeedChanged = false;
        foreach (Param param in _order)
        {
            bool bRemoved = param.Remove(dwKey);
            if (dwKey != 6 && (param.ID == ParamID.WalkSpeed || param.ID == ParamID.RunSpeed))
            {
                if (!bRemoved)
                    continue;
                bSpeedChanged = true;
            }
            bChanged |= bRemoved;
        }
        if (bSpeedChanged)
            _owner?.UpdateSpeed();
        if (bChanged && _owner is { IsPlayer: true } owner)
            owner.SendCharStats();
        _dirty = true;
    }

    /// <summary>sub_4B3740 (CGObjChar::GetRefParam): the value of the parameter (made when needed).</summary>
    public float GetValue(ushort wID)
    {
        if (wID >= ParamID.Max)
        {
            Diagnostics.AssertFail("CParamKeeper::GetValue: ID");
            return 0f;
        }
        return GetParam(wID)?.Value ?? 0f;
    }

    /// <summary>
    /// sub_4B3780: computes every parameter again when one changed. (The original drops and logs
    /// NULL entries of its list; the list here holds none.)
    /// </summary>
    public void Update()
    {
        if (!_dirty)
            return;
        foreach (Param param in _order)
            param.Calc();
        _dirty = false;
    }

    /// <summary>sub_4B3830: the base modifier of the key, 0 without the parameter.</summary>
    public float GetBaseModifier(ushort wID, uint dwKey) => Find(wID)?.GetBaseModifier(dwKey) ?? 0f;

    /// <summary>The parameter of the ID when it was made, null otherwise.</summary>
    public Param? Find(ushort wID) => wID < ParamID.Max && _index[wID] is > 0 and var n ? _order[n - 1] : null;

    /// <summary>
    /// sub_4B3850: the parameter of the ID, made from its definition when it is not there yet; an
    /// unknown ID asserts (null). Not in the original: an ID of 0x200 or more asserts here, where
    /// the original's Set and Link index past the table.
    /// </summary>
    private Param? GetParam(ushort wID)
    {
        if (wID >= ParamID.Max)
        {
            Diagnostics.AssertFail("CParamKeeper::GetParam: ID");
            return null;
        }
        if (Find(wID) is { } param)
            return param;
        if (!ParamDefs.TryGet(wID, out ParamDef def))
        {
            Diagnostics.AssertFail("CParamKeeper::GetParam: unknown ID");
            return null;
        }
        param = new Param(wID, LinkKeyBase + (uint)_order.Count, def.Min, def.Max, def.Base, def.Neutral);
        _order.Add(param);
        _index[wID] = checked((byte)_order.Count);
        return param;
    }
}
