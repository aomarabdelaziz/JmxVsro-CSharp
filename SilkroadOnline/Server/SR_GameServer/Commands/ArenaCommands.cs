using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The flag world, battle arena and free battle requests of a player (PC_MSG_TABLE_INIT,
/// GObjPC_MsgHandler.cpp).
/// </summary>
public static class ArenaCommands
{
    /// <summary>The participation request of the flag world (0x74B2).</summary>
    public const ushort MsgFlagWorldParticipationRequest = 0x74B2;
    /// <summary>The battle arena request (0x74D3).</summary>
    public const ushort MsgBattleArenaRequest = 0x74D3;
    /// <summary>The free battle team request (0x7516).</summary>
    public const ushort MsgFreeBattleTeamRequest = 0x7516;

    /// <summary>Registers 0x74B2, 0x74D3 and 0x7516 in the player table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(MsgFlagWorldParticipationRequest, OnFlagWorldParticipationRequest);
        table.RegisterPlayer(MsgBattleArenaRequest, OnBattleArenaRequest);
        table.RegisterPlayer(MsgFreeBattleTeamRequest, OnFreeBattleTeamRequest);
    }

    /// <summary>
    /// CGObjPC::OnFlagWorldParticipationReq (0x74B2, 0x51A7B0): CFlagWorldManager::OnParticipationReq
    /// of the player's JID (no answer here); nothing is read.
    /// </summary>
    public static void OnFlagWorldParticipationRequest(Game game, PlayerCharacter player, Msg msg) =>
        game.Worlds.FlagWorlds.OnParticipationReq(game, player.JID);

    /// <summary>
    /// CGObjPC::OnBattleArenaReq (0x74D3, 0x51A7E0): the BYTE request goes to
    /// CBattleArenaManager::OnPlayerRequest with the player's JID and the rest of the packet.
    /// </summary>
    public static void OnBattleArenaRequest(Game game, PlayerCharacter player, Msg msg)
    {
        byte byValue = msg.ReadByte();
        game.Worlds.BattleArenas.OnPlayerRequest(game, player.JID, byValue, msg);
    }

    /// <summary>CGObjPC::OnFreeBattleTeamReq (0x7516, 0x51B7B0): <see cref="PlayerCharacter.OnFreeBattleTeamRequest"/>.</summary>
    public static void OnFreeBattleTeamRequest(Game game, PlayerCharacter player, Msg msg) =>
        player.OnFreeBattleTeamRequest(game, msg);
}
