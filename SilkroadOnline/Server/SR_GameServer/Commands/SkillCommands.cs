using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Commands;

/// <summary>The skill requests of a character (CHAR_MSG_TABLE_INIT, GObjChar_2.cpp).</summary>
public static class SkillCommands
{
    /// <summary>The skill request.</summary>
    public const ushort MsgSkillRequest = 0x7070;

    /// <summary>The automatic command request.</summary>
    public const ushort MsgAutoCommandRequest = 0x7074;

    /// <summary>Registers 0x7070 and 0x7074 in the character table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterCharacter(MsgSkillRequest, OnSkillRequest);
        table.RegisterCharacter(MsgAutoCommandRequest, OnAutoCommandRequest);
    }

    /// <summary>
    /// CGObjChar::OnAutoCommandRequest (slot 385, 0x4B2400): the auto command actor takes the request
    /// (<see cref="Skills.AutoCommandActor.OnRequest"/>); a request with data left over is counted
    /// by the suspect user manager (logged once past its limit, CountMsg 0 then LogPacket) and
    /// disconnects the player (reason 4).
    /// </summary>
    /// <remarks>The original also needs the message's reference count 1: a message here has one owner.</remarks>
    public static void OnAutoCommandRequest(Game game, PlayerCharacter player, Msg msg)
    {
        player.AutoCommands.OnRequest(game, msg);
        if (msg.ReadPos < msg.WritePos)
        {
            uint dwJID = player.JID;
            if (game.SuspectUsers.CountMsg(dwJID) == 0)
                game.SuspectUsers.LogPacket(dwJID, msg);
            game.DisconnectPlayer(player, 4);
        }
        msg.SkipRemaining();
    }

    /// <summary>
    /// CGObjChar::OnSkillRequest (slot 383, 0x4B2440): the skill block takes the request
    /// (<see cref="Skills.SkillEngine.OnRequest"/>), then a player's state byte 13 is cleared.
    /// </summary>
    public static void OnSkillRequest(Game game, PlayerCharacter player, Msg msg)
    {
        game.SkillEngine.OnRequest(player, msg);
        player.ClearStateByte13();
    }
}
