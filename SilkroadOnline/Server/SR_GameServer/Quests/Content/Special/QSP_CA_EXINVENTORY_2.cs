using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Special;

/// <summary>
/// CQSP_CA_EXINVENTORY_2 (QSP_CA_EXINVENTORY_2.h/.cpp; the global g_QSP_CA_EXINVENTORY_2 0xD4E880, dynamic initializer sub_8D0580,
/// C141): the extra-inventory quest of NPC_CA_ACCESSORY. SetupConfig vf55 0x8D05F0
/// (<see cref="QspExInventoryQuest"/>): after QSP_EU_EXINVENTORY_1, level 30, country 1, 20 ITEM_QSP_CA_EXINVENTORY_2_01 from MOB_AM_PUNISHER (drop ratio 20).
/// </summary>
public sealed class QSP_CA_EXINVENTORY_2() : QspExInventoryQuest("QSP_CA_EXINVENTORY_2", "QSP_EU_EXINVENTORY_1", null, 30, 1, "NPC_CA_ACCESSORY", 20.0f, "MOB_AM_PUNISHER", 20, 5);
