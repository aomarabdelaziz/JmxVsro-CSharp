using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_HWAN_1_3 (QNO_CH_HWAN_1_3.cpp; object g_QNO_CH_HWAN_1_3 0xD576B0, dynamic initializer 0x8F3130, template Q001): after QNO_CH_HWAN_1_2, level 95;
/// NPC_CH_SHAMAN gives it, NPC_CH_PRIEST takes ITEM_QNO_CH_HWAN_1_3_01 (gathered from the three tomb stone
/// ghosts, 50 % each). SetupConfig vf55 0x8F31A0 (Q090, QUEST_HWAN_1_3_SETUP), slot 22 vf22 0x8F3460 (Q091,
/// QUEST_HWAN_1_3_TALK), slot 70 sub_8F4770 (folded: CBasicQuest::UpdateHwanSpots).
/// </summary>
public sealed class QNO_CH_HWAN_1_3() : BasicQuest("QNO_CH_HWAN_1_3")
{
    /// <summary>vf55 0x8F31A0 (Q090): <see cref="QuestTemplates.SetupHwan13"/> with the giver NPC_CH_SHAMAN.</summary>
    public override int SetupConfig(Game game) =>
        QuestTemplates.SetupHwan13(game, this, "QNO_CH_HWAN_1_3", "QNO_CH_HWAN_1_2", "NPC_CH_SHAMAN");

    /// <summary>vf22 0x8F3460 (Q091): <see cref="QuestTemplates.Hwan13Talk"/> with the giver NPC_CH_SHAMAN.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestTemplates.Hwan13Talk(game, this, obj, nKind, other, "NPC_CH_SHAMAN");

    /// <summary>70 (sub_8F4770, folded with the 1_3_1 / 1_4_1 and EU quests; QNO_CH_HWAN_1_4.cpp): CBasicQuest::UpdateHwanSpots.</summary>
    public override int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc) => UpdateHwanSpots(game, pc, npc);
}
