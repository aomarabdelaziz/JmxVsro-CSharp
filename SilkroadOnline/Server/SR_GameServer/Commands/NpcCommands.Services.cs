using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

public static partial class NpcCommands
{
    /// <summary>MSG_CHEST_ACK.</summary>
    public const ushort MsgChestAck = 0xB03C;
    /// <summary>The chest is loaded already (0x1C0E).</summary>
    public const ushort ChestErrorLoaded = 0x1C0E;

    /// <summary>
    /// CGObjPC::OnChestReq (0x703C, 0x511910): the NPC of the ID in range (filter 0x146), then the
    /// flag byte. A loaded chest answers 0x1C0E unless the flag is 1 (nothing then); otherwise the
    /// NPC loads it (<see cref="LoadChest"/>). An error is answered {2, error}.
    /// </summary>
    private static void OnChestRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        ushort wResult = player.FindTarget(game, dwTargetID, NpcTalk.NpcTypeFilter, out CharacterObject? target);
        if (wResult == FindTargetResult.Ok)
        {
            byte byFlag = msg.ReadByte();
            if (player.IsChestLoaded)
            {
                if (byFlag != 1)
                    player.SendError(MsgChestAck, ChestErrorLoaded);
                return;
            }
            wResult = target is NpcNpcObject npc ? LoadChest(game, npc, player) : NpcTalk.ErrorTarget;
            if (wResult == 1)
                return;
        }
        player.SendError(MsgChestAck, wResult);
    }

    /// <summary>
    /// CGObjNPCNPC::OnChestRequest with NPCReq_LoadStorage (GObjNPCNPC.cpp:227, sub_4C7D20): an NPC
    /// without the chest interaction (3) answers 0x1C0F; else an AQ_CharDataLoader of the chest
    /// (the JID, the CharID, the NPC) goes to the first overlap task: 1, or 2 when it is not posted.
    /// </summary>
    /// <remarks>
    /// The filter 0x146 lets only town NPCs through, which the original casts without a check; a
    /// target of another class answers 3 here.
    /// </remarks>
    public static ushort LoadChest(Game game, NpcNpcObject npc, PlayerCharacter player)
    {
        if (!npc.HasInteraction(NpcInteraction.Chest))
            return NpcTalk.ErrorNoNpcInteraction;
        if (player.CharID == 0)
            Diagnostics.AssertFail("NPCReq_LoadStorage: no ID64");
        ChestLoadJob job = new(game);
        job.Init(player.JID, player.CharID, npc.GameID);
        return game.PostChestLoadJob(job) ? (ushort)1 : (ushort)2;
    }
}
