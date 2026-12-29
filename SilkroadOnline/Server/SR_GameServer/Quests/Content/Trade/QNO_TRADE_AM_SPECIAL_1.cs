using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Trade;

/// <summary>
/// CQNO_TRADE_AM_SPECIAL_1 (QNO_TRADE_AM_SPECIAL_1.h/.cpp, C135; dynamic initializer sub_8CE310, template Q001): the special trade quest of NPC_AM_SPECIAL
/// (the shape <see cref="QTradeSpecial"/>: vf55 0x8CE380, vf70 0x8CE6B0, sub_8CEA50 (TalkFirstNPC), vf22 0x8CE9C0 (Q018)).
/// </summary>
public sealed class QNO_TRADE_AM_SPECIAL_1() : QTradeSpecial("QNO_TRADE_AM_SPECIAL_1")
{
    /// <summary>CQNO_TRADE_AM_SPECIAL_1::s_Text (QTRADE_SPECIAL_TEXT).</summary>
    public static readonly QTradeSpecialText s_Text =
        QTradeSpecialText.Make("QNO_TRADE_AM_SPECIAL_1", "NPC_AM_SPECIAL", "NPC_EU_UNION2", "MOB_EU_SIREN", 20, true);

    /// <inheritdoc/>
    protected override QTradeSpecialText Text => s_Text;
}
