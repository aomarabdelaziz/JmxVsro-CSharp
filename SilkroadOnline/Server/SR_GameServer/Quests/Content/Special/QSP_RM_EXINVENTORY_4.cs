using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Special;

/// <summary>
/// CQSP_RM_EXINVENTORY_4 (QSP_RM_EXINVENTORY_4.h/.cpp; the global g_QSP_RM_EXINVENTORY_4 0xD4DD90, dynamic initializer sub_8CFF10,
/// C141): the extra-inventory quest of NPC_RM_YOUNGWOMAN2. SetupConfig vf55 0x8CFF80
/// (<see cref="QspExInventoryQuest"/>): after QSP_KT_EXINVENTORY_3, level 90, country 3, 50 ITEM_QSP_RM_EXINVENTORY_4_01 from MOB_RM_ROCKY (drop ratio 10).
/// </summary>
public sealed class QSP_RM_EXINVENTORY_4() : QspExInventoryQuest("QSP_RM_EXINVENTORY_4", "QSP_KT_EXINVENTORY_3", null, 90, 3, "NPC_RM_YOUNGWOMAN2", 10.0f, "MOB_RM_ROCKY", 50, 5);
