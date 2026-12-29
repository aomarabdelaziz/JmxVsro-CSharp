using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_POTION_5 (QNO_CH_POTION_5.h/.cpp, C134; vftable 0xB2DD2C; the global g_QNO_CH_POTION_5
/// 0xD2F950, dynamic initializer sub_8908C0, template Q001): the daily potion quest of NPC_CH_POTION
/// (the shape <see cref="QPotion5"/>, shared with QNO_CH_EUROPE_3; slots 22 0x890C60, 55 0x890930,
/// 103 0x891190, 104 0x891260).
/// </summary>
public sealed class QNO_CH_POTION_5() : QPotion5("QNO_CH_POTION_5")
{
    /// <summary>CQNO_CH_POTION_5::s_Text.</summary>
    public static readonly QPotion5Text s_Text = new(
        "NPC_CH_POTION",
        ["SN_CON_QNO_CH_POTION_5_01", "SN_CON_QNO_CH_POTION_5_02", "SN_CON_QNO_CH_POTION_5_03"],
        ["MOB_WC_HYEONGCHEON", "MOB_OA_ONG", "MOB_OA_REDSCORPION_CLON"],
        ["ITEM_QNO_CH_POTION_5_01", "ITEM_QNO_CH_POTION_5_02", "ITEM_QNO_CH_POTION_5_03"],
        ["ITEM_QNO_CH_POTION_5_04", "ITEM_QNO_CH_POTION_5_05", "ITEM_QNO_CH_POTION_5_06"],
        "SN_NPC_CH_POTION_QS",
        "SN_TALK_QNO_CH_POTION_5_04",   // accept
        "SN_TALK_QNO_CH_POTION_5_11",   // complete
        "SN_TALK_QNO_CH_POTION_5_01",   // first offer
        "SN_TALK_QNO_CH_POTION_5_02",   // its answer (page 10)
        "SN_TALK_QNO_CH_POTION_5_03",   // intro (page 10 -> 1)
        "SN_TALK_QNO_CH_POTION_5_05",   // no accept
        "SN_TALK_QNO_CH_POTION_5_06",   // no reward
        "SN_TALK_QNO_CH_POTION_5_07",   // cannot pay
        "SN_TALK_QNO_CH_POTION_5_08",   // reward window (running)
        "SN_TALK_QNO_CH_POTION_5_07",   // reward window (status 2)
        "SN_TALK_QNO_CH_POTION_5_10",   // same day
        "SN_TALK_QNO_CH_POTION_5_09",   // daily items given
        "SN_TALK_QNO_CH_POTION_5_07",   // daily items do not fit
        true);

    /// <inheritdoc/>
    protected override QPotion5Text Text => s_Text;
}
