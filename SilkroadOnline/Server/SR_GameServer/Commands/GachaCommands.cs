using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;

namespace JmxVsro.GameServer.Commands;

/// <summary>The gacha requests of a player (GObjPC_MsgHandler.cpp:3272 OnGachaReq, 3287 OnInteraction18Req).</summary>
public static class GachaCommands
{
    /// <summary>MSG_GACHA_REQ.</summary>
    public const ushort MsgGachaReq = 0x7118;
    /// <summary>MSG_INTERACTION18_REQ.</summary>
    public const ushort MsgInteraction18Req = 0x7119;
    /// <summary>MSG_GACHA_ACK.</summary>
    public const ushort MsgGachaAck = PlayerCharacter.MsgGachaAck;
    /// <summary>MSG_INTERACTION18_ACK.</summary>
    public const ushort MsgInteraction18Ack = 0xB119;
    /// <summary>TARGET_FILTER_NPC.</summary>
    public const uint TargetFilterNpc = 0x146;

    /// <summary>Registers 0x7118 and 0x7119 in the player table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(MsgGachaReq, OnGachaReq);
        table.RegisterPlayer(MsgInteraction18Req, OnInteraction18Req);
    }

    /// <summary>
    /// CGObjPC::OnGachaReq: the NPC of the DWORD ID (filter 0x146), then
    /// <see cref="NpcNpcObject.OnGachaRequest"/>; an error is answered 0xB118 {2, error}.
    /// </summary>
    /// <remarks>The original casts the target to a town NPC unchecked; a target that is not one answers 3 here.</remarks>
    public static void OnGachaReq(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        ushort wResult = player.FindTarget(game, dwTargetID, TargetFilterNpc, out CharacterObject? target);
        if (wResult != FindTargetResult.Ok)
        {
            player.SendError(MsgGachaAck, wResult);
            return;
        }
        wResult = target is NpcNpcObject npc ? npc.OnGachaRequest(game, player, msg) : FindTargetResult.Filtered;
        if (wResult != 1)
            player.SendError(MsgGachaAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnInteraction18Req: the NPC of the DWORD ID (filter 0x146), then
    /// <see cref="NpcNpcObject.OnInteraction18Request"/>; an error is answered 0xB119 {2, error}.
    /// </summary>
    /// <remarks>The original casts the target to a town NPC unchecked; a target that is not one answers 3 here.</remarks>
    public static void OnInteraction18Req(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        ushort wResult = player.FindTarget(game, dwTargetID, TargetFilterNpc, out CharacterObject? target);
        if (wResult != FindTargetResult.Ok)
        {
            player.SendError(MsgInteraction18Ack, wResult);
            return;
        }
        wResult = target is NpcNpcObject npc ? npc.OnInteraction18Request(game, player) : FindTargetResult.Filtered;
        if (wResult != 1)
            player.SendError(MsgInteraction18Ack, wResult);
    }
}
