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

    // The note of the suspect user packet log, once per process.
    private static int s_nSuspectNoted;

    /// <summary>Registers 0x7070 and 0x7074 in the character table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterCharacter(MsgSkillRequest, OnSkillRequest);
        table.RegisterCharacter(MsgAutoCommandRequest, OnAutoCommandRequest);
    }

    /// <summary>
    /// CGObjChar::OnAutoCommandRequest (slot 385, 0x4B2400): the auto command actor takes the request
    /// (<see cref="Skills.AutoCommandActor.OnRequest"/>); a request with data left over disconnects
    /// the player (reason 4).
    /// </summary>
    /// <remarks>Not ported yet: the packet log of the suspect user manager before the disconnect.</remarks>
    public static void OnAutoCommandRequest(Game game, PlayerCharacter player, Msg msg)
    {
        player.AutoCommands.OnRequest(game, msg);
        if (msg.ReadPos < msg.WritePos)
        {
            if (Interlocked.Exchange(ref s_nSuspectNoted, 1) == 0)
                Diagnostics.Log(LogFlags.Notify, "Not ported yet: the suspect user packet log (CSuspectUserManager::LogPacket)");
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
