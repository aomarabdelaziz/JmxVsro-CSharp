using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects.Npc;

namespace JmxVsro.GameServer.Objects;

// The buy back list of the player (CGObjPC +0x2008 m_BuyBackList) and the trade NPC lookup.
public sealed partial class PlayerCharacter
{
    /// <summary>+0x2008 m_BuyBackList: the items the player sold and can buy back.</summary>
    public BuyBackList BuyBackList { get; } = new();

    /// <summary>
    /// CGObjPC::FindTradeNPC (GObjPC_MsgHandler.cpp:3440): the NPC the player selected
    /// (<see cref="FindInteractionNPC"/>, its error returned) must offer the trade (interaction 1)
    /// to the player: 1, else 3.
    /// </summary>
    public ushort FindTradeNPC(Game game, uint dwTargetID)
    {
        ushort wResult = FindInteractionNPC(game, dwTargetID, out NpcNpcObject? npc);
        if (wResult != 1)
            return wResult;
        return npc!.HasTalkerInteraction(NpcInteraction.Trade) ? (ushort)1 : (ushort)3;
    }
}
