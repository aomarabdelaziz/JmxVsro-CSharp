using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.World.Siege;

// The jobs of the siege NPC request 0x705E (SiegeFortressMgr.cpp: the kinds 0 .. 8 and 25 .. 27 of
// the job table s_aSiegeCase, GObjPC_MsgHandler.cpp:1380).
public sealed partial class SiegeFortressManager
{
    // SiegeJob_SendError: {kind, 2, WORD error} to the player.
    private static void SendJobError(PlayerCharacter pc, byte byKind, uint dwError)
    {
        if (pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer) is not { } ack)
            return;
        ack.WriteByte(byKind);
        ack.WriteByte(2);
        ack.WriteUInt16(unchecked((ushort)dwError));
        pc.SendClientMsg(ack);
    }

    /// <summary>
    /// The job of a kind of the table (s_aSiegeCase): the kinds 0 .. 8 and 25 .. 27 here, the
    /// structure and item forge kinds 10 .. 21 and 24 (<see cref="RunStructJob"/>), the bless buff
    /// and dungeon kinds 28 .. 32 (<see cref="RunDungeonJob"/>). False for a kind without a job
    /// (9, 22, 23 and 33 or more, which the caller never passes).
    /// </summary>
    public bool RunNpcJob(PlayerCharacter pc, Msg msg, byte byKind, NpcNpcObject npc)
    {
        switch (byKind)
        {
            case 0: Sub62F4E0(pc, msg); return true;
            case 1: Sub62F640(pc, msg); return true;
            case 2: Sub62F7C0(pc, msg); return true;
            case 3: Sub632020(pc, msg); return true;
            case 4: Sub632100(pc, msg); return true;
            case 5: Sub6322A0(pc, msg); return true;
            case 6: Sub633610(pc); return true;
            case 7: Sub633910(pc, msg, npc); return true;
            case 8: Sub633C40(pc, msg, npc); return true;
            case 25: Sub62F940(pc, msg); return true;
            case 26: Sub62FA80(pc, msg); return true;
            case 27: Sub62FD50(pc, msg); return true;
            default: return RunStructJob(pc, msg, byKind, npc);
        }
    }

    /// <summary>
    /// sub_62F4E0 (kind 0): {0, 1, WriteTaxInfo} for a fortress, else {0, 2, WORD 3}. A tax income
    /// other than the record's Tax is saved first (PostTaxAccumulate; "Failed Update Accumulated
    /// Tax[COLLECT_TAX] 2"), set to the Tax and logged ("Before COLLECT_TAX DB work 2 :: CurrentTax
    /// = %I64d").
    /// </summary>
    public void Sub62F4E0(PlayerCharacter pc, Msg msg)
    {
        Msg? ack = pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer);
        ack?.WriteByte(0);
        uint dwFortressID = msg.ReadUInt32();
        if (FindFortress(dwFortressID) is { } fortress)
        {
            ack?.WriteByte(1);
            if (ack != null)
                fortress.WriteTaxInfo(ack);
            if (fortress.TaxIncome != fortress.Tax)
            {
                if (!fortress.PostTaxAccumulate(_game))
                    Util.Diagnostics.Log(LogFlags.Fatal, "Failed Update Accumulated Tax[COLLECT_TAX] 2");
                fortress.TaxIncome = fortress.Tax;
                Util.Diagnostics.Log(LogFlags.FatalToFile, $"Before COLLECT_TAX DB work 2 :: CurrentTax = {fortress.Tax}");
            }
        }
        else
        {
            ack?.WriteByte(2);
            ack?.WriteUInt16(3);
        }
        if (ack != null)
            pc.SendClientMsg(ack);
    }

    /// <summary>
    /// sub_62F640 (kind 1): the fortress and the new tax ratio (-20 .. 20, else 0x2815); outside the
    /// tax period 0x2808, no fortress 3, the same ratio 0x2838, the owner check, else PostTaxRatio
    /// (no answer; 0 becomes the error 2). The error: {1, 2, WORD error}.
    /// </summary>
    public void Sub62F640(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        short nTaxRatio = unchecked((short)msg.ReadUInt16());
        uint dwError;
        if (unchecked((ushort)(nTaxRatio + 20)) > 40)
        {
            dwError = 0x2815;
        }
        else if (!IsTaxPeriod)
        {
            dwError = 0x2808;
        }
        else if (FindFortress(dwFortressID) is not { } fortress)
        {
            dwError = 3;
        }
        else if (unchecked((short)fortress.TaxRatio) == nTaxRatio)
        {
            dwError = 0x2838;
        }
        else
        {
            dwError = fortress.CheckOwnerMaster(_game, pc);
            if (dwError == 0)
            {
                if (fortress.PostTaxRatio(_game, pc, nTaxRatio))
                    return;
                dwError = 2;
            }
        }
        SendJobError(pc, 1, dwError);
    }

    /// <summary>
    /// sub_62F7C0 (kind 2): the fortress and the tax to collect (below 0: 0); outside the tax
    /// period 0x2808, no fortress 3, the owner check, else PostTaxCollect (no answer; 0: error 2).
    /// The error: {2, 2, WORD error}.
    /// </summary>
    public void Sub62F7C0(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        long nTax = unchecked((long)msg.ReadUInt64());
        if (nTax < 0)
            nTax = 0;
        uint dwError;
        if (!IsTaxPeriod)
        {
            dwError = 0x2808;
        }
        else if (FindFortress(dwFortressID) is not { } fortress)
        {
            dwError = 3;
        }
        else
        {
            dwError = fortress.CheckOwnerMaster(_game, pc);
            if (dwError == 0)
            {
                if (fortress.PostTaxCollect(_game, pc, nTax))
                    return;
                dwError = 2;
            }
        }
        SendJobError(pc, 2, dwError);
    }

    /// <summary>sub_632020 (kind 3): {3, 1, NPCHired} for a fortress, else {3, 2, WORD 3}.</summary>
    public void Sub632020(PlayerCharacter pc, Msg msg)
    {
        Msg? ack = pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer);
        ack?.WriteByte(3);
        uint dwFortressID = msg.ReadUInt32();
        if (FindFortress(dwFortressID) is { } fortress)
        {
            ack?.WriteByte(1);
            ack?.WriteByte(fortress.NPCHired);
        }
        else
        {
            ack?.WriteByte(2);
            ack?.WriteUInt16(3);
        }
        if (ack != null)
            pc.SendClientMsg(ack);
    }

    /// <summary>
    /// sub_632100 (kind 4): the fortress and the NPC bits to hire; a running siege 0x2818, no
    /// fortress 3, the owner check, a bit hired already 0x2809, less than 30000 gold 0x280F, less
    /// than 3000 GatheredSP of the owner guild 0x280E, else PostHiredNPC with the old and new bits
    /// (no answer; 0: error 2). The error: {4, 2, WORD error}.
    /// </summary>
    public void Sub632100(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        byte byHire = msg.ReadByte();
        uint dwError;
        if (IsSiegeRunning)
        {
            dwError = 0x2818;
        }
        else if (FindFortress(dwFortressID) is not { } fortress)
        {
            dwError = 3;
        }
        else
        {
            dwError = fortress.CheckOwnerMaster(_game, pc);
            if (dwError == 0)
            {
                byte byHired = fortress.NPCHired;
                if ((byHired & byHire) != 0)
                    dwError = 0x2809;
                else if (pc.Record.RemainGold < 30000)
                    dwError = 0x280F;
                else if ((fortress.GetOwnerGuild(_game)?.Record?.GatheredSP ?? 0) < 3000)
                    dwError = 0x280E;
                else if (fortress.PostHiredNPC(_game, pc, unchecked((byte)(byHire | byHired))))
                    return;
                else
                    dwError = 2;
            }
        }
        SendJobError(pc, 4, dwError);
    }

    /// <summary>
    /// sub_6322A0 (kind 5): {5, 1, the previous and the next siege begin (month, day, day of the
    /// week, hour, minute as bytes), WriteHasOpenRequest} for a fortress, else {5, 2, WORD 3}.
    /// </summary>
    public void Sub6322A0(PlayerCharacter pc, Msg msg)
    {
        Msg? ack = pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer);
        ack?.WriteByte(5);
        uint dwFortressID = msg.ReadUInt32();
        if (FindFortress(dwFortressID) is { } fortress)
        {
            ShardInfo info = ShardInfo;
            ack?.WriteByte(1);
            if (ack != null)
            {
                WriteScheduleDay(ack, info.PrevSiegeBegin);
                WriteScheduleDay(ack, info.SiegeBegin);
                fortress.WriteHasOpenRequest(ack);
            }
        }
        else
        {
            ack?.WriteByte(2);
            ack?.WriteUInt16(3);
        }
        if (ack != null)
            pc.SendClientMsg(ack);
    }

    private static void WriteScheduleDay(Msg msg, SystemTime time)
    {
        msg.WriteByte(unchecked((byte)time.Month));
        msg.WriteByte(unchecked((byte)time.Day));
        msg.WriteByte(unchecked((byte)time.DayOfWeek));
        msg.WriteByte(unchecked((byte)time.Hour));
        msg.WriteByte(unchecked((byte)time.Minute));
    }

    /// <summary>
    /// sub_633610 (kind 6): no guild {6, 2, WORD 0x280B}; else {6, 1, the siege begin and end and
    /// the request period's begin and end (month, day, hour, minute as bytes), then 1 + FortressID
    /// + type of the guild's request, or 0}.
    /// </summary>
    public void Sub633610(PlayerCharacter pc)
    {
        if (pc.Guild is not { } guild)
        {
            SendJobError(pc, 6, 0x280B);
            return;
        }
        if (pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer) is not { } ack)
            return;
        ack.WriteByte(6);
        ack.WriteByte(1);
        ShardInfo info = ShardInfo;
        foreach (SystemTime time in (ReadOnlySpan<SystemTime>)[info.SiegeBegin, info.SiegeEnd, info.PeriodBegin, info.PeriodEnd])
        {
            ack.WriteByte(unchecked((byte)time.Month));
            ack.WriteByte(unchecked((byte)time.Day));
            ack.WriteByte(unchecked((byte)time.Hour));
            ack.WriteByte(unchecked((byte)time.Minute));
        }
        if (FindRequestOfGuild(guild.GetID()) is not { } request)
        {
            ack.WriteByte(0);
        }
        else
        {
            ack.WriteByte(1);
            ack.WriteUInt32(unchecked((uint)request.FortressID));
            ack.WriteByte(request.RequestType);
        }
        pc.SendClientMsg(ack);
    }

    /// <summary>CReferenceData::IsFortressRequestNPC (sub_63BBC0): the fortress's RequestNPCName128 is the code name (the case ignored).</summary>
    public static bool IsFortressRequestNPC(ReferenceData refData, uint dwFortressID, string codeName)
    {
        foreach (RefSiegeFortress row in refData.SiegeFortresses)
        {
            if (unchecked((uint)row.FortressID) != dwFortressID)
                continue;
            if (string.Equals(row.RequestNPCName128, codeName, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>
    /// sub_633910 (kind 7): the fortress and the request type. Outside the request period 0x2814,
    /// no fortress 3, not the fortress's request NPC 0x283A, no guild 0x280B, a guild that holds a
    /// fortress or this one 0x2811, a type other than its alliance state with the owner 0x2812, not
    /// the master 0x2807, a guild level below 3 0x280C, fewer than 7 members (the low byte) 0x280D,
    /// for type 0 less gold than the RequestFee 0x280F, a request already made 0x2810; else
    /// PostRequestAdd (no answer; 0: error 2). The error: {7, 2, WORD error}.
    /// </summary>
    public void Sub633910(PlayerCharacter pc, Msg msg, NpcNpcObject npc)
    {
        uint dwFortressID = msg.ReadUInt32();
        byte byType = msg.ReadByte();
        if (!IsRequestPeriod)
        {
            SendJobError(pc, 7, 0x2814);
            return;
        }
        if (FindFortress(dwFortressID) is not { } fortress)
        {
            SendJobError(pc, 7, 3);
            return;
        }
        if (!IsFortressRequestNPC(_game.Services.RefData, dwFortressID, npc.Ref?.CodeName128 ?? string.Empty))
        {
            SendJobError(pc, 7, 0x283A);
            return;
        }
        uint dwError;
        Guild? guild = pc.Guild;
        if (guild == null)
            dwError = 0x280B;
        else if (HasFortress(guild.GetID()))
            dwError = 0x2811;
        else if (fortress.GuildID == guild.GetID())
            dwError = 0x2811;
        else if (byType != (fortress.IsAllianceGuild(_game, guild.GetID()) ? 1u : 0u))
            dwError = 0x2812;
        else if (!guild.IsMemberMaster(pc.CharID))
            dwError = 0x2807;
        else if (guild.LevelChecked < 3)
            dwError = 0x280C;
        else if (unchecked((byte)guild.Members.Count) < 7)
            dwError = 0x280D;
        else
        {
            bool bGold = true;
            if (byType == 0)
            {
                RefSiegeFortress? refFortress = fortress.GetRef(_game.Services.RefData);
                if (refFortress == null)
                    Util.Diagnostics.AssertFail("CSiegeFortressMgr::Sub633910: no reference row");
                bGold = pc.Record.RemainGold >= unchecked((long)(uint)(refFortress?.RequestFee ?? 0));
            }
            if (!bGold)
                dwError = 0x280F;
            else if (FindRequestOfGuild(guild.GetID()) != null)
                dwError = 0x2810;
            else if (fortress.PostRequestAdd(_game, guild.GetID(), pc, byType))
                return;
            else
                dwError = 2;
        }
        SendJobError(pc, 7, dwError);
    }

    /// <summary>
    /// sub_633C40 (kind 8): the fortress. Outside the request period 0x2814, no fortress 3, not
    /// the fortress's request NPC 0x283B, no guild 0x280B, not the master 0x2807, the fortress's
    /// own guild 0x2811, no request 0x2813, a request at another fortress 3; else
    /// PostRequestRemove of the player's guild (no answer; 0: error 2). The error: {8, 2, WORD error}.
    /// </summary>
    public void Sub633C40(PlayerCharacter pc, Msg msg, NpcNpcObject npc)
    {
        uint dwFortressID = msg.ReadUInt32();
        if (!IsRequestPeriod)
        {
            SendJobError(pc, 8, 0x2814);
            return;
        }
        if (FindFortress(dwFortressID) is not { } fortress)
        {
            SendJobError(pc, 8, 3);
            return;
        }
        if (!IsFortressRequestNPC(_game.Services.RefData, dwFortressID, npc.Ref?.CodeName128 ?? string.Empty))
        {
            SendJobError(pc, 8, 0x283B);
            return;
        }
        uint dwError;
        Guild? guild = pc.Guild;
        if (guild == null)
            dwError = 0x280B;
        else if (!guild.IsMemberMaster(pc.CharID))
            dwError = 0x2807;
        else if (fortress.GuildID == guild.GetID())
            dwError = 0x2811;
        else if (FindRequestOfGuild(guild.GetID()) is not { } request)
            dwError = 0x2813;
        else if (unchecked((uint)request.FortressID) != fortress.FortressID)
            dwError = 3;
        else if (fortress.PostRequestRemove(_game, pc.GuildID, pc))
            return;
        else
            dwError = 2;
        SendJobError(pc, 8, dwError);
    }

    /// <summary>
    /// sub_62F940 (kind 25): {25, 1, FortressID, the introduction} to a member of the owner guild,
    /// else {25, 2, WORD 0x2806}; {25, 2, WORD 3} without the fortress.
    /// </summary>
    public void Sub62F940(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        if (pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer) is not { } ack)
        {
            Util.Diagnostics.AssertFail("CSiegeFortressMgr::Sub62F940: no answer");
            return;
        }
        ack.WriteByte(25);
        if (FindFortress(dwFortressID) is { } fortress)
        {
            if (fortress.GetOwnerGuild(_game) is { } guild && guild.GetID() == pc.GuildID)
            {
                ack.WriteByte(1);
                ack.WriteUInt32(dwFortressID);
                ack.WriteString(fortress.Record?.Introduction);
            }
            else
            {
                ack.WriteByte(2);
                ack.WriteUInt16(0x2806);
            }
        }
        else
        {
            ack.WriteByte(2);
            ack.WriteUInt16(3);
        }
        pc.SendClientMsg(ack);
    }

    /// <summary>
    /// sub_62FA80 (kind 26): the fortress and the new introduction. No fortress 3, another guild
    /// 0x2806, not the master 0x2807, no record or an IntroductionModificationPermission other than
    /// 1 0x284C, a text longer than 0x78 bytes 0x283F; else PostModifyIntroduction and no answer.
    /// The error: {26, 2, WORD error}.
    /// </summary>
    public void Sub62FA80(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        string text = msg.ReadString();
        uint dwError;
        if (FindFortress(dwFortressID) is not { } fortress)
        {
            dwError = 3;
        }
        else if (fortress.GetOwnerGuild(_game) is not { } guild || pc.GuildID != guild.GetID())
        {
            dwError = 0x2806;
        }
        else if (!guild.IsMemberMaster(pc.CharID))
        {
            dwError = 0x2807;
        }
        else if (fortress.Record is not { } record || record.IntroductionModificationPermission != 1)
        {
            dwError = 0x284C;
        }
        else if (Ansi.Encoding.GetByteCount(text) > 0x78)
        {
            dwError = 0x283F;
        }
        else
        {
            fortress.PostModifyIntroduction(_game, pc, text);
            return;
        }
        SendJobError(pc, 26, dwError);
    }

    /// <summary>
    /// sub_62FD50 (kind 27): {27, 1, the GP history list of the owner guild} to its member, else
    /// {27, 2, WORD 0x2806}; {27, 2, WORD 3} without the fortress.
    /// </summary>
    public void Sub62FD50(PlayerCharacter pc, Msg msg)
    {
        uint dwFortressID = msg.ReadUInt32();
        if (pc.AllocClientMsg(SiegeFortress.MsgSiegeAnswer) is not { } ack)
        {
            Util.Diagnostics.AssertFail("CSiegeFortressMgr::Sub62FD50: no answer");
            return;
        }
        ack.WriteByte(27);
        if (FindFortress(dwFortressID) is { } fortress)
        {
            if (fortress.GetOwnerGuild(_game) is { } guild && guild.GetID() == pc.GuildID)
            {
                ack.WriteByte(1);
                guild.WriteGPHistoryList(ack);
            }
            else
            {
                ack.WriteByte(2);
                ack.WriteUInt16(0x2806);
            }
        }
        else
        {
            ack.WriteByte(2);
            ack.WriteUInt16(3);
        }
        pc.SendClientMsg(ack);
    }
}
