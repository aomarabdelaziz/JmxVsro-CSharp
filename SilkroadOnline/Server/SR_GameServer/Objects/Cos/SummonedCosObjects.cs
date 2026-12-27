using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Ai.Tactics;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Cos;

// GObjCOS_Mercenary.cpp / GObjPC_2.cpp: the summoned COS of a player (CGObjCOS_Summoned) and its
// four classes: the mercenary (1-2-3-5), the captured monster (1-2-3-6), the follower (1-2-3-7) and
// the assaulter (1-2-3-8).

public partial class CosObject
{
    /// <summary>CGObjChar::DieDefault (slot 306 of the character) for the COS classes that skip CGObjCOS's.</summary>
    private protected void DieAsCharacter(Game game) => base.DieDefault(game);

    /// <summary>m_pOwner = NULL of the summoned classes.</summary>
    private protected void ClearOwner() => Owner = null;
}

/// <summary>
/// CGObjCOS_Summoned (GObjCOS_Pet.cpp / GObjPC_2.cpp): the base of the mercenary, captured, follower
/// and assaulter COS.
/// </summary>
/// <remarks>
/// CGObjCOS::IsEnemyDefault (vf356, 0x529AE0: the character's rule and not the owner) is applied
/// here for the four classes; the other COS keep the character's rule until it moves to
/// <see cref="CosObject"/>.
/// </remarks>
public abstract class SummonedCosObject(InstanceCOS record) : CosObject(record)
{
    /// <summary>
    /// CGObjCOS_Summoned::SendOwnerEvent (GObjCOS_Pet.cpp): event 11 of the command source with
    /// {kind, owner game ID}.
    /// </summary>
    protected int SendOwnerEvent(byte byKind) => Tactics!.OnEvent(11, 0, 0, new AiLeaderEvent(byKind, Owner!.GameID));

    /// <summary>
    /// CGObjCOS_Summoned::FollowOwner (slot 401): the command source follows the owner (kind 2);
    /// without either it asserts and the COS leaves (life state 3).
    /// </summary>
    public override int FollowOwner()
    {
        if (Tactics != null && Owner != null)
            return SendOwnerEvent(2);
        Diagnostics.AssertFail("CGObjCOS_Summoned::FollowOwner: no command source or owner");
        SetLifeState(3);
        return 0;
    }

    /// <summary>
    /// CGObjCOS_Summoned::DieDefault (0x529F10, GObjPC_2.cpp:765): the character's death, dead (life
    /// state 2); with an owner it releases the COS (CGObjPC::ReleaseCOS reason 2, kind 1, kept),
    /// 0x30C9 kind 1 to the owner, no owner. No log, the record ID stays.
    /// </summary>
    public override void DieDefault(Game game)
    {
        DieAsCharacter(game);
        SetLifeState(2);
        if (Owner is not { } owner)
            return;
        owner.ReleaseCos(game, 1, true, GameID);
        SendRemovedToOwner();
        ClearOwner();
    }

    /// <summary>
    /// CGObjCOS_Summoned::DieAndNotifyOwner (GObjCOS_Mercenary.cpp:291; slot 306 of the follower and
    /// the assaulter): asserted without an owner; the owner's event 0x19 with this COS, then
    /// CGObjChar::Despawn.
    /// </summary>
    /// <remarks>
    /// Not ported yet: the owner's event 0x19 (RaiseEvent2, the event handlers of Phase 8). The
    /// original's Despawn reaches slot 306 again through the world controller; the port calls the
    /// character's death (CGObjChar::DieDefault) directly so that the re-entry, which the owner's
    /// event handler would end, cannot loop.
    /// </remarks>
    protected void DieAndNotifyOwner(Game game)
    {
        if (Owner == null)
        {
            Diagnostics.AssertFail("CGObjCOS_Summoned::DieAndNotifyOwner: no owner");
            return;
        }
        NoteNotPortedOnce(ref s_nOwnerEventNoted, "the owner's event 0x19 of a dead follower / assaulter (RaiseEvent2)");
        DieAsCharacter(game);
    }

    private static int s_nOwnerEventNoted;

    /// <summary>
    /// CGObjCOS::IsEnemyDefault (vf356, 0x529AE0): the character's rule, and the target is not the
    /// owner.
    /// </summary>
    public override bool IsEnemyDefault(CharacterObject? target, byte byFilter) =>
        base.IsEnemyDefault(target, byFilter) && !ReferenceEquals(Owner, target);
}

/// <summary>
/// A mercenary of a player (CGObjCOS_Mercenary, GObjCOS_Mercenary.cpp; TypeID 1-2-3-5): it carries
/// the guild bonus of its owner and leaves when the rent end of its record is reached.
/// </summary>
public sealed class MercenaryObject(InstanceCOS record) : SummonedCosObject(record)
{
    /// <summary>flt_B462B0 (35.0): the value of every guild bonus parameter.</summary>
    public const float GuildBonus = 35.0f;

    /// <summary>The period of the 30 s schedule (CGObjChar::OnSchedule30s), in seconds.</summary>
    public const float Tick30sPeriod = 30f;

    /// <summary>The log operation of the mercenary (0x53: 1 rent end, 2 death, 3 released).</summary>
    public const byte LogMercenary = 0x53;

    // s_aBonus: the parameters of the guild bonus bits (bit, kind, IDs).
    private static readonly (byte Bit, ParamCategory Kind, ushort[] IDs)[] s_bonus =
    [
        (1, ParamCategory.Base, [0x84, 0x85, 0x86, 0x87]),
        (2, ParamCategory.Base, [0x80, 0x81, 0x82, 0x83]),
        (4, ParamCategory.Rate, [0x0B, 0x09]),
        (8, ParamCategory.Rate, [0x03, 0x19]),
    ];

    private float _tick30sElapsed;

    /// <summary>
    /// The parameter key of the guild bonus: the game ID.
    /// </summary>
    /// <remarks>The original keys the parameters with the object's address (this).</remarks>
    public uint BonusKey => GameID;

    /// <summary>
    /// CGObjCOS_Mercenary::Initialize (vf212, 0x4D97A0): CGObjCOS::Initialize and, when it
    /// succeeds, slot 403 (0): the guild bonus of the owner (the last step of the initialisation).
    /// </summary>
    protected override void PostInitialize()
    {
        base.PostInitialize();
        ApplyOwnerGuildBonus(false);
    }

    /// <summary>
    /// CGObjCOS_Mercenary::ApplyOwnerGuildBonus (vf403, 0x4D9850): the mercenary attributes of the
    /// owner's guild (CGObjPC::GetGuildMercenaryFlags, 0 without a guild). Each set bit adds its
    /// parameters (key <see cref="BonusKey"/>, value 35; bits 1 / 2 kind 0, bits 4 / 8 kind 1) and
    /// the parameters are updated; without bits and <paramref name="bRemoveWithout"/> every
    /// parameter of the key is removed and updated; without bits otherwise nothing.
    /// </summary>
    public void ApplyOwnerGuildBonus(bool bRemoveWithout)
    {
        byte byFlags = Owner?.Guild?.Record?.MercenaryAttr ?? 0;
        if (byFlags == 0)
        {
            if (bRemoveWithout)
            {
                Params.RemoveFromAllAndNotify(BonusKey);
                Params.Update();
            }
            return;
        }
        foreach ((byte byBit, ParamCategory kind, ushort[] ids) in s_bonus)
        {
            if ((byFlags & byBit) == 0)
                continue;
            foreach (ushort wID in ids)
                Params.Set(wID, kind, BonusKey, GuildBonus);
        }
        Params.Update();
    }

    /// <summary>
    /// CGObjCOS_Mercenary::WriteToStream (vf294, 0x4D99F0). Mode 1: the game ID, the record and the
    /// inventory (no owner ID). Otherwise the NPC's stream, then the owner's guild name ("Unknown"
    /// without a guild or owner), job state (4), PK state byte 0x0C (0), reference object ID (0) and
    /// game ID (0).
    /// </summary>
    public override void WriteData(ByteStream stream, int nMode)
    {
        base.WriteData(stream, nMode);
        if (nMode == 1)
            return;
        string guild = "Unknown";
        byte byJobState = 4;
        byte byState0C = 0;
        uint dwRefObjID = 0;
        if (Owner is { } owner)
        {
            if (owner.Guild != null)
                guild = owner.GuildName;
            byJobState = owner.JobState;
            byState0C = owner.PKState;
            dwRefObjID = owner.Ref is { } refObj ? unchecked((uint)refObj.ID) : 0;
        }
        stream.WriteString(guild);
        stream.WriteByte(byJobState).WriteByte(byState0C);
        stream.WriteDword(dwRefObjID);
        stream.WriteDword(Owner?.GameID ?? 0);
    }

    /// <summary>The NPC's update and the 30 s schedule (<see cref="OnTick30s"/>).</summary>
    public override void Update(float fElapsed, Game? game = null)
    {
        base.Update(fElapsed, game);
        if (game == null)
            return;
        _tick30sElapsed += fElapsed;
        if (_tick30sElapsed < Tick30sPeriod)
            return;
        _tick30sElapsed -= Tick30sPeriod;
        OnTick30s(game);
    }

    /// <summary>
    /// CGObjCOS_Mercenary::OnTick30s (vf368, 0x4D9BC0): with an owner, the rent end of the record
    /// (seconds included) minus now; at 0 or less the owner logs 0x53 {1, 0} and releases the
    /// mercenary (CGObjPC::ReleaseCOS reason 2, kind 1, not kept), which forgets its owner.
    /// </summary>
    /// <remarks>The schedule counts from the mercenary's first update (CGObjChar::Init registers it).</remarks>
    public void OnTick30s(Game game)
    {
        if (Owner is not { } owner)
            return;
        DateTime now = game.LocalNow();
        now = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second);
        DBTimestamp end = Record.RentEndTime;
        DateTime timeEnd = end.Year <= 0 || end.Month == 0 || end.Day == 0
            ? DateTime.MinValue
            : new DateTime(end.Year, end.Month, end.Day, end.Hour, end.Minute, end.Second);
        if ((timeEnd - now).Ticks > 0)
            return;
        game.Services.Log.LogChar(null, owner, LogMercenary, 1, 0);
        owner.ReleaseCos(game, 1, false, GameID);
        ClearOwner();
    }

    /// <summary>
    /// CGObjCOS_Mercenary::DieDefault (vf306, 0x529ED0): log 0x53 {2, 0} with an owner, then the
    /// summoned death.
    /// </summary>
    public override void DieDefault(Game game)
    {
        if (Owner is { } owner)
            game.Services.Log.LogChar(null, owner, LogMercenary, 2, 0);
        base.DieDefault(game);
    }

    /// <summary>
    /// CGObjCOS_Mercenary::IsEnemyDefault (vf356, 0x529AA0): CGObjCOS's, and no mercenary whose
    /// command source is of kind 9.
    /// </summary>
    public override bool IsEnemyDefault(CharacterObject? target, byte byFilter) =>
        base.IsEnemyDefault(target, byFilter) &&
        (!target!.IsMercenary || AiTactics.GetCommandKind(target) != AiStateID.Follow);
}

/// <summary>A captured monster of a player (CGObjCOS_Captured, GObjCOS_Mercenary.cpp; TypeID 1-2-3-6).</summary>
public sealed class CapturedCosObject(InstanceCOS record) : SummonedCosObject(record)
{
    /// <summary>
    /// CGObjCOS_Captured::WriteToStream (vf294, 0x4D9DF0): mode 1 the game ID, the record and the
    /// inventory; otherwise the NPC's stream and the owner's name ("Unknown" without one). The
    /// owner's game ID (0) follows in both modes.
    /// </summary>
    public override void WriteData(ByteStream stream, int nMode)
    {
        base.WriteData(stream, nMode);
        if (nMode != 1)
            stream.WriteString(GetOwnerName());
        stream.WriteDword(Owner?.GameID ?? 0);
    }

    /// <summary>CGObjCOS_Captured::FollowOwner (vf401, 0x4D9F60): as the summoned one with kind 3.</summary>
    public override int FollowOwner()
    {
        if (Tactics != null && Owner != null)
            return SendOwnerEvent(3);
        Diagnostics.AssertFail("CGObjCOS_Captured::FollowOwner: no command source or owner");
        SetLifeState(3);
        return 0;
    }

    /// <summary>
    /// CGObjCOS_Captured::DieDefault (vf306, 0x529EA0): the owner's event 25 with this COS
    /// (asserted without an owner).
    /// </summary>
    /// <remarks>Not ported yet: the owner's event 25 (RaiseEvent2, the event handlers of Phase 8).</remarks>
    public override void DieDefault(Game game)
    {
        if (Owner == null)
        {
            Diagnostics.AssertFail("CGObjCOS_Captured::DieDefault: no owner");
            return;
        }
        NoteNotPortedOnce(ref s_nDeathEventNoted, "the owner's event 25 of a dead captured monster (RaiseEvent2)");
    }

    private static int s_nDeathEventNoted;

    /// <summary>CGObjCOS_Captured::IsEnemyDefault (vf356, 0x677A00): always an enemy.</summary>
    public override bool IsEnemyDefault(CharacterObject? target, byte byFilter) => true;

    /// <summary>CGObjCOS_Captured::CheckAttackableDefault (vf394): always attackable.</summary>
    public override bool CheckAttackableDefault(CharacterObject? target, int nFlags, out ushort wError)
    {
        wError = 0;
        return true;
    }
}

/// <summary>A follower of a player (CGObjCOS_Follower, GObjCOS_Mercenary.cpp; TypeID 1-2-3-7).</summary>
public sealed class FollowerCosObject(InstanceCOS record) : SummonedCosObject(record)
{
    /// <summary>
    /// CGObjCOS_Follower::WriteToStream (CGObjCOS_Summoned::WriteToStreamWithOwner): mode 1 the game
    /// ID, the record and the inventory, otherwise the NPC's stream; then the owner's game ID (0).
    /// </summary>
    public override void WriteData(ByteStream stream, int nMode)
    {
        base.WriteData(stream, nMode);
        stream.WriteDword(Owner?.GameID ?? 0);
    }

    /// <summary>CGObjCOS_Follower::DieDefault (vf306): <see cref="SummonedCosObject.DieAndNotifyOwner"/>.</summary>
    public override void DieDefault(Game game) => DieAndNotifyOwner(game);

    /// <summary>
    /// CGObjCOS_Follower::FollowOwner (vf401): the owner event of kind 3 (its result dropped), then
    /// body mode 2 (0 is returned: the original returns the result of the body mode change).
    /// </summary>
    public override int FollowOwner()
    {
        if (Tactics != null && Owner != null)
        {
            SendOwnerEvent(3);
            SetBodyMode(2);
            return 0;
        }
        Diagnostics.AssertFail("CGObjCOS_Follower::FollowOwner: no command source or owner");
        SetLifeState(3);
        return 0;
    }

    /// <summary>CGObjCOS_Follower::IsEnemyDefault (vf356, 0x677A00): always an enemy.</summary>
    public override bool IsEnemyDefault(CharacterObject? target, byte byFilter) => true;

    /// <summary>CGObjCOS_Follower::CheckAttackableDefault (vf394): never attackable.</summary>
    public override bool CheckAttackableDefault(CharacterObject? target, int nFlags, out ushort wError)
    {
        wError = 0;
        return false;
    }
}

/// <summary>An assaulter of a player (CGObjCOS_Assaulter, GObjCOS_Mercenary.cpp; TypeID 1-2-3-8).</summary>
public sealed class AssaulterCosObject(InstanceCOS record) : SummonedCosObject(record)
{
    /// <summary>
    /// CGObjCOS_Assaulter::WriteToStream (CGObjCOS_Summoned::WriteToStreamWithOwner): mode 1 the game
    /// ID, the record and the inventory, otherwise the NPC's stream; then the owner's game ID (0).
    /// </summary>
    public override void WriteData(ByteStream stream, int nMode)
    {
        base.WriteData(stream, nMode);
        stream.WriteDword(Owner?.GameID ?? 0);
    }

    /// <summary>CGObjCOS_Assaulter::DieDefault (vf306): <see cref="SummonedCosObject.DieAndNotifyOwner"/>.</summary>
    public override void DieDefault(Game game) => DieAndNotifyOwner(game);

    /// <summary>
    /// CGObjCOS_Assaulter::IsEnemyDefault (vf356, 0x4DA3B0): CGObjCOS's, and no other assaulter
    /// (1-2-3-8) whose command source is of kind 9.
    /// </summary>
    public override bool IsEnemyDefault(CharacterObject? target, byte byFilter)
    {
        if (!base.IsEnemyDefault(target, byFilter))
            return false;
        return !(AiTactics.IsAssaulterType(target!.TypeID) && AiTactics.GetCommandKind(target) == AiStateID.Follow);
    }
}
