using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Social.TrainingCamps;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Social.CallUser;

/// <summary>The opcodes and errors of the party call (GObjPC_MsgHandler.cpp, Party.cpp).</summary>
public static class CallUserOpcodes
{
    /// <summary>The party call at an NPC (CGObjPC::OnPartyCallReq) and its answer.</summary>
    public const ushort PartyCallReq = 0x7519, PartyCallAck = 0xB519;
    /// <summary>The call of a party member (CGObjPC::OnPartyCallMemberReq) and its answer.</summary>
    public const ushort PartyCallMemberReq = 0x751A, PartyCallMemberAck = 0xB51A;
    /// <summary>TRANSACTION_PARTY_CALL: the 0x7C00 transaction of the party call.</summary>
    public const ushort TransactionPartyCall = 0x7D1B;
    /// <summary>The shard manager's teleports of the called players (GameMsg_5BA170).</summary>
    public const ushort ShardNotice = 0x3833;
    /// <summary>MSG_TELEPORT_3833_ACK: the answer of a teleport of kind 4.</summary>
    public const ushort TeleportAck = 0xB51C;
    /// <summary>MSG_SM_TELEPORT_REPORT / TELEPORT_REPORT_KIND: the report of a teleport to the shard manager.</summary>
    public const ushort TeleportReport = 0x7CE6;
    /// <inheritdoc cref="TeleportReport"/>
    public const byte TeleportReportKind = 6;
    /// <summary>The kinds of 0x3833: 1 a teleport, 4 the answer to the player's teleport request.</summary>
    public const byte NoticeTeleport = 1, NoticeTeleportAnswer = 4;
}

/// <summary>The errors of the party call.</summary>
public static class CallUserError
{
    /// <summary>CALL_ERROR_FAILED / CALL_ERROR_INVALID.</summary>
    public const ushort Failed = 2, Invalid = 3;
    /// <summary>CALL_ERROR_NO_PARTY / CALL_ERROR_NOT_MASTER / CALL_ERROR_SAME_WORLD.</summary>
    public const ushort NoParty = 0x1C33, NotMaster = 0x1C34, SameWorld = 0x1C35;
    /// <summary>TELEPORT_ERROR_STATE: a player in a stall (state byte 6).</summary>
    public const ushort TeleportState = 0x1C0B;
}

/// <summary>
/// CCallUserMgr (CallUserMgr.h; 4 bytes without data): the recall request of a party member
/// (CGObjPC::RequestUserRecall, Party.cpp) and the shard manager's 0x3833 (GameMsg_5BA170) that
/// teleports the called players.
/// </summary>
public sealed class CallUserManager(Game game)
{
    private static int s_nCartNoted;

    /// <summary>
    /// CGameWorldMgr::ToErrorCode (EventArg.cpp:563): the client error of a world entry result (its
    /// low WORD): 2 / 6 3, 7 0x1C29, 0x0E 0x1C25, 0x10 / 0x19 / 0x1B 0x1C2F, 0x11 0x1C27, 0x12
    /// 0x1C28, 0x13 0x1C2A, 0x14 0x1C2C, 0x15 0x1C2D, 0x16 / 0x1C 0x1C2B, 0x17 / 0x1D 0x1C2E, 0x18
    /// 0x1C10, 0x1A 0x1C30, 0x1F 0x1C32, else 2.
    /// </summary>
    public static ushort ToErrorCode(uint dwResult) => (ushort)dwResult switch
    {
        2 or 6 => 3,
        7 => 0x1C29,
        0x0E => 0x1C25,
        0x10 or 0x19 or 0x1B => 0x1C2F,
        0x11 => 0x1C27,
        0x12 => 0x1C28,
        0x13 => 0x1C2A,
        0x14 => 0x1C2C,
        0x15 => 0x1C2D,
        0x16 or 0x1C => 0x1C2B,
        0x17 or 0x1D => 0x1C2E,
        0x18 => 0x1C10,
        0x1A => 0x1C30,
        0x1F => 0x1C32,
        _ => 2,
    };

    /// <summary>
    /// CGObjPC::RequestUserRecall (sub_5B9F70): 0x7C00 {JID, 0x751A} {the called JID, the player's
    /// world and layer, a random start position of the world (region, the position as floats), 5}
    /// to the shard manager. False (asserted) without the world or a start position.
    /// </summary>
    public bool RequestUserRecall(PlayerCharacter pc, uint dwJID)
    {
        Msg msg = PartyManager.NewMsg7C00(pc.JID, CallUserOpcodes.PartyCallMemberReq);
        msg.WriteUInt32(dwJID);
        uint dwWorld = pc.WorldID | (uint)pc.LayerID << 16;
        if (game.Worlds.FindWorld(pc.WorldID) is not { } world)
        {
            Diagnostics.AssertFail("CGObjPC::RequestUserRecall: no world " + pc.WorldID);
            return false;
        }
        IReadOnlyList<RefInstanceWorldStartPos> startPositions = world.StartPositions;
        if (startPositions.Count == 0)
        {
            Diagnostics.AssertFail("CGObjPC::RequestUserRecall: no start position");
            return false;
        }
        RefInstanceWorldStartPos start = startPositions[(int)((uint)game.Rand() % (uint)startPositions.Count)];
        msg.WriteUInt32(dwWorld);
        msg.WriteUInt16(unchecked((ushort)start.RegionID));
        msg.WriteSingle(start.PosX).WriteSingle(start.PosY).WriteSingle(start.PosZ);
        msg.WriteUInt32(5);
        game.ShardManagerSender(msg);
        return true;
    }

    /// <summary>
    /// GameMsg_5BA170 (CGame's 0x3833): kind 1 {JID, world and layer, region, position, DWORD}
    /// teleports the player of the JID (GameMsg3833_Teleport); kind 4 {answer, JID, world and
    /// layer, region, position, DWORD} answers the player's teleport request: an answer other than
    /// 1 0xB51C {2, ToErrorCode(answer)}; the world entry check (CheckEnterWorld) or the teleport
    /// (TeleportAndReport) refused 0xB51C {2, error}; else 0xB51C {1}. Another kind asserts.
    /// </summary>
    public void OnShardMsg(Msg msg)
    {
        byte byKind = msg.ReadByte();
        if (byKind == CallUserOpcodes.NoticeTeleport)
        {
            uint dwJID = msg.ReadUInt32();
            uint dwWorldRegion = msg.ReadUInt32();
            ushort wRegionID = msg.ReadUInt16();
            Vector3 pos = ReadPosition(msg);
            msg.ReadUInt32();
            if (game.FindPlayerByJID(dwJID) is { } pc)
                Teleport(pc, pos, dwWorldRegion, wRegionID);
            return;
        }
        if (byKind != CallUserOpcodes.NoticeTeleportAnswer)
        {
            Diagnostics.AssertFail("GameMsg_5BA170: kind " + byKind);
            return;
        }

        byte byAnswer = msg.ReadByte();
        uint dwAnswerJID = msg.ReadUInt32();
        uint dwWorld = msg.ReadUInt32();
        ushort wRegion = msg.ReadUInt16();
        Vector3 position = ReadPosition(msg);
        msg.ReadUInt32();
        if (game.FindPlayerByJID(dwAnswerJID) is not { } player)
        {
            Diagnostics.AssertFail("GameMsg_5BA170: no player");
            msg.SkipRemaining();
            return;
        }
        if (byAnswer != 1)
        {
            msg.SkipRemaining();
            player.SendError(CallUserOpcodes.TeleportAck, ToErrorCode(byAnswer));
            return;
        }
        ushort wResult = CheckEnterWorld(player, dwWorld);
        if (wResult != 1)
        {
            msg.SkipRemaining();
            player.SendError(CallUserOpcodes.TeleportAck, wResult);
            return;
        }
        TeleportAndReport(player, position, dwWorld, wRegion);
        if (player.AllocClientMsg(CallUserOpcodes.TeleportAck) is { } ack)
        {
            ack.WriteByte(1);
            player.SendClientMsg(ack);
        }
    }

    private static Vector3 ReadPosition(Msg msg)
    {
        float x = BitConverter.Int32BitsToSingle(msg.ReadInt32());
        float y = BitConverter.Int32BitsToSingle(msg.ReadInt32());
        float z = BitConverter.Int32BitsToSingle(msg.ReadInt32());
        return new Vector3(x, y, z);
    }

    /// <summary>
    /// GameMsg3833_CheckEnterWorld (sub_5BA490): 2 without the world (the low WORD), 0x1C0B for a
    /// player with state byte 6, else the world's CheckEnter of the layer (the high WORD): 1, or
    /// its ToErrorCode.
    /// </summary>
    public ushort CheckEnterWorld(PlayerCharacter pc, uint dwWorldLayer)
    {
        if (game.Worlds.FindWorld((ushort)dwWorldLayer) is not GameWorld world)
            return 2;
        if (pc.State[PlayerStateByte.Stall] != 0)
            return CallUserError.TeleportState;
        byte byResult = world.CheckEnter(pc, (ushort)(dwWorldLayer >> 16));
        return byResult == 1 ? (ushort)1 : ToErrorCode(byResult);
    }

    /// <summary>
    /// GameMsg3833_Teleport (sub_5BA690): nothing for a player blocked by the quest flag 0x20000,
    /// already teleporting or with PK state 2; else the char log 0x51 (1, 0) and the teleport to
    /// the point without delay. True when it started.
    /// </summary>
    /// <remarks>Not ported yet: the cart of the player (IHaveCart, the COS of Phase 6): no player has one.</remarks>
    public bool Teleport(PlayerCharacter pc, Vector3 pos, uint dwWorldRegion, ushort wRegionID)
    {
        PlayerTrainingCamp.NoteOnce(ref s_nCartNoted, "the cart check of a called player's teleport (IHaveCart, the COS of Phase 6)");
        if (pc.IsQuestBlocked(0x20000) || pc.TeleportState != 0 || pc.State[PlayerStateByte.PK] == 2)
            return false;
        TeleportPoint point = new(dwWorldRegion, wRegionID, pos);
        game.Services.Log.LogChar(null, pc, 0x51, 1, 0);
        StartTeleport(pc, point, 0.0f);
        return true;
    }

    /// <summary>
    /// GameMsg3833_TeleportAndReport (sub_5BA520): the char log 0xF4 (1, 0), the teleport to the
    /// point after 5 s, and 0x7CE6 {6, world and layer, JID} to the shard manager. True.
    /// </summary>
    public bool TeleportAndReport(PlayerCharacter pc, Vector3 pos, uint dwWorldRegion, ushort wRegionID)
    {
        TeleportPoint point = new(dwWorldRegion, wRegionID, pos);
        game.Services.Log.LogChar(null, pc, 0xF4, 1, 0);
        StartTeleport(pc, point, 5.0f);
        Msg report = new(CallUserOpcodes.TeleportReport);
        report.WriteByte(CallUserOpcodes.TeleportReportKind).WriteUInt32(dwWorldRegion).WriteUInt32(pc.JID);
        game.ShardManagerSender(report);
        return true;
    }

    // StartTeleport: the last teleport position, the stop facing the move angle and the teleport
    // job (state 1, job value 3, the point).
    private void StartTeleport(PlayerCharacter pc, TeleportPoint point, float fTimer)
    {
        pc.SaveCurPosAsLastTelPosition(game.Worlds);
        pc.StopMove(pc.Movement.MoveAngle, true);
        pc.SetTeleportState(new TeleportTarget(TeleportTargetKind.Point, point), 1, 3, fTimer);
    }
}
