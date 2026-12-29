using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Special;

/// <summary>
/// CQSP_EU_EXINVENTORY_1 (QSP_EU_EXINVENTORY_1.h/.cpp; the global g_QSP_EU_EXINVENTORY_1 0xD4E308, dynamic initializer sub_8D0270,
/// C141): the extra-inventory quest of NPC_EU_ACCESSORY. SetupConfig vf55 0x8D02E0
/// (<see cref="QspExInventoryQuest"/>): no pre-quest, level 5, country 1, 10 ITEM_QSP_EU_EXINVENTORY_1_01 from MOB_EU_MOVOI (drop ratio 33).
/// </summary>
public sealed class QSP_EU_EXINVENTORY_1() : QspExInventoryQuest("QSP_EU_EXINVENTORY_1", null, null, 5, 1, "NPC_EU_ACCESSORY", 33.0f, "MOB_EU_MOVOI", 10, 5);
