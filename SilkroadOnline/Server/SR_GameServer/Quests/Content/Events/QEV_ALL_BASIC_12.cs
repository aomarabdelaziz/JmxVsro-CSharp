using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.Events;

/// <summary>
/// CQEV_ALL_BASIC_12 (QEV_ALL_BASIC_12.cpp; object g_QEV_ALL_BASIC_12, dynamic initializer
/// sub_87C000, template Q001): the potion merchant event quest of level 60. SetupConfig vf55
/// 0x87C070 (template Q015, QEV_ALL_BASIC_SETUP level 60), slot 23 vf23 0x87C430 (template Q002,
/// the text "SN_TALK_QEV_ALL_BASIC_12_03"), slot 31 sub_87BE20 (folded).
/// </summary>
/// <remarks>
/// The wave 1 example of the content templates (<see cref="AllBasicEventQuest"/>). Not registered
/// in <see cref="QuestContent.CreateObjects"/> yet: the registry order comes with the content port.
/// </remarks>
public sealed class QEV_ALL_BASIC_12() : AllBasicEventQuest("QEV_ALL_BASIC_12", 60, "SN_TALK_QEV_ALL_BASIC_12_03");
