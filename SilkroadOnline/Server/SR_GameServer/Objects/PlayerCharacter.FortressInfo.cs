using JmxVsro.GameServer.World.Siege;

namespace JmxVsro.GameServer.Objects;

// The siege fortress notices of a player (GObjPC.cpp: CGObjPC::SendFortressGuildInfo sub_4E04D0,
// SendFortressInfoA sub_4E05A0, SendFortressInfoB sub_4E0680, SendFortressInfoC sub_4E0750, and
// the notices of the world entry, GObjPC.cpp:2879).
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
    /// The siege fortress notices of the world entry (CGObjPC::vf391, GObjPC.cpp:2879): the guild
    /// info; in a siege world the world's structure info (CGameWorldMgr::Sub5F88C0, slot 38), the
    /// owner state of its fortress and, while the siege runs, the fortress's guild list and the
    /// player's battle record.
    /// </summary>
    public void SendFortressNoticesOnEnter(Game game)
    {
        SendFortressGuildInfo(game);
        if (!game.IsSiegeWorld(WorldID))
            return;
        if (game.Worlds.FindWorld(WorldID) is SiegeGameWorld siegeWorld)
            siegeWorld.Slot38(game, this);
        else
            Util.Diagnostics.AssertFail("CGameWorldMgr::Sub5F88C0: no world " + WorldID);
        uint dwFortressID = game.Siege.FortressIDOfWorld(WorldID);
        SendFortressInfoA(game, dwFortressID);
        if (game.Siege.IsSiegeRunning)
        {
            SendFortressInfoB(game, dwFortressID);
            SendFortressInfoC(game, dwFortressID);
        }
    }

    /// <summary>
    /// CGObjPC::SendFortressInfoA (sub_4E05A0): 0x385F with the owner state of the fortress
    /// (<see cref="SiegeFortress.WriteOwnerStateToStream"/>), sent only when it wrote something.
    /// </summary>
    public void SendFortressInfoA(Game game, uint dwFortressID)
    {
        if (AllocClientMsg(SiegeFortress.MsgSiegeNotify) is not { } msg)
            return;
        if (game.Siege.FindFortress(dwFortressID) is { } fortress && fortress.WriteOwnerStateToStream(game, this, msg))
            SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjPC::SendFortressInfoC (sub_4E0750): 0x385F with the player's battle record of the
    /// fortress (<see cref="SiegeFortress.WriteBattleRecordToStream"/>), sent only when it wrote
    /// something.
    /// </summary>
    public void SendFortressInfoC(Game game, uint dwFortressID)
    {
        if (AllocClientMsg(SiegeFortress.MsgSiegeNotify) is not { } msg)
            return;
        if (game.Siege.FindFortress(dwFortressID) is { } fortress && fortress.WriteBattleRecordToStream(this, msg))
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
