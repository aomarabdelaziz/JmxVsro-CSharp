using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Objects.Relations;

/// <summary>
/// One relation of a character (CGObjRelation, a CObserver of 0x1C bytes, GObjRelationMgr.h): the
/// character that owns it observes the publisher of another character (its selected target, for
/// relation 0 of a player) with a notice mask and a range.
/// </summary>
public sealed class ObjectRelation
{
    internal ObjectRelation(CharacterObject owner) => Owner = owner;

    /// <summary>m_pOwner: the character that observes.</summary>
    public CharacterObject Owner { get; }
    /// <summary>m_pPublisher's owner: the observed character, null while the relation observes nothing.</summary>
    public CharacterObject? Target { get; private set; }
    /// <summary>m_dwMask: the notice bits the owner hears (2: the vital changes).</summary>
    public uint Mask { get; private set; }
    /// <summary>m_nRange: the distance past which the relation leaves (-1: none).</summary>
    public int Range { get; private set; } = -1;
    /// <summary>m_dw10: 1 for a skill relation of the manager's set (CGObjRelationMgr::NewRelation).</summary>
    public bool IsSkillRelation { get; internal set; }

    /// <summary>
    /// CGObjRelation::Observe (sub_4F9A90): the mask and the range are kept; a target other than
    /// the owner itself is observed (the old target is left first, with argument 0).
    /// </summary>
    public void Observe(CharacterObject target, uint dwMask, int nRange)
    {
        Mask = dwMask;
        Range = nRange;
        if (Owner == target)
            return;
        Detach(0);
        target.Relations.AddObserver(this);
    }

    /// <summary>
    /// CGObjRelation::Detach (vf01, 0x432d50): the observed character hears that the observer
    /// leaves (OnRelationDetached, a no-op for every character), then the relation leaves its publisher.
    /// </summary>
    public void Detach(uint dwArg)
    {
        _ = dwArg;
        if (Target is not { } target)
            return;
        target.Relations.RemoveObserver(this);
        Target = null;
    }

    /// <summary>CGObjRelation::OnNotify (vf02, 0x432d20): the bits of the mask go to the owner (CGObjChar::OnRelationNotify).</summary>
    internal void OnNotify(CharacterObject source, uint dwFlags)
    {
        uint dwBits = dwFlags & Mask;
        if (dwBits != 0)
            Owner.OnRelationNotify(source, dwBits);
    }

    internal void SetTarget(CharacterObject? target) => Target = target;
}

/// <summary>
/// The relations of a character (CGObjRelationMgr, GObjRelationMgr.cpp, a member of CGObjChar):
/// the player's own relations (7, relation 0 is the selected target) and the publisher whose
/// observers are the relations of the characters that observe this one.
/// </summary>
/// <remarks>
/// Deviation: the observers of the publisher are a list in the order they came; the original's
/// set is ordered by the relations' addresses (heap order), which is not reproducible; so is
/// the set of the skill relations (m_set2C, the 'hntp' links), kept as a list in the order they
/// were made.
/// </remarks>
public sealed class RelationManager
{
    /// <summary>The relations of a player (CGObjRelationMgr::Init resizes the vector to 7).</summary>
    public const int PlayerRelations = 7;

    private readonly CharacterObject _owner;
    private readonly ObjectRelation[] _relations;
    private readonly List<ObjectRelation> _observers = [];
    private readonly List<ObjectRelation> _skillRelations = [];

    /// <summary>CGObjRelationMgr::Init (sub_432F00): a player gets its 7 relations, other characters none.</summary>
    public RelationManager(CharacterObject owner)
    {
        _owner = owner;
        if (owner is PlayerCharacter)
        {
            _relations = new ObjectRelation[PlayerRelations];
            for (int i = 0; i < _relations.Length; ++i)
                _relations[i] = new ObjectRelation(owner);
        }
        else
        {
            _relations = [];
        }
    }

    /// <summary>The relations of the publisher's observers (the characters that observe this one).</summary>
    public IReadOnlyList<ObjectRelation> Observers => _observers;

    /// <summary>The character's own relations (none for a character that is not a player).</summary>
    public int Count => _relations.Length;

    /// <summary>
    /// CGObjRelationMgr::GetRelation (sub_432BD0): the relation of the index; asserted without
    /// relations, null (asserted) out of range.
    /// </summary>
    public ObjectRelation? GetRelation(int nIndex)
    {
        if (_relations.Length == 0)
            Util.Diagnostics.AssertFail("CGObjRelationMgr::GetRelation: no relations");
        if ((uint)nIndex < (uint)_relations.Length)
            return _relations[nIndex];
        Util.Diagnostics.AssertFail("CGObjRelationMgr::GetRelation: index " + nIndex);
        return null;
    }

    /// <summary>CGObjRelationMgr::DetachFirst (sub_432B50): the first relation leaves; asserted without one.</summary>
    public void DetachFirst(uint dwArg)
    {
        if (_relations.Length == 0)
        {
            Util.Diagnostics.AssertFail("CGObjRelationMgr::DetachFirst: no relations");
            Util.Diagnostics.AssertFail("CGObjRelationMgr::DetachFirst: no relations");
            return;
        }
        _relations[0].Detach(dwArg);
    }

    /// <summary>
    /// CGObjChar::GetFirstTarget (sub_5165F0): the character the first relation observes (the
    /// selected target), null when it observes none. The original asserts twice and crashes for a
    /// character without relations; the port asserts and answers null.
    /// </summary>
    public CharacterObject? FirstTarget
    {
        get
        {
            if (_relations.Length == 0)
            {
                Util.Diagnostics.AssertFail("CGObjChar::GetFirstTarget: no relations");
                return null;
            }
            return _relations[0].Target;
        }
    }

    /// <summary>CGObjRelationMgr::HasObserver (sub_4DD5D0): the publisher's observers hold the relation.</summary>
    public bool HasObserver(ObjectRelation? relation) => relation != null && _observers.Contains(relation);

    /// <summary>CPublisher::AddObserver (sub_4F9A30): a relation not observing yet observes the character.</summary>
    internal void AddObserver(ObjectRelation relation)
    {
        if (_observers.Contains(relation))
            return;
        relation.SetTarget(_owner);
        _observers.Add(relation);
    }

    internal void RemoveObserver(ObjectRelation relation) => _observers.Remove(relation);

    /// <summary>
    /// CPublisher::DetachAll (sub_432A10): every observer leaves (each one detaches itself).
    /// </summary>
    public void DetachAllObservers(uint dwArg)
    {
        while (_observers.Count > 0)
            _observers[0].Detach(dwArg);
    }

    /// <summary>
    /// CGObjRelationMgr::Notify (sub_433270): every observer hears of the change. With bit 0 (the
    /// character changed its block) an observer beyond its range leaves instead (argument 1),
    /// and afterwards the first own relation leaves when its target is beyond its range.
    /// </summary>
    public void Notify(uint dwFlags)
    {
        for (int i = 0; i < _observers.Count;)
        {
            ObjectRelation relation = _observers[i];
            if ((dwFlags & 1) != 0 && relation.Range != -1 && Distance(_owner, relation.Owner) > (uint)relation.Range)
            {
                relation.Detach(1);
                if (_observers.Contains(relation))
                    Util.Diagnostics.AssertFail("CGObjRelationMgr::Notify: still observing");
                continue;
            }
            relation.OnNotify(_owner, dwFlags);
            ++i;
        }
        if ((dwFlags & 1) == 0 || _relations.Length == 0)
            return;
        ObjectRelation first = _relations[0];
        if (first.Range == -1 || first.Target is not { } target)
            return;
        if (!(Distance(_owner, target) > (uint)first.Range))
            return;
        DetachFirst(1);
    }

    /// <summary>
    /// CGObjRelationMgr::Release (sub_432F90): every own relation, every observer and every skill
    /// relation leaves (the skill relations are forgotten).
    /// </summary>
    public void Release()
    {
        foreach (ObjectRelation relation in _relations)
            relation.Detach(0);
        DetachAllObservers(0);
        foreach (ObjectRelation relation in _skillRelations)
            relation.Detach(0);
        _skillRelations.Clear();
    }

    /// <summary>The skill relations (m_set2C) of the manager.</summary>
    public IReadOnlyList<ObjectRelation> SkillRelations => _skillRelations;

    /// <summary>
    /// CGObjRelationMgr::NewRelation (sub_5872C0, skill\SkillGlobal.cpp): a new relation of the
    /// owner marked as a skill relation (m_dw10 1) in the manager's set.
    /// </summary>
    public ObjectRelation NewRelation()
    {
        ObjectRelation relation = new(_owner) { IsSkillRelation = true };
        _skillRelations.Add(relation);
        return relation;
    }

    /// <summary>
    /// CGObjRelationMgr::ReleaseRelation (sub_5826B0): a relation that is not a skill relation only
    /// leaves; a skill relation leaves the set too (asserted when it is not in it).
    /// </summary>
    /// <remarks>Null (a link that never got its relation) does nothing; the original would read through it.</remarks>
    public void ReleaseRelation(ObjectRelation? relation)
    {
        if (relation == null)
            return;
        if (!relation.IsSkillRelation)
        {
            relation.Detach(0);
            return;
        }
        int nAt = _skillRelations.IndexOf(relation);
        if (nAt < 0)
        {
            Util.Diagnostics.AssertFail("CGObjRelationMgr::ReleaseRelation: not in the set");
            return;
        }
        relation.Detach(0);
        _skillRelations.RemoveAt(nAt);
    }

    // CGObj::GetOffsetTo with the length as the original's double.
    private static double Distance(CharacterObject from, CharacterObject to)
    {
        System.Numerics.Vector3 offset = RegionId.Offset(to.Place.Position, to.Place.Region, from.Place.Position, from.Place.Region);
        float fSquare = offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
        return Math.Sqrt(fSquare);
    }
}
