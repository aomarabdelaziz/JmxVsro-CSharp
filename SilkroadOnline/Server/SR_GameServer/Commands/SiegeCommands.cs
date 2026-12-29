using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World.Siege;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The siege NPC request of a player (GObjPC_MsgHandler.cpp: OnSiegeNPCReq 0x705E, 0x519E60, and
/// its job table s_aSiegeCase) and the fortress teleport (OnFortressTeleportReq 0x705D).
/// </summary>
/// <remarks>
/// Every kind below 33 has its job; a kind the manager does not know (none reaches it) skips its
/// packet and logs once.
/// </remarks>
public static class SiegeCommands
{
    /// <summary>MSG_SIEGE_NPC_REQ.</summary>
    public const ushort MsgSiegeNpcRequest = 0x705E;
    /// <summary>MSG_FORTRESS_TELEPORT_REQ / _ACK.</summary>
    public const ushort MsgFortressTeleportRequest = 0x705D, MsgFortressTeleportAnswer = 0xB05D;
    /// <summary>FORTRESS_ERROR_STRUCT / _FORTRESS / _TIMED_JOB / _WORLD.</summary>
    public const ushort FortressErrorStruct = 2, FortressErrorFortress = 3, FortressErrorTimedJob = 0x7C08, FortressErrorWorld = 0x7C09;
    /// <summary>TIMED_JOB_FORTRESS_TELEPORT: the penalty job of a fortress teleport, and FORTRESS_TELEPORT_TIME.</summary>
    public const int TimedJobFortressTeleport = 5, FortressTeleportTime = 600;
    /// <summary>SIEGE_ERROR_INTERACTION: the NPC lacks the kind's interaction.</summary>
    public const ushort ErrorInteraction = 3;
    /// <summary>SIEGE_ERROR_KIND: a kind of 33 or more.</summary>
    public const ushort ErrorKind = 5;
    /// <summary>SIEGE_KIND_CHECK_ONLY / SIEGE_KIND_BY_ID_A / _B / SIEGE_KIND_COUNT.</summary>
    public const byte KindCheckOnly = 9, KindByIdA = 22, KindByIdB = 23, KindCount = 33;

    private static readonly HashSet<byte> s_notedKinds = [];

    // s_aSiegeCase[].byInteraction: the interaction the NPC must offer for each kind (0 for 22 / 23).
    private static readonly byte[] s_interactions =
    [
        23, 23, 23, 23, 23, 23,     // 0 .. 5
        24, 24, 24,                 // 6 .. 8
        25, 25, 25, 25,             // 9 .. 12
        26, 26, 26, 26,             // 13 .. 16
        27, 27, 27, 27,             // 17 .. 20
        31,                         // 21
        0, 0,                       // 22 / 23 (by game ID)
        25,                         // 24
        23, 23, 23, 23, 23, 23, 23, // 25 .. 31
        40,                         // 32
    ];

    /// <summary>Takes over the pending handlers of 0x705E and 0x705D.</summary>
    public static void Register(PlayerCommandTable table)
    {
        if (!table.Replace(MsgSiegeNpcRequest, OnSiegeNpcRequest))
            table.RegisterPlayer(MsgSiegeNpcRequest, OnSiegeNpcRequest);
        if (!table.Replace(MsgFortressTeleportRequest, OnFortressTeleportRequest))
            table.RegisterPlayer(MsgFortressTeleportRequest, OnFortressTeleportRequest);
    }

    /// <summary>
    /// CGObjPC::OnFortressTeleportReq (0x51A5B0; 0x705D {DWORD fortress ID}): the fortress's guild
    /// member check (Sub635370, its result), the fortress's world (Sub6353A0; 3 without it), a
    /// fortress point of mode 2 of that world (<see cref="SiegeFortressManager.PickFortressStruct"/>;
    /// 2 without one), a player in a world the scrolls may not be used in (Sub5F6C90) 0x7C09, a
    /// running fortress teleport penalty job (category 2, job 5) 0x7C08. Else the penalty job of
    /// 600 is registered (a failure asserts) and the player goes (mode 2) to layer 1 of the
    /// point's world at its point. A refusal skips the rest and answers 0xB05D {2, WORD result}.
    /// </summary>
    public static void OnFortressTeleportRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwID = msg.ReadUInt32();
        // wResult starts at 1 (kept when the fortress is unknown: sub_635370 leaves it).
        if (!game.Siege.Sub635370(dwID, out ushort wResult, player))
        {
            RefuseFortressTeleport(player, msg, game.Siege.FindFortress(dwID) == null ? (ushort)1 : wResult);
            return;
        }
        ushort wFortressWorld = game.Siege.FindFortress(dwID)?.WorldID ?? 0;
        if (wFortressWorld == 0)
        {
            RefuseFortressTeleport(player, msg, FortressErrorFortress);
            return;
        }
        if (SiegeFortressManager.PickFortressStruct(game.Services.RefData, wFortressWorld, 2, 0) is not { } point)
        {
            RefuseFortressTeleport(player, msg, FortressErrorStruct);
            return;
        }
        if (game.IsNoScrollWorld(player.WorldID))
        {
            RefuseFortressTeleport(player, msg, FortressErrorWorld);
            return;
        }
        if (player.TimedJobMgr.HasJobWithID(TimedJobCategory.Penalty, TimedJobFortressTeleport))
        {
            RefuseFortressTeleport(player, msg, FortressErrorTimedJob);
            return;
        }
        if (!player.TimedJobMgr.AddJob(game, TimedJobCategory.Penalty, TimedJobFortressTeleport, FortressTeleportTime, 0, 0, 0, 0, 0, 0, 0))
            Diagnostics.AssertFail("CGObjPC::OnFortressTeleportReq: RegisterTimedJob");
        ushort wRegion = point.GenRegion?.RegionID ?? 0;
        Vector3 pos = new(point.GenPosX, point.GenPosY, point.GenPosZ);
        game.MovePlayer(player, point.GenWorldID, 1, wRegion, pos, 2);
    }

    private static void RefuseFortressTeleport(PlayerCharacter player, Msg msg, ushort wResult)
    {
        msg.SkipRemaining();
        if (player.AllocClientMsg(MsgFortressTeleportAnswer) is not { } ack)
            return;
        ack.WriteByte(2);
        ack.WriteUInt16(wResult);
        player.SendClientMsg(ack);
    }

    /// <summary>
    /// CGObjPC::OnSiegeNPCReq (0x519E60; 0x705E {DWORD game ID, BYTE kind}): except for the by-ID
    /// kinds 22 / 23 the NPC must be the player's interaction NPC (else its result); a kind of 33 or
    /// more 5; the NPC must offer the kind's interaction (else 3); kind 9 is the test alone; else
    /// the kind's job. A refusal skips the rest and answers 0xB05E {kind, 2, WORD error}.
    /// </summary>
    public static void OnSiegeNpcRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwGameID = msg.ReadUInt32();
        byte byKind = msg.ReadByte();
        NpcNpcObject? npc = null;
        ushort wResult;
        if (byKind != KindByIdA && byKind != KindByIdB)
        {
            wResult = player.FindInteractionNPC(game, dwGameID, out NpcNpcObject? found);
            if (wResult != 1 || found == null)
            {
                Refuse(player, msg, byKind, wResult);
                return;
            }
            npc = found;
        }
        if (byKind >= KindCount)
        {
            Refuse(player, msg, byKind, ErrorKind);
            return;
        }
        if (byKind == KindByIdA)
        {
            game.Siege.Sub633EC0(player, msg, dwGameID);
            return;
        }
        if (byKind == KindByIdB)
        {
            game.Siege.Sub634020(player, msg, dwGameID);
            return;
        }
        if (npc == null || !npc.HasInteraction(s_interactions[byKind]))
        {
            Refuse(player, msg, byKind, ErrorInteraction);
            return;
        }
        if (byKind == KindCheckOnly)
            return;
        if (!game.Siege.RunNpcJob(player, msg, byKind, npc))
            NotePending(byKind, msg);
    }

    private static void Refuse(PlayerCharacter player, Msg msg, byte byKind, ushort wError)
    {
        msg.SkipRemaining();
        if (player.AllocClientMsg(SiegeFortress.MsgSiegeAnswer) is not { } ack)
            return;
        ack.WriteByte(byKind);
        ack.WriteByte(2);
        ack.WriteUInt16(wError);
        player.SendClientMsg(ack);
    }

    // A kind without a job: every kind of s_aSiegeCase has one (9 is the interaction test only),
    // so this is a guard; the packet is skipped and the kind logged once.
    private static void NotePending(byte byKind, Msg msg)
    {
        msg.SkipRemaining();
        bool bFirst;
        lock (s_notedKinds)
            bFirst = s_notedKinds.Add(byKind);
        if (bFirst)
            Diagnostics.Log(LogFlags.Notify, $"The siege NPC job of kind {byKind} has no handler (0x705E)");
    }
}
