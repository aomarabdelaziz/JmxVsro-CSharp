using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>The repair requests of a player (GObjPC_MsgHandler.cpp:3995 CGObjPC::OnRepairReq).</summary>
public static class RepairCommands
{
    /// <summary>MSG_REPAIR_REQ.</summary>
    public const ushort MsgRepairReq = 0x703E;
    /// <summary>MSG_REPAIR_ALL_REQ.</summary>
    public const ushort MsgRepairAllReq = 0x703F;
    /// <summary>MSG_REPAIR_ACK.</summary>
    public const ushort MsgRepairAck = 0xB03E;
    /// <summary>MSG_REPAIR_ALL_ACK.</summary>
    public const ushort MsgRepairAllAck = 0xB03F;
    /// <summary>TARGET_FILTER_REPAIR: the type filter of the NPC (70).</summary>
    public const uint TargetFilterRepair = 70;
    /// <summary>LOG_OP_REPAIR: the item log of a repair (0x50).</summary>
    public const byte LogOpRepair = 0x50;

    /// <summary>Registers 0x703E and 0x703F in the player table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(MsgRepairReq, OnRepairReq);
        table.RegisterPlayer(MsgRepairAllReq, OnRepairReq);
    }

    /// <summary>
    /// CGObjPC::OnRepairReq (0x513250): the NPC of the DWORD ID (filter 70; not a town NPC: 3).
    /// 0x703E repairs by the NPC (<see cref="NpcNpcObject.OnRepairRequest"/>); 0x703F is the stub
    /// of the original that gives 5. On 1 the inventory and record are backed up (0xC0), {1} is
    /// answered and the item log 0x50 {0xFE, 0xFE, 6, -spent} is written; otherwise the rest of the
    /// message is skipped and the error answered.
    /// </summary>
    public static void OnRepairReq(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        ushort wAck = 0;
        if (msg.Opcode == MsgRepairReq)
            wAck = MsgRepairAck;
        else if (msg.Opcode == MsgRepairAllReq)
            wAck = MsgRepairAllAck;
        else
            Diagnostics.AssertFail("CGObjPC::OnRepairReq: opcode");
        long nGoldBefore = player.Record.RemainGold;
        ushort wResult = player.FindTarget(game, dwTargetID, TargetFilterRepair, out CharacterObject? npc);
        if (wResult == FindTargetResult.Ok)
        {
            if (npc is not NpcNpcObject town)
                wResult = 3;
            else
            {
                wResult = msg.Opcode == MsgRepairReq ? town.OnRepairRequest(game, player, msg) : (ushort)5;
                if (wResult == 1)
                {
                    game.BackupPlayer(player, PlayerCharacter.SaveParts.Inventory | PlayerCharacter.SaveParts.Record);
                    if (player.AllocClientMsg(wAck) is { } ack)
                    {
                        ack.WriteByte(1);
                        player.SendClientMsg(ack);
                    }
                    long nSpent = nGoldBefore - player.Record.RemainGold;
                    if (nSpent < 0)
                        Diagnostics.AssertFail("CGObjPC::OnRepairReq: gold grew");
                    game.Services.Log.LogItem(player, null, LogOpRepair, 0xFE, 0xFE, 6, -nSpent, null, null, 0);
                    return;
                }
            }
        }
        msg.SkipRemaining();
        player.SendError(wAck, wResult);
    }
}
