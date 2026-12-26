using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Commands;

/// <summary>The skill requests of a character (CHAR_MSG_TABLE_INIT, GObjChar_2.cpp).</summary>
public static class SkillCommands
{
    /// <summary>The skill request.</summary>
    public const ushort MsgSkillRequest = 0x7070;

    /// <summary>Registers 0x7070 in the character table.</summary>
    public static void Register(PlayerCommandTable table) => table.RegisterCharacter(MsgSkillRequest, OnSkillRequest);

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
