using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Relations;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Objects;

/// <summary>The result codes of <see cref="CharacterObject.FindTarget"/> (CGObjChar::FindTarget).</summary>
public static class FindTargetResult
{
    /// <summary>No object of the ID (or a player that hides outside the party).</summary>
    public const ushort NotFound = 0;
    /// <summary>Found and in range.</summary>
    public const ushort Ok = 1;
    /// <summary>A TypeID outside the filter, or a region that is not near.</summary>
    public const ushort Filtered = 3;
    /// <summary>Beyond the range of the target's kind.</summary>
    public const ushort TooFar = 4;
}

public abstract partial class CharacterObject
{
    private RelationManager? _relations;

    /// <summary>+m_RelationMgr: the relations of the character (made on first use, CGObjRelationMgr::Init).</summary>
    public RelationManager Relations => _relations ??= new RelationManager(this);

    /// <summary>
    /// CGObjChar::EndObserverMenus (GObjPC_MsgHandler.cpp:2947): every player observing the
    /// character whose life state is not 3 gets the menu end 0xB04B {1}; then every observer leaves
    /// the publisher (argument 2).
    /// </summary>
    public void EndObserverMenus()
    {
        if (_relations == null)
            return;
        foreach (ObjectRelation relation in _relations.Observers)
        {
            if (relation.Owner is PlayerCharacter { LifeState: not 3 } observer)
                observer.SendMenuEnd();
        }
        _relations.DetachAllObservers(2);
    }

    /// <summary>
    /// CGObjChar::OnRelationNotify (slot 316, GObjChar.cpp:627): a player hears of an observed
    /// character. Bit 2 (the vital change) of a character that is not a player sends 0x3057
    /// {game ID, dirty WORD, vital info of mode 7}; a COS only to its owner (another observer of a
    /// COS hears nothing of this notice, bit 1 included). Bit 1 of a character sends its position
    /// 0x3028 {position, game ID} (CGObj::WritePositionAndID).
    /// </summary>
    /// <remarks>No relation's mask has bit 1 yet (the selection observes with mask 2).</remarks>
    internal void OnRelationNotify(CharacterObject source, uint dwFlags)
    {
        if (this is not PlayerCharacter player)
        {
            Util.Diagnostics.AssertFail("CGObjChar::OnRelationNotify: not a player");
            return;
        }
        if ((dwFlags & 2) != 0 && source is not PlayerCharacter)
        {
            if (source.IsCos && (source as Cos.CosObject)?.Owner != player)
                return;
            if (player.AllocClientMsg(MsgVitalChange) is { } msg)
            {
                msg.WriteUInt32(source.GameID).WriteUInt16(source.VitalDirty);
                source.WriteVitalInfo(7, msg);
                player.SendClientMsg(msg);
            }
        }
        if ((dwFlags & 1) != 0 && source.IsChar && player.AllocClientMsg(PlayerCharacter.MsgPosition) is { } posMsg)
        {
            source.WritePosition(posMsg);
            posMsg.WriteUInt32(source.GameID);
            player.SendClientMsg(posMsg);
        }
    }

    /// <summary>
    /// CGObjChar::FindTarget (GObjChar.cpp:1958) of a character target: <see cref="FindTargetObject"/>;
    /// an object found that is not a character answers as a missing one (0, null).
    /// </summary>
    public ushort FindTarget(Game game, uint dwTargetID, uint dwTypeFilter, out CharacterObject? target)
    {
        ushort wResult = FindTargetObject(game, dwTargetID, dwTypeFilter, out GameObject? obj);
        target = obj as CharacterObject;
        if (obj != null && target == null)
            return FindTargetResult.NotFound;
        return wResult;
    }

    /// <summary>
    /// CGObjChar::FindTarget (GObjChar.cpp:1958): the object of <paramref name="dwTargetID"/>,
    /// filtered by its TypeID (<paramref name="dwTypeFilter"/> 0: no filter), in a near region and
    /// within the range of its kind (a player 600, a town NPC 300, a monster 500, a COS 1500, a
    /// structure 800, an item 10, a pet 500, else 320).
    /// </summary>
    /// <remarks>
    /// A player looking for a player the skill block does not let through (a hide buff:
    /// CGCharSkillBlock::IsIncompatibleWith, its detection rules 'dttp' / 'dtt' coming with the
    /// buffs as in <see cref="CheckAttackableDefault"/>) finds it only in the same party (else 0).
    /// </remarks>
    public ushort FindTargetObject(Game game, uint dwTargetID, uint dwTypeFilter, out GameObject? target)
    {
        target = game.FindObject(dwTargetID);
        if (target == null)
            return FindTargetResult.NotFound;
        if (this is PlayerCharacter self && target is PlayerCharacter targetPC && !targetPC.LetsThrough(self))
        {
            if (targetPC.Party == null || self.PartyID != targetPC.PartyID)
                return FindTargetResult.NotFound;
        }
        if ((ushort)dwTypeFilter != 0 && !MatchesTypeFilter(target.TypeID, dwTypeFilter))
            return FindTargetResult.Filtered;
        if (!RegionId.IsNear(Place.Region, target.Place.Region))
            return FindTargetResult.Filtered;
        float fRange = 320.0f;
        if (target.IsPlayer)
            fRange = 600.0f;
        else if (target.IsNpcNpc)
            fRange = 300.0f;
        else if (target.IsMonster)
            fRange = 500.0f;
        else if (target.IsCos)
            fRange = 1500.0f;
        else if (target.IsStruct)
            fRange = 800.0f;
        else if (target.IsItem)
            fRange = 10.0f;
        else if (target.IsPet)
            fRange = 500.0f;
        System.Numerics.Vector3 offset = RegionId.Offset(Place.Position, Place.Region, target.Place.Position, target.Place.Region);
        float fSquare = offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
        if (fRange < (float)Math.Sqrt(fSquare))
            return FindTargetResult.TooFar;
        return FindTargetResult.Ok;
    }

    /// <summary>TypeID_MatchFilter (GObjChar.cpp): every TID the filter sets must match.</summary>
    public static bool MatchesTypeFilter(uint dwTypeID, uint dwFilter)
    {
        uint dwTID1 = (uint)(byte)dwFilter >> 2 & 7;
        if (dwTID1 != 0 && ((uint)(byte)dwTypeID >> 2 & 7) != dwTID1)
            return false;
        uint dwTID2 = (uint)(byte)dwFilter >> 5 & 3;
        if (dwTID2 != 0 && ((uint)(byte)dwTypeID >> 5 & 3) != dwTID2)
            return false;
        uint dwTID3 = dwFilter >> 7 & 0xF;
        if (dwTID3 != 0 && (dwTypeID >> 7 & 0xF) != dwTID3)
            return false;
        uint dwTID4 = (uint)(ushort)dwFilter >> 11;
        if (dwTID4 != 0 && (uint)(ushort)dwTypeID >> 11 != dwTID4)
            return false;
        return true;
    }

    /// <summary>
    /// CGObjChar::Release (slot 214): the relations leave (CGObjRelationMgr::Release), then the
    /// object leaves the world.
    /// </summary>
    public override void Release(GameObjectIds ids, bool bClosing = false)
    {
        _relations?.Release();
        base.Release(ids, bClosing);
    }

    /// <summary>
    /// The end of CGObjChar::SetRegionLink (slot 299): the relations hear of the move (bit 1; an
    /// observer or the selection out of range leaves).
    /// </summary>
    protected override void OnBlockLinkChanged() => NotifyRelations(1);

    /// <summary>
    /// CGObjChar::WriteAvailableInteractions (slot 227, GObjChar.cpp:1481) of a character that is
    /// neither a town NPC nor a player (a monster): the interactions become the talker's set, then
    /// the vital info of mode 1 and the count and kinds of the set.
    /// </summary>
    public virtual void WriteAvailableInteractions(Game game, PlayerCharacter player, Msg msg)
    {
        WriteVitalInfo(1, msg);
        msg.WriteByte(unchecked((byte)Interactions.Count));
        foreach (byte byKind in Interactions)
            msg.WriteByte(byKind);
    }
}
