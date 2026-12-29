using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Trade;

/// <summary>
/// CQNO_TRADE_CH_SPECIAL2_1 (QNO_TRADE_CH_SPECIAL2_1.h/.cpp, C135; dynamic initializer sub_8CB160, template Q001): the special trade quest of NPC_CH_SPECIAL2
/// (the shape <see cref="QTradeSpecial"/>: vf55 0x8CB1D0, vf70 0x8CB500, sub_8CB8A0 (TalkFirstNPC), vf22 0x8CB810 (Q018)).
/// </summary>
public sealed class QNO_TRADE_CH_SPECIAL2_1() : QTradeSpecial("QNO_TRADE_CH_SPECIAL2_1")
{
    /// <summary>CQNO_TRADE_CH_SPECIAL2_1::s_Text (QTRADE_SPECIAL_TEXT).</summary>
    public static readonly QTradeSpecialText s_Text =
        QTradeSpecialText.Make("QNO_TRADE_CH_SPECIAL2_1", "NPC_CH_SPECIAL2", "NPC_CH_KISAENG3", "MOB_CH_WHITETIGER", 20, false);

    /// <inheritdoc/>
    protected override QTradeSpecialText Text => s_Text;
}
