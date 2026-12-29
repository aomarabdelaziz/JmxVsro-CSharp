using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_EUROPE_3 (QNO_CH_EUROPE_3.h/.cpp, C134; the dynamic initializer sub_8916E0, template
/// Q001): the daily quest of NPC_CH_EUROPE (the shape <see cref="QPotion5"/>, shared with
/// QNO_CH_POTION_5; slots 22 0x891A80, 55 0x891750, 103 0x891F50, 104 0x892020).
/// </summary>
public sealed class QNO_CH_EUROPE_3() : QPotion5("QNO_CH_EUROPE_3")
{
    /// <summary>CQNO_CH_EUROPE_3::s_Text.</summary>
    public static readonly QPotion5Text s_Text = new(
        "NPC_CH_EUROPE",
        ["SN_CON_QNO_CH_EUROPE_3_01", "SN_CON_QNO_CH_EUROPE_3_02", "SN_CON_QNO_CH_EUROPE_3_03"],
        ["MOB_WC_EARTHKING_CLON", "MOB_OA_DESERTTRUNKZ", "MOB_OA_REDSCORPION"],
        ["ITEM_QNO_CH_EUROPE_3_01", "ITEM_QNO_CH_EUROPE_3_02", "ITEM_QNO_CH_EUROPE_3_03"],
        ["ITEM_QNO_CH_EUROPE_3_04", "ITEM_QNO_CH_EUROPE_3_05", "ITEM_QNO_CH_EUROPE_3_06"],
        "SN_NPC_CH_EUROPE_QS",
        "SN_TALK_QNO_CH_EUROPE_3_02",   // accept
        "SN_TALK_QNO_CH_EUROPE_3_09",   // complete
        "SN_TALK_QNO_CH_EUROPE_3_01",   // first offer (page 1)
        null,
        null,
        "SN_TALK_QNO_CH_EUROPE_3_03",   // no accept
        "SN_TALK_QNO_CH_EUROPE_3_04",   // no reward
        "SN_TALK_QNO_CH_EUROPE_3_03",   // cannot pay
        "SN_TALK_QNO_CH_EUROPE_3_06",   // reward window (running)
        "SN_TALK_QNO_CH_EUROPE_3_05",   // reward window (status 2)
        "SN_TALK_QNO_CH_EUROPE_3_08",   // same day
        "SN_TALK_QNO_CH_EUROPE_3_07",   // daily items given
        "SN_TALK_QNO_CH_EUROPE_3_05",   // daily items do not fit
        false);

    /// <inheritdoc/>
    protected override QPotion5Text Text => s_Text;
}
