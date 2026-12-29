using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// What a skill object does with a target (CGSkillObject +0x17C, SKILLOBJ_MODE_*, GSkillObject.h).
/// </summary>
public enum SkillObjectMode : byte
{
    /// <summary>SKILLOBJ_MODE_TRAP: the 'qest' skill lists the RefObjIDs of the monsters it catches.</summary>
    Trap = 0,
    /// <summary>SKILLOBJ_MODE_ATTACK: the targets are collected and the attack is fired.</summary>
    Attack = 1,
    /// <summary>SKILLOBJ_MODE_BUFF: each target gets the buff while it stays in range.</summary>
    Buff = 2,
}

/// <summary>
/// The object an 'efr3' skill leaves on the ground (CGSkillObject, GSkillObject.cpp; TypeID 5-2,
/// the reference object -1 DUMMY_OBJECT, record CInstanceDummy of table 0x1C _DUMMY): a trap, an
/// area attack or an area buff of the caster. <see cref="SkillEngine.UpdateSkillObject"/> runs its
/// update (vf211) and <see cref="Game.CreateSkillObject"/> makes it (CGObjFactory::CreateNPC).
/// </summary>
/// <remarks>
/// The class link of the skill objects (CClassLink&lt;CGSkillObject&gt;, 0xC825D8) is the game's
/// list (<see cref="Game.SkillObjects"/>). The pool of the original is not kept.
/// </remarks>
public sealed class SkillObject : GameObject
{
    /// <summary>The WORD the spawn data writes after the record (0x54, the TypeID of the dummy object).</summary>
    public const ushort SpawnKind = 0x54;

    /// <summary>+15C m_dwSkillID.</summary>
    public uint SkillID { get; private set; }
    /// <summary>+160 m_pSkill: the skill, null when unknown.</summary>
    public SkillData? Skill { get; private set; }
    /// <summary>+164 m_dwLastUpdate: the tick of the last target search.</summary>
    public uint LastUpdate;
    /// <summary>+168 m_dwPartyID: the party of a player caster.</summary>
    public uint PartyID { get; private set; }
    /// <summary>+16C m_dwCreateTime: the tick of Initialize.</summary>
    public uint CreateTime { get; private set; }
    /// <summary>+170 m_byLifeState (CGObj +0x30 points here): 1 after the spawn, 3 to be removed.</summary>
    public byte LifeState { get; private set; }
    /// <summary>+174 m_dwLastFire: the tick of the last attack.</summary>
    public uint LastFire;
    /// <summary>+178 m_dwCasterID.</summary>
    public uint CasterID { get; private set; }
    /// <summary>+17C m_byMode.</summary>
    public SkillObjectMode Mode { get; private set; }
    /// <summary>
    /// +180 m_pAction's second pair (pTargetBlock2 / pData2): the attack of
    /// <see cref="SkillObjectMode.Attack"/> (the first pair of the original stays empty).
    /// </summary>
    public SkillAction? Attack { get; private set; }
    /// <summary>+184 m_setTarget: the game IDs with the buff (<see cref="SkillObjectMode.Buff"/>), in ID order.</summary>
    public SortedSet<uint> Targets { get; } = [];

    /// <summary>
    /// CGSkillObject::vf212 (0x48CCC0): CGObj's (the map, the game ID, the reference object, the
    /// world / layer), the skill ID and the create time; an unknown skill fails. The caster's game
    /// ID; the mode ('qest' trap, a hurting skill attacks with a new action whose second pair holds
    /// the targets, else buff); the object enters the world at the caster's place (angle 0, flag 1);
    /// a player caster's party ID. False at the first failure.
    /// </summary>
    public bool Initialize(GameMap map, uint dwGameID, RefObjCommon refObj, CharacterObject caster, SkillData? skill,
                           uint dwSkillID, uint dwNow, SkillActionIdPool ids)
    {
        if (!Initialize(map, dwGameID, refObj, caster.WorldID, caster.LayerID))
            return false;
        SkillID = dwSkillID;
        CreateTime = dwNow;
        Skill = skill;
        if (skill == null)
            return false;
        CasterID = caster.GameID;
        if (skill.Params.Has(SkillSlot.Qest))
        {
            Mode = SkillObjectMode.Trap;
        }
        else if (skill.IsHurting)
        {
            Mode = SkillObjectMode.Attack;
            Attack = new SkillAction(new SkillTargetBlock(), new SkillActionData(skill, ids));
        }
        else
        {
            Mode = SkillObjectMode.Buff;
        }
        // The place of the caster twice (its WORD +0x0A is not copied in the original).
        if (!EnterWorld(caster.WorldID, caster.LayerID, caster.Place, caster.Place, 0f, 1))
            return false;
        if (caster is PlayerCharacter pc)
            PartyID = pc.PartyID;
        return true;
    }

    /// <summary>CGObj::SetSpawnLifeState (slot 226): life state 1.</summary>
    protected override void OnSpawn() => LifeState = 1;

    /// <summary>CGObj::vf124 (0x484A20): the life state (the time of the original is not kept: nothing reads it here).</summary>
    public void SetLifeState(byte byState) => LifeState = byState;

    /// <summary>
    /// CGSkillObject::vf294 (0x48CE60): the record (CInstanceDummy: -1), the WORD 0x54, the skill
    /// ID, then CGObj::WriteStateToStream (the game ID, the region and GOBJ_POS_ANGLE: the position
    /// and the angle 0 .. 2 pi packed into a WORD).
    /// </summary>
    public override void WriteSpawn(SpawnWriter writer)
    {
        float fAngle = Angle;
        if (fAngle < 0f)
            fAngle = (float)(fAngle + 2.0 * Math.PI);
        writer.WriteUInt32(uint.MaxValue).WriteUInt16(SpawnKind).WriteUInt32(SkillID)
              .WriteUInt32(GameID).WriteUInt16(Place.Region.Value)
              .WriteSingle(Place.Position.X).WriteSingle(Place.Position.Y).WriteSingle(Place.Position.Z)
              .WriteUInt16(MoveInfo.PackAngle(fAngle));
    }

    /// <summary>
    /// CGSkillObject::vf214 (0x48CB90), the part without the game: the attack, the targets and the
    /// life state cleared, then CGObj's. The buffs of the targets end and the attack's action ID
    /// goes back before (<see cref="SkillEngine.ReleaseSkillObject"/>, from the game's removal).
    /// </summary>
    public override void Release(GameObjectIds ids, bool bClosing = false)
    {
        Attack = null;
        Targets.Clear();
        LifeState = 0;
        base.Release(ids, bClosing);
    }
}
