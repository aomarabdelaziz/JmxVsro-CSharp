using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Trade;

/// <summary>
/// CQNO_TRADE_RM_SPECIAL_1 (QNO_TRADE_RM_SPECIAL_1.h/.cpp, C135; dynamic initializer sub_8CD720, template Q001): the special trade quest of NPC_RM_SPECIAL
/// (the shape <see cref="QTradeSpecial"/>: vf55 0x8CD790, vf70 0x8CDAC0, sub_8CDE60 (TalkFirstNPC), vf22 0x8CDDD0 (Q018)).
/// </summary>
public sealed class QNO_TRADE_RM_SPECIAL_1() : QTradeSpecial("QNO_TRADE_RM_SPECIAL_1")
{
    /// <summary>CQNO_TRADE_RM_SPECIAL_1::s_Text (QTRADE_SPECIAL_TEXT).</summary>
    public static readonly QTradeSpecialText s_Text =
        QTradeSpecialText.Make("QNO_TRADE_RM_SPECIAL_1", "NPC_RM_SPECIAL", "NPC_RM_YOUNGWOMAN1", "MOB_RM_FEATHERMASK_CLON", 70, false);

    /// <inheritdoc/>
    protected override QTradeSpecialText Text => s_Text;
}
