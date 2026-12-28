using JmxVsro.GameServer.World.Siege;

namespace JmxVsro.GameServer.Objects;

// The siege fortress notices of a player (GObjPC.cpp: CGObjPC::SendFortressGuildInfo sub_4E04D0,
// CGObjPC::SendFortressInfoB sub_4E0680).
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// CGObjPC::SendFortressGuildInfo (sub_4E04D0): 0x385F with the fortress data of the player's
    /// guild (<see cref="SiegeFortressManager.WriteGuildInfo"/>).
    /// </summary>
    public void SendFortressGuildInfo(Game game)
    {
        if (AllocClientMsg(SiegeFortress.MsgSiegeNotify) is not { } msg)
            return;
        game.Siege.WriteGuildInfo(msg, GuildID);
        SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjPC::SendFortressInfoB (sub_4E0680): 0x385F with the owner guild list of the fortress
    /// (CSiegeFortressMgr::WriteFortressGuildList, nothing written without the fortress); always
    /// sent.
    /// </summary>
    public void SendFortressInfoB(Game game, uint dwFortressID)
    {
        if (AllocClientMsg(SiegeFortress.MsgSiegeNotify) is not { } msg)
            return;
        game.Siege.FindFortress(dwFortressID)?.WriteGuildListToStream(msg);
        SendClientMsg(msg);
    }
}
