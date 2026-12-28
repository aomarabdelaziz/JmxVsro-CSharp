using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Skills;

/// <summary>Who holds an action (sSkillActorData +20 byHolder, SKILL_HOLDER_*).</summary>
public static class SkillHolder
{
    /// <summary>The caster holds it (the value after New).</summary>
    public const byte Caster = 1;
    /// <summary>A target holds it (a buff the caster gave).</summary>
    public const byte Target = 2;
}

/// <summary>The cast states of an action (sSkillActor +06 wCastState), sent with the cast start.</summary>
public static class SkillCastState
{
    /// <summary>0x3000: the cast starts.</summary>
    public const ushort Starting = 0x3000;
    /// <summary>0x3002: the skill is cast.</summary>
    public const ushort Cast = 0x3002;
}

/// <summary>
/// The free action IDs (SKILL_ACTION_ID_POOL g_SkillActionIDPool, SkillGlobal.cpp): the IDs the
/// clients know the actions of the casts and buffs by. SkillSystem_Initialize sets the grow count
/// to 50000 and frees the first 500000 IDs; a released action ID goes to the back.
/// </summary>
public sealed class SkillActionIdPool
{
    private readonly Queue<uint> _free = new();

    /// <summary>+00 dwGrowCount: 5000, then 50000 after SkillSystem_Initialize.</summary>
    public uint GrowCount { get; set; } = 5000;
    /// <summary>+04 dwNextID: the next ID that was never handed out (1 at first).</summary>
    public uint NextID { get; private set; } = 1;
    /// <summary>The free IDs (tests).</summary>
    public int FreeCount => _free.Count;

    /// <summary>SkillSystem_Initialize's part (sub_5893E0): the grow count 50000, then 500000 IDs free.</summary>
    public static SkillActionIdPool CreateInitialized()
    {
        SkillActionIdPool pool = new() { GrowCount = 50000 };
        pool.Grow(500000);
        return pool;
    }

    /// <summary>SkillActionIDPool_Grow (sub_5873E0): the next <paramref name="nCount"/> IDs (0 skipped) become free.</summary>
    public uint Grow(uint nCount)
    {
        uint dwNext = NextID;
        for (uint dwID = dwNext; dwID < dwNext + nCount; ++dwID)
        {
            if (dwID != 0)
                _free.Enqueue(dwID);
        }
        NextID = dwNext + nCount;
        return NextID;
    }

    /// <summary>
    /// SkillActionIDPool_Pop (sub_5A9420): a free ID; the pool grows by <see cref="GrowCount"/> when it
    /// is empty or holds less than a fifth of it (the binary's double compare); still empty or an ID
    /// of 0 asserts.
    /// </summary>
    public uint Pop()
    {
        if (_free.Count == 0 || GrowCount * (double)0.2f > _free.Count)
            Grow(GrowCount);
        if (_free.Count == 0)
        {
            Diagnostics.AssertFail("SkillActionIDPool_Pop: empty");
            return 0;
        }
        uint dwID = _free.Dequeue();
        if (dwID == 0)
            Diagnostics.AssertFail("SkillActionIDPool_Pop: 0");
        return dwID;
    }

    /// <summary>The release part of sSkillActorData::ReleaseBlocks (sub_5A9A20): a set ID back to the pool.</summary>
    public void Push(uint dwID)
    {
        if (dwID != 0)
            _free.Enqueue(dwID);
    }
}

/// <summary>The move of the caster a cast sends (Skill::sMoveResult, 0x14 bytes).</summary>
public sealed class SkillMoveResult
{
    /// <summary>+06 the region.</summary>
    public ushort RegionID;
    /// <summary>+08 .. +10 the position.</summary>
    public int X, Y, Z;

    /// <summary>sub_5862B0: the region and the position.</summary>
    public void Write(Msg msg) => msg.WriteUInt16(RegionID).WriteInt32(X).WriteInt32(Y).WriteInt32(Z);
}

/// <summary>The flight of a projectile (Skill::sBowShotResult): its start and time.</summary>
public sealed class SkillFlight
{
    /// <summary>+08 GetTickCount at the shot.</summary>
    public uint StartTick;
    /// <summary>+0C the ms the projectile flies.</summary>
    public uint FlightTime;
}

/// <summary>The heal block of a 'heal' buff (Skill::sHealData): the amounts of every tick.</summary>
public sealed class SkillHeal
{
    /// <summary>nHP: the HP of every tick.</summary>
    public int HP;
    /// <summary>nMP: the MP of every tick.</summary>
    public int MP;
    /// <summary>+08 the last tick of a 'puls' heal.</summary>
    public uint LastTick;
}

/// <summary>The stone of a 'stns' buff (Skill::sStoneData): it passes its damage on to its holder.</summary>
public sealed class SkillStone
{
    /// <summary>dwStartTime: the start of the buff, 0 after the first hit.</summary>
    public uint StartTime;
    /// <summary>dwLastTick: the last hit.</summary>
    public uint LastTick;
    /// <summary>dwDamage: 'stns' [1] percent of the holder's maximum HP.</summary>
    public uint Damage;
}

/// <summary>The summoned hawk of a 'summ' skill (Skill::sHawkAttackData).</summary>
public sealed class SkillHawkAttack
{
    /// <summary>+08 the summon.</summary>
    public uint StartTick;
    /// <summary>+0C the last hit.</summary>
    public uint LastTick;
    /// <summary>+10 the game ID of the target, 0 without one.</summary>
    public uint TargetID;
}

/// <summary>
/// The parameter block of an action (Skill::sSkillActorData, 0x7C bytes): the skill, the action ID,
/// the costs, the holder and the result blocks of the cast.
/// </summary>
/// <remarks>The hit result is filled by the hit (HitTargets).</remarks>
public sealed class SkillActionData
{
    /// <summary>sub_5A9AE0 (New): a new action ID, the holder 1, everything else cleared.</summary>
    public SkillActionData(SkillData skill, SkillActionIdPool ids)
    {
        Skill = skill;
        ActionID = ids.Pop();
    }

    /// <summary>+08 the skill.</summary>
    public SkillData Skill { get; }
    /// <summary>+0C the action ID (0 once released).</summary>
    public uint ActionID { get; private set; }
    /// <summary>+10 Consume_HP after the reductions.</summary>
    public uint HPCost;
    /// <summary>+14 Consume_MP after the reductions.</summary>
    public uint MPCost;
    /// <summary>+18 Consume_WHAN.</summary>
    public byte HwanCost;
    /// <summary>+20 <see cref="SkillHolder"/>.</summary>
    public byte Holder = SkillHolder.Caster;
    /// <summary>+24 added to 'dura' (a buff gets the caster's).</summary>
    public uint ExtraDuration;
    /// <summary>+28 the game ID of the caster of a buff.</summary>
    public uint CasterID;
    /// <summary>+40 1: a target died.</summary>
    public uint TargetDied;
    /// <summary>+4C sent with the result: 1 the hit result, 2 / 8 a move of the caster.</summary>
    public byte ResultFlags;
    /// <summary>+50 the result of the attack.</summary>
    public SkillHitResult? HitResult;
    /// <summary>+54 the move of the caster.</summary>
    public SkillMoveResult? MoveResult;
    /// <summary>+58 the flight of the projectile (kind 1).</summary>
    public SkillFlight? Flight;
    /// <summary>+64 the summoned hawk ('summ').</summary>
    public SkillHawkAttack? HawkAttack;
    /// <summary>pStone: the stone of a 'stns' buff held as target.</summary>
    public SkillStone? Stone;
    /// <summary>+78 the second skill (a linked action's).</summary>
    public SkillData? SecondSkill;
    /// <summary>The hits a protection wall ('pw') still takes (sProtectionWallData +0).</summary>
    public uint WallHitsLeft;
    /// <summary>The last tick of an 'onff' buff (sBuffOnOffData); null without one.</summary>
    public uint? OnOffLastTick;
    /// <summary>+68 pLinkSkill: the link of a 'lnks' skill (shared by the caster's link action and the partner's buff).</summary>
    public SkillLink? Link;
    /// <summary>+6C pParasite: the parasite of an 'efr2' buff (shared by the owner's buff and the holders').</summary>
    public SkillParasite? Parasite;
    /// <summary>+2C the 'stri' bonus of the caster ('GET_HLAT' of a link).</summary>
    public uint StrBonus;
    /// <summary>+30 the 'inti' bonus of the caster ('GET_HLFS' of a link).</summary>
    public uint IntBonus;
    /// <summary>+34 the first 'defp' bonus of the caster ('GET_HLBP').</summary>
    public uint DefBonus1;
    /// <summary>+38 the second 'defp' bonus of the caster ('GET_HLSM').</summary>
    public uint DefBonus2;
    /// <summary>+3C the block flags the buff set ('scls', CGCharSkillBlock::UpdateFlags).</summary>
    public uint BlockFlags;
    /// <summary>The heal block of a 'heal' buff (sHealData); null without one.</summary>
    public SkillHeal? Heal;
    /// <summary>The last tick of a 'mom' buff.</summary>
    public uint MomTick;
    /// <summary>The intervals of a 'mom' buff so far.</summary>
    public uint MomCount;

    /// <summary>
    /// sSkillActorData::ReleaseBlocks (sub_5A9A20), the part the port keeps: the action ID back to
    /// the pool (the blocks are garbage collected).
    /// </summary>
    public void Release(SkillActionIdPool ids)
    {
        ids.Push(ActionID);
        ActionID = 0;
        HitResult = null;
        MoveResult = null;
        Flight = null;
        HawkAttack = null;
        Stone = null;
        if (Holder == SkillHolder.Caster)
        {
            Link = null;
            Parasite = null;
        }
    }
}

/// <summary>
/// An action of a skill block (Skill::sSkillActor, 0x24 bytes): a cast, a buff or a passive. It
/// holds the target block and the parameter block (and a second pair for a link or parasite
/// attack).
/// </summary>
public sealed class SkillAction(SkillTargetBlock targets, SkillActionData data)
{
    // The next ParamKey (from 0x20000000, apart from the items' keys).
    private static int s_nextParamKey = 0x20000000;

    /// <summary>
    /// The key of the action's parameter modifiers (the original passes the action's address to
    /// CParamKeeper): unique for the life of the server.
    /// </summary>
    public uint ParamKey { get; } = NewParamKey();

    /// <summary>A new key of parameter modifiers (an action's or a parameter status').</summary>
    public static uint NewParamKey() => unchecked((uint)Interlocked.Increment(ref s_nextParamKey));
    /// <summary>+06 <see cref="SkillCastState"/>.</summary>
    public ushort CastState;
    /// <summary>+08 GetTickCount of the cast / the buff.</summary>
    public uint StartTick;
    /// <summary>+0C the stage of the handler (0 / 1 / 2 ...).</summary>
    public uint Stage;
    /// <summary>+10 1 when new; 0: the action ends.</summary>
    public uint Active = 1;
    /// <summary>+14 the targets.</summary>
    public SkillTargetBlock Targets { get; } = targets;
    /// <summary>+18 the parameter block.</summary>
    public SkillActionData Data { get; internal set; } = data;
    /// <summary>
    /// +1C / +20 pTargetBlock2 / pData2: the second pair, the attack of a link or a parasite (and
    /// of a skill object); null when not made.
    /// </summary>
    public SkillAction? Second;
    /// <summary>The action was released (Delete ran: its ID went back to the pool).</summary>
    public bool Released { get; private set; }

    /// <summary>
    /// sSkillActor::End (sub_59EFF0): the action stops (Active cleared) when a reason is given, for
    /// a skill without 'nbuf', or when the caster holds it.
    /// </summary>
    public void End(int nReason)
    {
        if (nReason != 0)
        {
            Active = 0;
            return;
        }
        if (!Data.Skill.Params.Has(SkillSlot.Nbuf) || Data.Holder == SkillHolder.Caster)
            Active = 0;
    }

    /// <summary>
    /// sSkillActor::Delete (sub_5A9E80) with ReleaseData (sub_5A9AA0): the blocks are released (the
    /// action ID goes back) once; Active cleared.
    /// </summary>
    public void Release(SkillActionIdPool ids)
    {
        if (Released)
            return;
        Released = true;
        Data.Release(ids);
        Second?.Release(ids);
        Active = 0;
    }
}
