using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>The request 0x702A of a player (PC_MSG_TABLE_INIT: vcall slot 422, 0x51CB20).</summary>
public static class ItemDropCommands
{
    /// <summary>The request the original drops (slot 422).</summary>
    public const ushort MsgSlot422Req = 0x702A;

    /// <summary>Registers 0x702A in the player table.</summary>
    public static void Register(PlayerCommandTable table) => table.RegisterPlayer(MsgSlot422Req, OnSlot422Req);

    /// <summary>
    /// CGObjPC::vf422 (0x51CB20, GObjPC_MsgHandler.cpp:2346): the message is dropped (the rest is
    /// skipped); asserted unless the sender is a player in a region.
    /// </summary>
    public static void OnSlot422Req(Game game, PlayerCharacter player, Msg msg)
    {
        _ = game;
        if (player.Region == null)
            Diagnostics.AssertFail("CGObjPC::vf422: no region link");
        msg.SkipRemaining();
    }
}
