using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer;

/// <summary>The client packets of the players: the pump of every frame, the filter and the dispatch.</summary>
public sealed partial class Game
{
    /// <summary>The services of the game (for the packet handlers).</summary>
    public GameServices Services => _services;

    /// <summary>The handlers of the client packets (tests may replace them).</summary>
    public PlayerCommandTable CommandTable { get; set; } = PlayerCommands.CreateDefault();

    /// <summary>The packets a character may send in its states (g_pGMsgFilter).</summary>
    public MessageFilter MessageFilter { get; set; } = MessageFilter.Default;

    /// <summary>g_dwLatestProcessedMsgID: the opcode of the last packet a player's pump took.</summary>
    public ushort LatestProcessedMsgID { get; private set; }

    /// <summary>
    /// CGObjChar::PumpCmds (CGObjPC::PumpNetMsg, from CGame::UpdateObjects): every queued packet of
    /// the player. While a database job holds the player the packet goes to
    /// <see cref="PlayerCharacter.OnCmd"/>; otherwise the message filter decides: a refused packet
    /// goes to OnCmd, a passed one to the handler tables (an unhandled one cuts the player off).
    /// The rest of a packet is checked (logged when unread). An exception skips the packet, the
    /// player dies (3) and is cut off (reason 4).
    /// </summary>
    /// <remarks>The cart of such a player is despawned ("It has been detected to abuse trade", <see cref="DespawnAbusedCart"/>).</remarks>
    public void PumpCommands(PlayerCharacter player)
    {
        if (player.CommandSource is not { } source)
            return;
        Msg? msg = null;
        try
        {
            while (source.TryPop(out msg))
            {
                // Out of the queue: the message is the pump's now (ReleaseCmdMsg), so its rest is checked.
                msg.Retained = false;
                LatestProcessedMsgID = msg.Opcode;
                if (player.AsyncQueryPending)
                {
                    player.OnCmd(msg, this);
                    msg.SkipRemaining();
                }
                else if (MessageFilter.Pass(msg.Opcode, player.FilterState))
                {
                    if (!CommandTable.Dispatch(this, player, msg))
                        OnUnhandledCommand(player, msg);
                }
                else
                {
                    player.OnCmd(msg, this);
                    msg.SkipRemaining();
                }
                ServerProcessBase.CheckMsgFullyConsumed(msg);
                msg = null;
                if (player.CommandSource != source)
                    return;
            }
        }
        catch (Exception)
        {
            msg?.SkipRemaining();
            player.SetLifeState(3);
            DespawnAbusedCart(player);
            CutOff(player);
        }
    }

    /// <summary>
    /// CGObjChar::OnUnhandledMsg (sub_4B0DD0): logged and dropped; the player dies (3) and is cut
    /// off ("unknown packet sender detected!!!"); its cart is despawned first (<see cref="DespawnAbusedCart"/>).
    /// </summary>
    private void OnUnhandledCommand(PlayerCharacter player, Msg msg)
    {
        Diagnostics.Log(LogFlags.Notify, $"Unhandled Game SR_MSG: 0x{msg.Opcode:x} [data size: {msg.PayloadSize & 0x7FFF}]");
        msg.SkipRemaining();
        player.SetLifeState(3);
        DespawnAbusedCart(player);
        Diagnostics.Log(LogFlags.FatalToFile, $"unknown packet sender detected!!! will be disconnected (char_name: {player.Name})");
        CutOff(player);
    }

    // CGObjChar::PumpCmds / OnUnhandledMsg: the cart of a player cut off for a bad packet is
    // despawned and logged.
    private void DespawnAbusedCart(PlayerCharacter player)
    {
        if (player.CosMgr.Cart is not { } cart)
            return;
        cart.Despawn(this);
        Diagnostics.Log(LogFlags.FatalToFile, $"It has been detected to abuse trade (char_name: {player.Name})");
    }

    // CGObjPC::Disconnect(4); a player in life state 3 leaves the game in UpdateObjects even when
    // the disconnect does nothing (not in the world).
    private void CutOff(PlayerCharacter player)
    {
        DisconnectPlayer(player, 4);
        if (player.LifeState == 3 && !_removedPlayers.Contains(player))
            _removedPlayers.Add(player);
    }
}
