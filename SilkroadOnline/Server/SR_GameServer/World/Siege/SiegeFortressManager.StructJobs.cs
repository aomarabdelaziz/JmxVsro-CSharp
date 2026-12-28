using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Siege;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Siege;

// The structure, siege object and item forge jobs of the siege NPC request 0x705E and of the GM
// command 32 (SiegeFortressMgr.cpp chunk 58: the kinds 10 .. 24 of s_aSiegeCase,
// CGObjPC::RunSiegeGMJob).
public sealed partial class SiegeFortressManager
{
    // SiegeJob_SendError: {kind, 2, WORD error} (the send's result: 1).
    private static int SendStructError(PlayerCharacter pc, byte byKind, uint dwError)
    {
        SendJobError(pc, byKind, dwError);
        return 1;
    }

    // SiegeJob_Refuse: SiegeJob_SendError, then 0.
    private static int RefuseStruct(PlayerCharacter pc, byte byKind, uint dwError)
    {
        SendJobError(pc, byKind, dwError);
        return 0;
    }

    // The spot entry of Find0D0 (the event zones by ID): ID (+0), the structure's code name
    // (astrParam[0], +0x50) and the game world's code name (astrParam[1], +0x6C).
    private static string SpotStructCodeName(RefEventZone spot) => spot.ParamTexts[0] ?? string.Empty;
    private static string SpotWorldCodeName(RefEventZone spot) => spot.ParamTexts[1] ?? string.Empty;

    /// <summary>
    /// CReferenceData::FindFortressIDOfWorld (sub_4A21E0): the fortress of the world's config
    /// group (REF_SIEGE_FORTRESS, <see cref="FindFortressID"/>); 0 without the world or the
    /// parameter.
    /// </summary>
    internal static uint FindFortressIDOfWorld(ReferenceData refData, string worldCodeName)
    {
        if (refData.FindGameWorldByCodeName(worldCodeName) is not { } world)
            return 0;
        if (refData.GetGameWorldParamString("REF_SIEGE_FORTRESS", world.ConfigGroupCodeName128) is not { } fortressName)
            return 0;
        return FindFortressID(refData, fortressName);
    }

    // GuildMember::IsSiegeCommander / IsSiegeDeputy / IsSiegeAuthority4.
    private static bool IsSiegeCommander(GuildMember member) => member.GetSiegeAuthority() == 1;
    private static bool IsSiegeDeputy(GuildMember member) => member.GetSiegeAuthority() == 2;
    private static bool IsSiegeAuthority4(GuildMember member) => member.GetSiegeAuthority() == 4;

    /// <summary>
    /// The structure and item forge kinds of the job table (10 .. 21 and 24); false for another kind.
    /// </summary>
    private bool RunStructJob(PlayerCharacter pc, Msg msg, byte byKind, CharacterObject npc)
    {
        switch (byKind)
        {
            case 10: Sub6341B0(pc, msg); return true;
            case 11: Sub634350(pc, msg); return true;
            case 12: Sub634950(pc, msg); return true;
            case 13: SendForgeInfo(pc, msg, 13, false); return true;
            case 14: AddForge(pc, msg, 14, false, 0x08); return true;
            case 15: RemoveForge(pc, msg, 15, false, 0x08); return true;
            case 16: CollectForge(pc, msg, 16, false, 0x08); return true;
            case 17: SendForgeInfo(pc, msg, 17, true); return true;
            case 18: AddForge(pc, msg, 18, true, 0x10); return true;
            case 19: RemoveForge(pc, msg, 19, true, 0x10); return true;
            case 20: CollectForge(pc, msg, 20, true, 0x10); return true;
            case 21: Sub634C90(pc, msg, npc); return true;
            case 24: Sub634850(pc, msg); return true;
            default: return RunDungeonJob(pc, msg, byKind);
        }
    }

    /// <summary>
    /// CGObjPC::RunSiegeGMJob (0x51A4F0): the kinds 10 / 11 / 12 / 21 of the GM command 32 (the
    /// player as the NPC of the kind 21); 0 for another kind.
    /// </summary>
    public int RunSiegeGmJob(PlayerCharacter pc, Msg msg, byte byKind) => byKind switch
    {
        10 => Sub6341B0(pc, msg),
        11 => Sub634350(pc, msg),
        12 => Sub634950(pc, msg),
        21 => Sub634E30(pc, msg),
        _ => 0,
    };

    /// <summary>
    /// sub_633EC0 (the by-ID kind 22): the fortress ID; the object of the game ID must be a siege
    /// object (else 0x282A) of the player's guild (0x282C) and the player its siege commander or
    /// authority 4 (0x282E); no fortress 3. Else PostObjectRemove (its result). The error: {22, 2,
    /// WORD error}.
    /// </summary>
    /// <remarks>
    /// The original reads the guild member without checking the guild (a player of no guild
    /// matches an object of the owner 0); the port asserts and refuses with 0x282E there.
    /// </remarks>
    public int Sub633EC0(PlayerCharacter pc, Msg msg, uint dwGameID)
    {
        uint dwFortressID = msg.ReadUInt32();
        uint dwError;
        if (_game.FindObject(dwGameID) is not SiegeObject obj || !obj.IsSiegeObject)
        {
            dwError = 0x282A;
        }
        else if (pc.GuildID != obj.OwnerGuildID)
        {
            dwError = 0x282C;
        }
        else
        {
            GuildMember? member = pc.Guild?.FindMember(pc.CharID);
            if (member == null)
                Diagnostics.AssertFail("CSiegeFortressMgr::Sub633EC0: no guild member");
            if (member == null || (!IsSiegeCommander(member) && !IsSiegeAuthority4(member)))
            {
                dwError = 0x282E;
            }
            else
            {
                if (FindFortress(dwFortressID) is { } fortress)
                    return fortress.PostObjectRemove(_game, obj.SiegeObjectID, pc) ? 1 : 0;
                dwError = 3;
            }
        }
        return SendStructError(pc, 22, dwError);
    }

    /// <summary>
    /// sub_634020 (the by-ID kind 23): the fortress ID; the object of the game ID must be a
    /// barricade (TypeID 1-2-5-6, else 0x282B) of the player's guild (0x282C) and the player its
    /// siege commander, deputy or authority 4 (0x282F); a missing fortress or a structure in state
    /// 1 gives 3. Else the structure's HP become 0, its state 1, and PostStructRemove's result is
    /// returned. The error: {23, 2, WORD error}.
    /// </summary>
    /// <remarks>The guild member deviation of <see cref="Sub633EC0"/> (0x282F here).</remarks>
    public int Sub634020(PlayerCharacter pc, Msg msg, uint dwGameID)
    {
        uint dwFortressID = msg.ReadUInt32();
        uint dwError;
        if (_game.FindObject(dwGameID) is not SiegeStructObject obj || !obj.IsSiegeStructOfType(6))
        {
            dwError = 0x282B;
        }
        else if (pc.GuildID != obj.OwnerGuildID)
        {
            dwError = 0x282C;
        }
        else
        {
            GuildMember? member = pc.Guild?.FindMember(pc.CharID);
            if (member == null)
                Diagnostics.AssertFail("CSiegeFortressMgr::Sub634020: no guild member");
            if (member == null || (!IsSiegeCommander(member) && !IsSiegeDeputy(member) && !IsSiegeAuthority4(member)))
            {
                dwError = 0x282F;
            }
            else if (FindFortress(dwFortressID) is not { } fortress || obj.State == 1)
            {
                dwError = 3;
            }
            else
            {
                obj.SetCurHP(0);
                obj.SetState(_game, 1, false);
                return fortress.PostStructRemove(_game, obj.RefEventStructID, pc) ? 1 : 0;
            }
        }
        return SendStructError(pc, 23, dwError);
    }

    /// <summary>
    /// sub_6341B0 (kind 10): the fortress ID and the spot ID. No spot entry 3, no reference object
    /// of its structure 0x281E, a structure not of TypeID 1-2-5-6 0x281F, a spot of another fortress
    /// 0x2820; else BuildStruct of the structure for the player's guild (its result ignored) when the
    /// fortress exists, and 1. The error: {10, 2, WORD error} and 0.
    /// </summary>
    public int Sub6341B0(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        uint dwSpotID = msg.ReadUInt32();
        ReferenceData refData = _game.Services.RefData;
        uint dwError;
        if (refData.EventZones.GetValueOrDefault(dwSpotID) is not { } spot)
        {
            dwError = 3;
        }
        else if (refData.FindRefObjByCodeName(SpotStructCodeName(spot)) is not RefObjChar refObj)
        {
            dwError = 0x281E;
        }
        else if (!RefTypeID.Is(refObj.TypeID, 1, 1, 2, 5, 6))
        {
            dwError = 0x281F;
        }
        else if (FindFortressIDOfWorld(refData, SpotWorldCodeName(spot)) != dwFortressID)
        {
            dwError = 0x2820;
        }
        else
        {
            FindFortress(dwFortressID)?.BuildStruct(_game, pc, pc.GuildID, dwSpotID, unchecked((uint)refObj.ID), unchecked((uint)refObj.MaxHP));
            return 1;
        }
        return RefuseStruct(pc, 10, dwError);
    }

    /// <summary>
    /// sub_634350 (kind 11): the upgrade of a structure: the fortress ID, the spot ID and the level
    /// 0 .. 3. The checks in order: the spot entry (3), the reference object of its structure
    /// (0x2821), a barricade 1-2-5-6 (0x2822), not 1-2-5-5 while a siege runs (0x2818), the level
    /// (0x2824), the spot's fortress (0x2823), the fortress and its structure on the spot (3), full
    /// HP (0x2839), the structure's reference, its upgrade entry and the level's reference, the
    /// player's guild and member (3), a siege commander or authority 4 (0x2833), ReqLevel1 of the
    /// upgrade (0x2834), Except_1 of the structure against the gold (0x2835), Except_2 against the
    /// guild's GP (0x2836), Except_3 against the minutes since the structure was made (0x2837). Then
    /// the request of the upgrade (the structure's owner guild, its MaxHP, MakeDate now) goes to
    /// AddRequest (its result ignored): 1. The error: {11, 2, WORD error} and 0.
    /// </summary>
    public int Sub634350(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        uint dwSpotID = msg.ReadUInt32();
        ReferenceData refData = _game.Services.RefData;
        if (refData.EventZones.GetValueOrDefault(dwSpotID) is not { } spot)
            return RefuseStruct(pc, 11, 3);
        if (refData.FindRefObjByCodeName(SpotStructCodeName(spot)) is not RefObjChar refObj)
            return RefuseStruct(pc, 11, 0x2821);
        if (RefTypeID.Is(refObj.TypeID, 1, 1, 2, 5, 6))
            return RefuseStruct(pc, 11, 0x2822);
        if (!RefTypeID.Is(refObj.TypeID, 1, 1, 2, 5, 5) && IsSiegeRunning)
            return RefuseStruct(pc, 11, 0x2818);
        byte byLevel = msg.ReadByte();
        if (byLevel > 3)
            return RefuseStruct(pc, 11, 0x2824);
        if (dwFortressID != FindFortressIDOfWorld(refData, SpotWorldCodeName(spot)))
            return RefuseStruct(pc, 11, 0x2823);
        if (FindFortress(dwFortressID) is not { } fortress)
            return RefuseStruct(pc, 11, 3);
        if (fortress.FindStruct(spot.ID) is not { } obj || obj.RefEventStructID != spot.ID)
            return RefuseStruct(pc, 11, 3);
        if (obj.CurHP != obj.MaxHP)
            return RefuseStruct(pc, 11, 0x2839);
        if (obj.Ref is not RefObjChar structRef)
            return RefuseStruct(pc, 11, 3);
        if (FindStructUpgrade(refData, obj.CodeName) is not { } upgrade)
            return RefuseStruct(pc, 11, 3);
        if (refData.FindRefObjByCodeName(upgrade.UpgradeStructNames[byLevel]) is not RefObjChar newRef)
            return RefuseStruct(pc, 11, 3);
        if (pc.Guild is not { } guild || guild.FindMember(pc.CharID) is not { } member)
            return RefuseStruct(pc, 11, 3);
        if (!IsSiegeCommander(member) && !IsSiegeAuthority4(member))
            return RefuseStruct(pc, 11, 0x2833);
        if (newRef.ReqLevel[0].Level > pc.Level)
            return RefuseStruct(pc, 11, 0x2834);
        if (unchecked((uint)structRef.Except[0]) > pc.Record.RemainGold)
            return RefuseStruct(pc, 11, 0x2835);
        if (unchecked((uint)structRef.Except[1]) > unchecked((uint)(guild.Record?.GatheredSP ?? 0)))
            return RefuseStruct(pc, 11, 0x2836);
        DateTime now = _game.LocalNow();
        DateTime current = new(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second);
        uint dwMinutes = unchecked((uint)(long)(current - SiegeFortress.ToDateTime(obj.MakeDate)).TotalMinutes);
        if (unchecked((uint)structRef.Except[2]) > dwMinutes)
            return RefuseStruct(pc, 11, 0x2837);
        SiegeStructRequest request = new()
        {
            FortressID = dwFortressID,
            OwnerGuildID = obj.OwnerGuildID,
            RefEventStructID = spot.ID,
            RefObjID = unchecked((uint)newRef.ID),
            HP = newRef.MaxHP,
            State = 0,
            MakeDate = BSLib.DB.DBTimestamp.FromDateTime(now),
        };
        fortress.AddRequest(_game, pc, request, byLevel);
        return 1;
    }

    /// <summary>
    /// sub_634850 (kind 24): {24, 1, the fortress ID, WriteStructRemainTimes} and 1 for a fortress,
    /// else {24, 2, WORD 3} and 0.
    /// </summary>
    public int Sub634850(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        Msg? ack = pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer);
        ack?.WriteByte(24);
        if (FindFortress(dwFortressID) is { } fortress)
        {
            if (ack != null)
            {
                ack.WriteByte(1);
                ack.WriteUInt32(dwFortressID);
                fortress.WriteStructRemainTimes(ack, _game.LocalNow());
                pc.SendClientMsg(ack);
            }
            return 1;
        }
        if (ack != null)
        {
            ack.WriteByte(2);
            ack.WriteUInt16(3);
            pc.SendClientMsg(ack);
        }
        return 0;
    }

    /// <summary>
    /// sub_634950 (kind 12): the repair of a structure: the fortress ID and the spot ID. While a
    /// siege runs 0x2818, no spot entry or structure 3, no reference object 0x2825, a spot of
    /// another fortress 0x2826, no gold 0x2830; without the fortress 1 and no answer. A destroyed
    /// structure must be revivable (0x2832) and its CostRevive comes off the gold first (0x2830
    /// when it is more). CalcRepair's error is answered. Without HP to add the structure revives
    /// with 1 HP when it was destroyed (else 0x2830); otherwise the cost and the revive cost become
    /// the pending gold (CLAMP 1 .. the player's gold, logged "CLAMP() ==> min(%.3f) exceeded
    /// max(%.3f) value), File: %s, Line: %d" with line 3891) and the HP are added. Then the state 0
    /// (forced) and PostStructUpdate with 12 (its result ignored): 1. The error: {12, 2, WORD
    /// error} and 0.
    /// </summary>
    public int Sub634950(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        uint dwSpotID = msg.ReadUInt32();
        if (IsSiegeRunning)
            return RefuseStruct(pc, 12, 0x2818);
        ReferenceData refData = _game.Services.RefData;
        if (refData.EventZones.GetValueOrDefault(dwSpotID) is not { } spot)
            return RefuseStruct(pc, 12, 3);
        if (refData.FindRefObjByCodeName(SpotStructCodeName(spot)) == null)
            return RefuseStruct(pc, 12, 0x2825);
        if (dwFortressID != FindFortressIDOfWorld(refData, SpotWorldCodeName(spot)))
            return RefuseStruct(pc, 12, 0x2826);
        if (FindFortress(dwFortressID) is not { } fortress)
            return 1;
        if (fortress.FindStruct(dwSpotID) is not { } obj)
            return RefuseStruct(pc, 12, 3);
        long nGold = pc.Record.RemainGold;
        if (nGold <= 0)
            return RefuseStruct(pc, 12, 0x2830);
        uint dwRevive = 0;
        if (obj.CurHP == 0)
        {
            if (!obj.CanRevive)
                return RefuseStruct(pc, 12, 0x2832);
            if (obj.Ref == null)
                Diagnostics.AssertFail("CSiegeFortressMgr::Sub634950: no reference");
            dwRevive = unchecked((uint)(obj.Ref?.CostRevive ?? 0));
            if (dwRevive > nGold)
                return RefuseStruct(pc, 12, 0x2830);
            nGold -= dwRevive;
            if (nGold < 0)
                Diagnostics.AssertFail("CSiegeFortressMgr::Sub634950: gold");
        }
        uint dwCost = obj.CalcRepair(nGold, out int nHP, out ushort wError);
        if (wError != 1)
            return RefuseStruct(pc, 12, wError);
        if (nHP == 0)
        {
            if (dwRevive == 0)
                return RefuseStruct(pc, 12, 0x2830);
            obj.Recover(1, 0, 0x200);
        }
        else
        {
            uint dwTotal = unchecked(dwCost + dwRevive);
            long nMax = pc.Record.RemainGold;
            long nPending;
            if (nMax < 1)
            {
                Diagnostics.Log(0x2000001, string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"CLAMP() ==> min({1.0:F3}) exceeded max({(double)nMax:F3}) value), File: D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\SiegeFortressMgr.cpp, Line: {3891}"));
                nPending = 1;
            }
            else
            {
                nPending = dwTotal < 1 ? 1 : dwTotal;
            }
            nMax = pc.Record.RemainGold;
            if (nPending >= nMax)
                nPending = nMax;
            obj.PendingGold = unchecked((int)nPending);
            obj.Recover(nHP, 0, 0x200);
        }
        obj.SetState(_game, 0, true);
        fortress.PostStructUpdate(_game, pc, obj, 0x0C);
        return 1;
    }

    /// <summary>
    /// sub_634C90 (kind 21): the fortress ID and the new state (WORD). The NPC's reference names
    /// its event zone (OrgObjCodeName128); no reference 3, no zone 0x2828 (0x2827 for a state other
    /// than 0), a zone of another fortress 0x2829, no structure on the zone's spot 3, a structure
    /// whose state has bit 0 set 0x283C (the error: {21, 2, WORD error}). Without the fortress 0.
    /// Else SetState; PostStructUpdate with 0x15 when the state was sent.
    /// </summary>
    public int Sub634C90(PlayerCharacter pc, Msg msg, CharacterObject npc)
    {
        uint dwFortressID = msg.ReadUInt32();
        ushort wState = msg.ReadUInt16();
        ReferenceData refData = _game.Services.RefData;
        if (npc.Ref is not { } refObj)
            return SendStructError(pc, 21, 3);
        if (refData.FindEventZoneByName(refObj.OrgObjCodeName128) is not { } zone)
            return SendStructError(pc, 21, (ushort)(0x2828 - (wState != 0 ? 1 : 0)));
        if (dwFortressID != FindFortressIDOfWorld(refData, SpotWorldCodeName(zone)))
            return SendStructError(pc, 21, 0x2829);
        if (FindFortress(dwFortressID) is not { } fortress)
            return 0;
        if (fortress.FindStruct(zone.ID) is not { } obj)
            return SendStructError(pc, 21, 3);
        if ((obj.State & 1) != 0)
            return SendStructError(pc, 21, 0x283C);
        if (obj.SetState(_game, wState, false))
            return fortress.PostStructUpdate(_game, pc, obj, 0x15) ? 1 : 0;
        return 0;
    }

    /// <summary>
    /// sub_634E30 (the GM command's kind 21): the fortress ID, the spot ID and the state (BYTE, 0
    /// or 2; any other: 0). No spot entry, a spot of another fortress or no structure on the spot:
    /// 0; without the fortress 1. Else SetState and, when it was sent, PostStructUpdate with 0x15
    /// for the GM (its result ignored): 1.
    /// </summary>
    public int Sub634E30(PlayerCharacter gm, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        uint dwSpotID = msg.ReadUInt32();
        byte byState = msg.ReadByte();
        if (byState != 2 && byState != 0)
            return 0;
        ReferenceData refData = _game.Services.RefData;
        if (refData.EventZones.GetValueOrDefault(dwSpotID) is not { } spot)
            return 0;
        if (dwFortressID != FindFortressIDOfWorld(refData, SpotWorldCodeName(spot)))
            return 0;
        if (FindFortress(dwFortressID) is not { } fortress)
            return 1;
        if (fortress.FindStruct(spot.ID) is not { } obj)
            return 0;
        if (obj.SetState(_game, byState, false))
            fortress.PostStructUpdate(_game, gm, obj, 0x15);
        return 1;
    }

    // SiegeForgeJob_CheckGuild: the owner guild of the fortress is the player's (else 0x2806) and
    // the player its master or has the authority bit (else 0x2817); 0 when allowed.
    private uint CheckForgeGuild(SiegeFortress fortress, PlayerCharacter pc, byte byAuthority)
    {
        if (fortress.GetOwnerGuild(_game) is not { } guild || guild.GetID() != pc.GuildID)
            return 0x2806;
        GuildMember? member = guild.FindMember(pc.CharID);
        if (member?.IsMaster != true && ((member?.GetSiegeAuthority() ?? 0) & byAuthority) == 0)
            return 0x2817;
        return 0;
    }

    /// <summary>
    /// SiegeForgeJob_SendInfo (sub_6324A0 kind 13 / sub_632580 kind 17): {kind, 1, fortress ID,
    /// the forge info (WriteItemForgeInfo0 / 1)} or {kind, 2, WORD 3}.
    /// </summary>
    private void SendForgeInfo(PlayerCharacter pc, Msg msg, byte byKind, bool bForgeKind)
    {
        Msg? ack = pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer);
        ack?.WriteByte(byKind);
        uint dwFortressID = msg.ReadUInt32();
        if (ack == null)
            return;
        if (FindFortress(dwFortressID) is { } fortress)
        {
            ack.WriteByte(1);
            ack.WriteUInt32(dwFortressID);
            fortress.WriteItemForgeInfo(_game, ack, bForgeKind);
        }
        else
        {
            ack.WriteByte(2);
            ack.WriteUInt16(3);
        }
        pc.SendClientMsg(ack);
    }

    /// <summary>
    /// SiegeForgeJob_Remove (sub_632E50 kind 15 / sub_632FE0 kind 19): the fortress ID and the
    /// ItemRefID. While a siege runs 0x2818; no fortress 3; the guild checks; no forge of the kind
    /// 0x2819; a forge of another item 3. Else PostItemForgeRemove (a failed post: 2).
    /// </summary>
    private void RemoveForge(PlayerCharacter pc, Msg msg, byte byKind, bool bForgeKind, byte byAuthority)
    {
        uint dwFortressID = msg.ReadUInt32();
        uint dwItemRefID = msg.ReadUInt32();
        uint dwError;
        if (IsSiegeRunning)
        {
            dwError = 0x2818;
        }
        else
        {
            if (FindFortress(dwFortressID) is not { } fortress)
            {
                SendJobError(pc, byKind, 3);
                return;
            }
            dwError = CheckForgeGuild(fortress, pc, byAuthority);
            if (dwError == 0)
            {
                if (fortress.FindItemForge(_game.Services.RefData, bForgeKind) is not { } forge)
                    dwError = 0x2819;
                else if (unchecked((uint)forge.ItemRefID) != dwItemRefID)
                    dwError = 3;
                else if (fortress.PostItemForgeRemove(_game, pc, unchecked((int)dwItemRefID)))
                    return;
                else
                    dwError = 2;
            }
        }
        SendJobError(pc, byKind, dwError);
    }

    /// <summary>
    /// SiegeForgeJob_Collect (sub_633170 kind 16 / sub_6333C0 kind 20): the fortress ID, the
    /// ItemRefID and the count (WORD). While a siege runs 0x2818; no fortress 3; the guild checks;
    /// no forge of the kind 0x2819; a forge of another item 3; not finished 0x281A; a count above
    /// the amount or the item's MaxStack 0x281B; no empty inventory slot 0x281C. Else
    /// PostItemForgeCollect (a failed post: 2).
    /// </summary>
    private void CollectForge(PlayerCharacter pc, Msg msg, byte byKind, bool bForgeKind, byte byAuthority)
    {
        uint dwFortressID = msg.ReadUInt32();
        uint dwItemRefID = msg.ReadUInt32();
        ushort wCount = msg.ReadUInt16();
        uint dwError;
        if (IsSiegeRunning)
        {
            dwError = 0x2818;
        }
        else
        {
            if (FindFortress(dwFortressID) is not { } fortress)
            {
                SendJobError(pc, byKind, 3);
                return;
            }
            dwError = CheckForgeGuild(fortress, pc, byAuthority);
            if (dwError == 0)
            {
                if (fortress.FindItemForge(_game.Services.RefData, bForgeKind) is not { } forge)
                {
                    dwError = 0x2819;
                }
                else if (unchecked((uint)forge.ItemRefID) != dwItemRefID)
                {
                    dwError = 3;
                }
                else if (forge.Finished == 0)
                {
                    dwError = 0x281A;
                }
                else
                {
                    RefObjItem? refItem = _game.Services.RefData.FindRefObj(unchecked((int)dwItemRefID)) as RefObjItem;
                    if (refItem == null)
                        Diagnostics.AssertFail("SiegeForgeJob_Collect: item " + dwItemRefID);
                    if (unchecked((ushort)forge.Amount) < wCount || (uint)(refItem?.MaxStack ?? 0) < wCount)
                        dwError = 0x281B;
                    else if (pc.FindEmptySlotNum(0, out _) == 0)
                        dwError = 0x281C;
                    else if (fortress.PostItemForgeCollect(_game, pc, forge, wCount))
                        return;
                    else
                        dwError = 2;
                }
            }
        }
        SendJobError(pc, byKind, dwError);
    }

    /// <summary>
    /// SiegeForgeJob_Add (sub_632660 kind 14 / sub_632A50 kind 18): the fortress ID, the ItemRefID
    /// and the count (WORD). While a siege runs 0x2818; no fortress 3; a forge of the kind already
    /// 0x280A; the guild checks (0x2806 / 0x2817); no forge row of the item at the fortress 3; an
    /// item of the wrong kind 3; a count above 20 0x2816. The costs are the row's gold, GP and
    /// minutes times the count, times 0.85 when a member of the owner guild has the authority,
    /// truncated; gold above the player's 0x280F, GP above the guild's 0x280E. Else
    /// PostItemForgeAdd from now to now + the time (a failed post: 2).
    /// </summary>
    private void AddForge(PlayerCharacter pc, Msg msg, byte byKind, bool bForgeKind, byte byAuthority)
    {
        uint dwFortressID = msg.ReadUInt32();
        uint dwItemRefID = msg.ReadUInt32();
        ushort wCount = msg.ReadUInt16();
        if (IsSiegeRunning)
        {
            SendJobError(pc, byKind, 0x2818);
            return;
        }
        if (FindFortress(dwFortressID) is not { } fortress)
        {
            SendJobError(pc, byKind, 3);
            return;
        }
        ReferenceData refData = _game.Services.RefData;
        if (fortress.FindItemForge(refData, bForgeKind) != null)
        {
            SendJobError(pc, byKind, 0x280A);
            return;
        }
        if (fortress.GetOwnerGuild(_game) is not { } guild || guild.GetID() != pc.GuildID)
        {
            SendJobError(pc, byKind, 0x2806);
            return;
        }
        GuildMember? member = guild.FindMember(pc.CharID);
        if (member?.IsMaster != true && ((member?.GetSiegeAuthority() ?? 0) & byAuthority) == 0)
        {
            SendJobError(pc, byKind, 0x2817);
            return;
        }
        RefSiegeFortressItemForge? row = null;
        foreach (RefSiegeFortressItemForge candidate in refData.SiegeFortressItemForges[unchecked((int)dwFortressID)])
        {
            if (unchecked((uint)candidate.RefItemID) == dwItemRefID)
            {
                row = candidate;
                break;
            }
        }
        if (row == null)
        {
            SendJobError(pc, byKind, 3);
            return;
        }
        ushort wTypeID = refData.FindRefObj(unchecked((int)dwItemRefID))?.TypeID ?? 0;
        bool bType = RefTypeID.Is(wTypeID, 0, 3, 3) && (wTypeID & 0xF800) == 0x1000;
        if (bType != bForgeKind)
        {
            SendJobError(pc, byKind, 3);
            return;
        }
        if (wCount > 20)
        {
            SendJobError(pc, byKind, 0x2816);
            return;
        }
        float fRate = guild.HasMemberWithSiegeAuthority(byAuthority) ? 0.85f : 1.0f;
        uint dwCount = wCount;
        uint dwGold = unchecked((uint)(long)((double)unchecked(dwCount * (uint)row.ReqGold) * fRate));
        int nGP = unchecked((int)(long)((double)unchecked(dwCount * (uint)row.ReqGP) * fRate));
        if (pc.Record.RemainGold < dwGold)
        {
            SendJobError(pc, byKind, 0x280F);
            return;
        }
        if ((guild.Record?.GatheredSP ?? 0) < nGP)
        {
            SendJobError(pc, byKind, 0x280E);
            return;
        }
        uint dwSeconds = unchecked((uint)(long)((double)unchecked(60 * dwCount * (uint)row.ForgeTimeMin) * fRate));
        DateTime now = _game.LocalNow();
        DateTime start = new(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second);
        DateTime finish = start.AddSeconds(unchecked((int)dwSeconds));
        if (fortress.PostItemForgeAdd(_game, BSLib.DB.DBTimestamp.FromDateTime(finish), pc, dwItemRefID, wCount,
                BSLib.DB.DBTimestamp.FromDateTime(start), dwGold, unchecked((uint)nGP)))
            return;
        SendJobError(pc, byKind, 2);
    }
}
