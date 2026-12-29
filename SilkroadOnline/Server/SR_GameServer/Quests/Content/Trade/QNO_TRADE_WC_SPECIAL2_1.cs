using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Trade;

/// <summary>
/// CQNO_TRADE_WC_SPECIAL2_1 (QNO_TRADE_WC_SPECIAL2_1.h/.cpp, C135; dynamic initializer sub_8CBD50, template Q001): the special trade quest of NPC_WC_SPECIAL2
/// (the shape <see cref="QTradeSpecial"/>: vf55 0x8CBDC0, vf70 0x8CC0F0, sub_8CC490 (TalkFirstNPC), vf22 0x8CC400 (Q018)).
/// </summary>
public sealed class QNO_TRADE_WC_SPECIAL2_1() : QTradeSpecial("QNO_TRADE_WC_SPECIAL2_1")
{
    /// <summary>CQNO_TRADE_WC_SPECIAL2_1::s_Text (QTRADE_SPECIAL_TEXT).</summary>
    public static readonly QTradeSpecialText s_Text =
        QTradeSpecialText.Make("QNO_TRADE_WC_SPECIAL2_1", "NPC_WC_SPECIAL2", "NPC_WC_WAREHOUSE_M", "MOB_WC_HYEONGCHEON", 30, false);

    /// <inheritdoc/>
    protected override QTradeSpecialText Text => s_Text;
}
