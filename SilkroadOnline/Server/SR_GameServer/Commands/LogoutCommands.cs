using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;

namespace JmxVsro.GameServer.Commands;

/// <summary>The logout requests and the teleport cancel of a player (CGObjPC, GObjPC_MsgHandler.cpp).</summary>
public static class LogoutCommands
{
    /// <summary>The refusal of a player who is not safe (LOGOUT_ERR_STATE).</summary>
    public const ushort ErrorState = 0x801;
    /// <summary>The refusal of a player who teleports (LOGOUT_ERR_TELEPORT).</summary>
    public const ushort ErrorTeleport = 0x802;

    /// <summary>The answer of a teleport cancel: {2, 6} when no teleport runs (MSG_TELEPORT_CANCEL_ANSWER).</summary>
    public const ushort MsgTeleportCancelAck = 0xB05B;

    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(GameOpcodes.PlayerLogoutReq, OnLogoutRequest);
        table.RegisterPlayer(GameOpcodes.LogoutCancelReq, OnLogoutCancelRequest);
        table.RegisterPlayer(0x705B, OnTeleportCancelRequest);
    }

    /// <summary>
    /// CGObjPC::OnTeleportCancelReq (sub_513EA0; 0x705B): {2, 6} when no teleport runs; otherwise
    /// the teleport job goes and the teleport state is cleared (no answer); a teleport whose job
    /// targets slot 183 is kept.
    /// </summary>
    public static void OnTeleportCancelRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.TeleportState == 0)
        {
            player.SendError(MsgTeleportCancelAck, 6);
            return;
        }
        if (player.RemoveTeleportJobForCancel())
            player.ClearTeleportState();
    }

    /// <summary>
    /// CGObjPC::OnLogoutReq (sub_50EFF0; 0x7005 {BYTE mode}): refused (0x801) for a player who
    /// is not safe, refused (0x802) while a teleport runs; otherwise the countdown starts
    /// (Logout with the save flag) and the answer is 0xB005 {1, countdown, mode}.
    /// </summary>
    /// <remarks>
    /// A free battle team with the state byte 0x0D set refuses too (0x801). The other refusals of
    /// 0x801 come with their phases: a siege world during a siege and the guild byte +0x44
    /// (the siege / Phase 5).
    /// </remarks>
    public static void OnLogoutRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.IsLogoutUnsafe || (player.FreeBattleTeam != 0 && player.State0D != 0))
        {
            player.SendError(GameOpcodes.PlayerLogoutAck, ErrorState);
            msg.SkipRemaining();
            return;
        }
        if (player.TeleportState != 0)
        {
            player.SendError(GameOpcodes.PlayerLogoutAck, ErrorTeleport);
            msg.SkipRemaining();
            return;
        }
        player.Logout(game.SkillEngine, true);
        game.CloseTradeAndStall(player);                // the end of CGObjPC::Logout
        byte byMode = msg.ReadByte();
        if (player.AllocClientMsg(GameOpcodes.PlayerLogoutAck) is not { } answer)
            return;
        answer.WriteByte(1).WriteByte(unchecked((byte)player.LogoutCountdown)).WriteByte(byMode);
        player.SendClientMsg(answer);
    }

    /// <summary>
    /// CGObjPC::OnLogoutCancelReq (sub_50F130; 0x7006): the countdown is cancelled (0xB006 {1});
    /// a player who is not logging out gets {2, 0}.
    /// </summary>
    public static void OnLogoutCancelRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (!player.CancelLogout())
        {
            player.SendError(GameOpcodes.LogoutCancelAck, 0);
            return;
        }
        if (player.AllocClientMsg(GameOpcodes.LogoutCancelAck) is not { } answer)
            return;
        answer.WriteByte(1);
        player.SendClientMsg(answer);
    }
}
