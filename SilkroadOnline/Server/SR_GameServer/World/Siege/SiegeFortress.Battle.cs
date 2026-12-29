using System.Numerics;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Siege;

// The battle records of a fortress (SiegeFortressCommon.cpp: OnBattleDeath sub_61F2D0,
// OnBattleKill sub_61F380, CreditPartyKills sub_61F3C0, AddBattleKill sub_61F580,
// PostBattleRecordAdd Initialize_16, PostBattleRecordUpdate Initialize_17,
// WriteBattleRecordToStream, SiegeFortressBattleRecord::SetRank sub_61CA70).
public sealed partial class SiegeFortress
{
    /// <summary>SIEGE_NOTIFY_BATTLE_RANK: the 0x385F kind of a new battle rank.</summary>
    public const byte NotifyBattleRank = 14;
    /// <summary>The 0x385F kind of the owner guild's state (WriteOwnerStateToStream).</summary>
    public const byte NotifyOwnerState = 18;
    /// <summary>The 0x385F kind of the battle record of a player (WriteBattleRecordToStream).</summary>
    public const byte NotifyBattleRecord = 17;
    /// <summary>The highest battle rank (a kill at it only saves the record).</summary>
    public const byte MaxBattleRank = 6;

    /// <summary>sub_62A2D0 (FindBattleRecord): the record of the CharID, null without one.</summary>
    public InstanceSiegeFortressBattleRecord? FindBattleRecord(uint dwCharID) => _battleRecords.GetValueOrDefault(dwCharID);

    /// <summary>
    /// sub_61F2D0 (OnBattleDeath): the victim's KilledCount goes up (saved by
    /// <see cref="PostBattleRecordUpdate"/>), or a new record {0 kills, 1 death} is added; the victim
    /// gets its battle record (SendFortressInfoC), the killer's kill counts
    /// (<see cref="OnBattleKill"/>) and so do the killer's party members near him
    /// (<see cref="CreditPartyKills"/>, its result returned).
    /// </summary>
    public int OnBattleDeath(Game game, PlayerCharacter victim, PlayerCharacter killer)
    {
        if (FindBattleRecord(victim.CharID) is { } battle)
        {
            battle.KilledCount += 1;
            PostBattleRecordUpdate(game, battle, false);
        }
        else
        {
            PostBattleRecordAdd(game, victim, 0, 1);
        }
        SendFortressInfoC(game, victim);
        OnBattleKill(game, killer);
        return CreditPartyKills(game, killer);
    }

    /// <summary>sub_61F380 (OnBattleKill): <see cref="AddBattleKill"/>; done (1), the killer gets its battle record.</summary>
    public int OnBattleKill(Game game, PlayerCharacter killer)
    {
        if (AddBattleKill(game, killer) != 1)
            return 0;
        SendFortressInfoC(game, killer);
        return 1;
    }

    /// <summary>
    /// CGObjPC::SendFortressInfoC (sub_4E0750): 0x385F with the player's battle record
    /// (<see cref="WriteBattleRecordToStream"/>); nothing without one.
    /// </summary>
    private void SendFortressInfoC(Game game, PlayerCharacter pc)
    {
        if (pc.AllocClientMsg(MsgSiegeNotify) is not { } msg)
            return;
        if (WriteBattleRecordToStream(pc, msg))
            pc.SendClientMsg(msg);
    }

    /// <summary>
    /// CSiegeFortress::WriteOwnerStateToStream (SiegeFortressCommon.cpp:3167): {18, DWORD
    /// FortressID, BYTE NPCHired} for a member of the owner guild; false (nothing written) for
    /// another player, a player without a guild or a fortress without an owner.
    /// </summary>
    public bool WriteOwnerStateToStream(Game game, PlayerCharacter pc, Msg msg)
    {
        if (GetOwnerGuild(game) is not { } owner || pc.GuildID == 0 || owner.GetID() != pc.GuildID)
            return false;
        msg.WriteByte(NotifyOwnerState);
        msg.WriteUInt32(FortressID);
        msg.WriteByte(NPCHired);
        return true;
    }

    /// <summary>
    /// CSiegeFortress::WriteBattleRecordToStream: {17, DWORD FortressID, int KillCount, int
    /// KilledCount} of the player's record; false without one.
    /// </summary>
    public bool WriteBattleRecordToStream(PlayerCharacter pc, Msg msg)
    {
        if (FindBattleRecord(pc.CharID) is not { } battle)
            return false;
        int nKilledCount = battle.KilledCount;
        int nKillCount = battle.KillCount;
        msg.WriteByte(NotifyBattleRecord);
        msg.WriteUInt32(FortressID);
        msg.WriteInt32(nKillCount);
        msg.WriteInt32(nKilledCount);
        return true;
    }

    // SiegeParty_IsOffsetInRange: the rounded length of the offset is not above 1000.
    internal static bool IsPartyOffsetInRange(Vector3 offset)
    {
        double x = offset.X, y = offset.Y, z = offset.Z;
        float fSquare = (float)(y * y + x * x + z * z);
        float fDistance = (float)Math.Sqrt(fSquare);
        return !(fDistance > 1000.0f);
    }

    /// <summary>
    /// sub_61F3C0 (CreditPartyKills): every other alive member of the killer's party in the same
    /// world and layer within 1000 (the X / Z offset from the killer) counts a kill
    /// (<see cref="AddBattleKill"/>) and gets its battle record. 1; a null member asserts (0).
    /// </summary>
    public int CreditPartyKills(Game game, PlayerCharacter killer)
    {
        if (killer.Party is not { } party)
            return 1;
        foreach (PartyMember member in party.Members)
        {
            if (member == null)
            {
                Diagnostics.AssertFail("CSiegeFortress::CreditPartyKills: no member");
                return 0;
            }
            uint dwJID = member.Info.ID;
            if (killer.JID == dwJID)
                continue;
            if (game.FindPlayerByJID(dwJID) is not { } pc || pc.LifeState != 1)
                continue;
            if (pc.WorldID != killer.WorldID || pc.LayerID != killer.LayerID)
                continue;
            Vector3 offset = RegionId.OffsetXZ(killer.Place.Position, killer.Place.Region, pc.Place.Position, pc.Place.Region);
            if (IsPartyOffsetInRange(offset) && AddBattleKill(game, pc) == 1)
                SendFortressInfoC(game, pc);
        }
        return 1;
    }

    /// <summary>
    /// sub_61F580 (AddBattleKill): without a record a new one {1 kill, 0 deaths}. Else the
    /// KillCount goes up; at rank 6 the record is saved. Below it the next rank's row (asserted,
    /// "Abnormal RefSeigeFortressBattleRank!! NextBattleRank : %d, PC_DB_ID : %d") must need no
    /// more kills (ReqPKCount, unsigned) than counted, else 1. The current rank's buff ends (its row
    /// asserted, "... CurBattleRank ..."), the next rank's skill is cast (an unknown skill "Can't
    /// engage buff skill of new rank!! Not exist RefSkill : %d", a failed cast "Failed to engage
    /// buff skill of Next Battle Rank!! Skill ID :  %d, Next Battle Rank : %d", both 0), the rank
    /// rises (SetRank: now as RankUpDate). Rank 6: 0x385F {14, 0, the name, the rank} to the
    /// player's alliance (or guild) in layer 1 of the fortress's world; another rank {14, 1, the
    /// rank} to the player. Then the record is saved at once.
    /// </summary>
    public int AddBattleKill(Game game, PlayerCharacter pc)
    {
        if (FindBattleRecord(pc.CharID) is not { } battle)
            return PostBattleRecordAdd(game, pc, 1, 0) ? 1 : 0;
        battle.KillCount += 1;
        byte byRank = battle.CurRank;
        if (byRank >= MaxBattleRank)
            return PostBattleRecordUpdate(game, battle, false) ? 1 : 0;
        ReferenceData refData = game.Services.RefData;
        byte byNextRank = (byte)(byRank + 1);
        if (GetBattleRank(refData, byNextRank) is not { } next)
        {
            Diagnostics.AssertFail("CSiegeFortress::AddBattleKill: next rank");
            Diagnostics.Log(0x2000001, $"Abnormal RefSeigeFortressBattleRank!! NextBattleRank : {byRank + 1}, PC_DB_ID : {pc.CharID}");
            return 0;
        }
        if (unchecked((uint)next.ReqPKCount) > unchecked((uint)battle.KillCount))
            return 1;
        if (byRank != 0)
        {
            if (GetBattleRank(refData, byRank) is not { } current)
            {
                Diagnostics.AssertFail("CSiegeFortress::AddBattleKill: current rank");
                Diagnostics.Log(0x2000001, $"Abnormal RefSeigeFortressBattleRank!! CurBattleRank : {byRank}, PC_DB_ID : {pc.CharID}");
                return 0;
            }
            pc.SkillBlock.FindBuff(unchecked((uint)current.BindedSkillID), 0)?.End(1);
        }
        SkillData? skill = game.Skills.Find(unchecked((uint)next.BindedSkillID));
        if (skill == null)
        {
            Diagnostics.AssertFail("CSiegeFortress::AddBattleKill: skill");
            Diagnostics.Log(0x2000001, $"Can't engage buff skill of new rank!! Not exist RefSkill : {next.BindedSkillID}");
            return 0;
        }
        if (!game.SkillEngine.UseSkill(pc, skill, 0, 0))
        {
            Diagnostics.AssertFail("CSiegeFortress::AddBattleKill: UseSkill");
            Diagnostics.Log(0x2000001, $"Failed to engage buff skill of Next Battle Rank!! Skill ID :  {next.BindedSkillID}, Next Battle Rank : {byRank + 1}");
            return 0;
        }
        battle.CurRank = byNextRank;
        battle.RankUpDate = DBTimestamp.FromDateTime(game.LocalNow());
        if (byNextRank == MaxBattleRank)
        {
            Msg msg = new(MsgSiegeNotify);
            msg.WriteByte(NotifyBattleRank);
            msg.WriteByte(0);
            msg.WriteString(pc.Name);
            msg.WriteByte(byNextRank);
            if (pc.AllianceID != 0)
                SendToFortressAlliance(game, pc.AllianceID, msg);
            else
                SendToFortressGuild(game, pc.GuildID, msg);
        }
        else if (pc.AllocClientMsg(MsgSiegeNotify) is { } msg)
        {
            msg.WriteByte(NotifyBattleRank);
            msg.WriteByte(1);
            msg.WriteByte(byNextRank);
            pc.SendClientMsg(msg);
        }
        return PostBattleRecordUpdate(game, battle, true) ? 1 : 0;
    }

    // CReferenceData::GetSiegeFortressBattleRank: null for rank 0; the row of the rank (a checked
    // vector access: a rank past the rows asserts and gives null).
    private static RefSiegeFortressBattleRank? GetBattleRank(ReferenceData refData, byte byRank)
    {
        if (byRank == 0)
            return null;
        IReadOnlyList<RefSiegeFortressBattleRank> ranks = refData.SiegeFortressBattleRanks;
        if (byRank - 1 >= ranks.Count)
        {
            Diagnostics.AssertFail("CReferenceData::GetSiegeFortressBattleRank: rank " + byRank);
            return null;
        }
        return ranks[byRank - 1];
    }

    /// <summary>
    /// CSiegeFortress::CallWorldSlot33 (sub_61D140, CGameWorldMgr::Sub5F8700): the message to the
    /// members of the alliance in layer 1 of the fortress's world (SendToLayerAlliance).
    /// </summary>
    public int SendToFortressAlliance(Game game, uint dwAllianceID, Msg msg)
    {
        if (WorldID == 0xFFFF)
            Diagnostics.AssertFail("CSiegeFortress::CallWorldSlot33: world 0xFFFF");
        if (GetWorld(game) is not { } world)
        {
            Diagnostics.AssertFail("CGameWorldMgr::Sub5F8700: no world " + WorldID);
            return 0;
        }
        return world.SendToLayerAlliance(game, 1, dwAllianceID, msg);
    }

    /// <summary>
    /// Initialize_16 (PostBattleRecordAdd): a new battle record (table 0x29: the fortress, the
    /// player's CharID, the counts, rank 0, RankUpDate now) posted as QUERY_SIEGE_BATTLE_RECORD_ADD
    /// ("Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_BATTLE_RECORD_ADD"); posted, it
    /// joins the records by CharID; else it goes back to its table.
    /// </summary>
    public bool PostBattleRecordAdd(Game game, PlayerCharacter pc, int nKillCount, int nKilledCount)
    {
        if (Manager.Store.CreateRecord<InstanceSiegeFortressBattleRecord>(ShardTableSlot.SiegeFortressBattleRecord) is not { } record)
        {
            Diagnostics.AssertFail("CSiegeFortress::PostBattleRecordAdd: no record");
            return false;
        }
        record.FortressID = Rec.FortressID;
        record.CharID = unchecked((int)pc.CharID);
        record.KillCount = nKillCount;
        record.KilledCount = nKilledCount;
        record.CurRank = 0;
        record.RankUpDate = DBTimestamp.FromDateTime(game.LocalNow());
        if (PostSubQuery(game, record, null, SiegeQueryJob.KindBattleRecordAdd, 0, 0,
                "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_BATTLE_RECORD_ADD"))
        {
            _battleRecords.TryAdd(unchecked((uint)record.CharID), record);
            return true;
        }
        Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressBattleRecord, record);
        return false;
    }

    /// <summary>
    /// Initialize_17 (PostBattleRecordUpdate): unless forced, only a KillCount or KilledCount whose
    /// last digit is 1 is saved (else true); QUERY_SIEGE_BATTLE_RECORD_UPDATE of the record
    /// ("Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_BATTLE_RECOED_UPDATE").
    /// </summary>
    public bool PostBattleRecordUpdate(Game game, InstanceSiegeFortressBattleRecord battle, bool bForce)
    {
        if (!bForce && unchecked((uint)battle.KillCount) % 10 != 1 && unchecked((uint)battle.KilledCount) % 10 != 1)
            return true;
        return PostSubQuery(game, battle, null, SiegeQueryJob.KindBattleRecordUpdate, 0, 0,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_BATTLE_RECOED_UPDATE");
    }
}
