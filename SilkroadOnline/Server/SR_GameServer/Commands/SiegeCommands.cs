using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World.Siege;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The siege NPC request of a player (GObjPC_MsgHandler.cpp: OnSiegeNPCReq 0x705E, 0x519E60, and
/// its job table s_aSiegeCase).
/// </summary>
/// <remarks>
/// Not ported yet (each logs once): the jobs of the structures and siege objects (kinds 10 .. 24,
/// the by-ID kinds 22 / 23), the bless buff (28), the dungeon (29 .. 31) and the item forge (32);
/// their packet is skipped. The fortress teleport 0x705D stays pending (PickFortressStruct and the
/// structures are not ported).
/// </remarks>
public static class SiegeCommands
{
    /// <summary>MSG_SIEGE_NPC_REQ.</summary>
    public const ushort MsgSiegeNpcRequest = 0x705E;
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

    /// <summary>Takes over the pending handler of 0x705E.</summary>
    public static void Register(PlayerCommandTable table)
    {
        if (!table.Replace(MsgSiegeNpcRequest, OnSiegeNpcRequest))
            table.RegisterPlayer(MsgSiegeNpcRequest, OnSiegeNpcRequest);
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
        if (byKind is KindByIdA or KindByIdB)
        {
            NotePending(byKind, msg);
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

    // A kind whose job is not ported: the packet is skipped, the kind logged once.
    private static void NotePending(byte byKind, Msg msg)
    {
        msg.SkipRemaining();
        bool bFirst;
        lock (s_notedKinds)
            bFirst = s_notedKinds.Add(byKind);
        if (bFirst)
            Diagnostics.Log(LogFlags.Notify, $"Not ported yet: the siege NPC job of kind {byKind} (0x705E; the structures, siege objects, bless buff, dungeon and item forge of a fortress)");
    }
}
