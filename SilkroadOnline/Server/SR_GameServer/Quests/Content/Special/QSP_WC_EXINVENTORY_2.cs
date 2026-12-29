using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Special;

/// <summary>
/// CQSP_WC_EXINVENTORY_2 (QSP_WC_EXINVENTORY_2.h/.cpp; the global g_QSP_WC_EXINVENTORY_2 0xD4D2A0, dynamic initializer sub_8CF240,
/// C141): the extra-inventory quest of NPC_WC_ACCESSORY. SetupConfig vf55 0x8CF2B0
/// (<see cref="QspExInventoryQuest"/>): after QSP_CH_EXINVENTORY_1, level 30, country 0, 20 ITEM_QSP_WC_EXINVENTORY_2_01 from MOB_WC_EARTHKING (drop ratio 20).
/// </summary>
public sealed class QSP_WC_EXINVENTORY_2() : QspExInventoryQuest("QSP_WC_EXINVENTORY_2", "QSP_CH_EXINVENTORY_1", null, 30, 0, "NPC_WC_ACCESSORY", 20.0f, "MOB_WC_EARTHKING", 20, 5);
