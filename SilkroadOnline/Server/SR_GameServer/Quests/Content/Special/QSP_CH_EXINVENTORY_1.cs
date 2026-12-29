using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Special;

/// <summary>
/// CQSP_CH_EXINVENTORY_1 (QSP_CH_EXINVENTORY_1.h/.cpp; the global g_QSP_CH_EXINVENTORY_1 0xD4CD28, dynamic initializer sub_8CEF30,
/// C141): the extra-inventory quest of NPC_CH_ACCESSORY. SetupConfig vf55 0x8CEFA0
/// (<see cref="QspExInventoryQuest"/>): no pre-quest, level 5, country 0, 10 ITEM_QSP_CH_EXINVENTORY_1_01 from MOB_CH_MANGNYANG (drop ratio 33).
/// </summary>
public sealed class QSP_CH_EXINVENTORY_1() : QspExInventoryQuest("QSP_CH_EXINVENTORY_1", null, null, 5, 0, "NPC_CH_ACCESSORY", 33.0f, "MOB_CH_MANGNYANG", 10, 5);
