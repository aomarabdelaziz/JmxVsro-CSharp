using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>The resurrection request of a dead player (PC_MSG_TABLE_INIT, GObjPC_MsgHandler.cpp).</summary>
public static class DeathCommands
{
    /// <summary>
    /// The resurrection request: the option byte (1 to town, 2 where the player died). The table
    /// slot is the opcode's low 11 bits (0x053): the client sends 0x3053, the one opcode the
    /// message filter lets a dead player send.
    /// </summary>
    public const ushort MsgResurrectRequest = 0x7053;

    /// <summary>RESURRECT_MAX_LEVEL: the highest maximum level that may resurrect where it died.</summary>
    public const byte ResurrectMaxLevel = 10;

    /// <summary>The log operation of a return to town (LogChar 21 {2, 0}).</summary>
    public const byte LogOpReturnToTown = 21;

    private static int s_nEventNoted, s_nSiegeNoted;

    /// <summary>Registers 0x7053 in the player table.</summary>
    public static void Register(PlayerCommandTable table) => table.RegisterPlayer(MsgResurrectRequest, OnResurrectRequest);

    /// <summary>
    /// CGObjPC::OnResurrectReq (0x50FEE0): an empty request disconnects (reason 4); a dead player
    /// with the PvP value 2 (a free battle death) resurrects at once with 40 %; option 2 does that
    /// up to the maximum level 10; option 1 returns to town (log 21 {2, 0}).
    /// </summary>
    /// <remarks>
    /// Not ported yet: the resurrection event 29 of the battle arena / flag worlds (which may take
    /// the request) and the wait of a siege world during a siege (+0x1CD4 above 165; Phase 7).
    /// </remarks>
    public static void OnResurrectRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (msg.ReadPos >= msg.WritePos)
        {
            game.DisconnectPlayer(player, 4);
            return;
        }
        byte byOption = msg.ReadByte();
        Note(ref s_nEventNoted, "the resurrection event 29 of the battle arena and flag worlds");
        if (player.LifeState != 2)
            return;
        Note(ref s_nSiegeNoted, "the resurrection wait of a siege world during a siege (Phase 7)");
        if (player.DeathPvPValue == 2)
        {
            player.ResurrectWithRecovery(game);
            return;
        }
        if (byOption == 2)
        {
            if (player.GetMaxLevel() <= ResurrectMaxLevel)
                player.ResurrectWithRecovery(game);
        }
        else if (byOption == 1)
        {
            player.ReturnToTown(game, 0);
            game.Services.Log.LogChar(null, player, LogOpReturnToTown, 2, 0);
        }
    }

    private static void Note(ref int nNoted, string text)
    {
        if (Interlocked.Exchange(ref nNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }
}
