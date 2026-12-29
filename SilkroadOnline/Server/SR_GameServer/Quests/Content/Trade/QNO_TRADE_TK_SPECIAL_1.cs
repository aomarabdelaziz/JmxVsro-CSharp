using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Trade;

/// <summary>
/// CQNO_TRADE_TK_SPECIAL_1 (QNO_TRADE_TK_SPECIAL_1.h/.cpp, C135; dynamic initializer sub_8CCB30, template Q001): the special trade quest of NPC_TK_SPECIAL
/// (the shape <see cref="QTradeSpecial"/>: vf55 0x8CCBA0, vf70 0x8CCED0, sub_8CD270 (TalkFirstNPC), vf22 0x8CD1E0 (Q018)).
/// </summary>
public sealed class QNO_TRADE_TK_SPECIAL_1() : QTradeSpecial("QNO_TRADE_TK_SPECIAL_1")
{
    /// <summary>CQNO_TRADE_TK_SPECIAL_1::s_Text (QTRADE_SPECIAL_TEXT).</summary>
    public static readonly QTradeSpecialText s_Text =
        QTradeSpecialText.Make("QNO_TRADE_TK_SPECIAL_1", "NPC_TK_SPECIAL", "NPC_KT_SPECIAL", "MOB_TK_EDIMMU_CLON", 60, false);

    /// <inheritdoc/>
    protected override QTradeSpecialText Text => s_Text;
}
