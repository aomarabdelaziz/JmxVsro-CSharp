using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Khotan;

/// <summary>
/// CQNO_KT_ACCESSORY_3 (QNO_KT_SMITH_3.h/.cpp, C141; the global g_QNO_KT_ACCESSORY_3 0xD3A060, dynamic initializer sub_8A60F0, template Q001): after QNO_KT_ACCESSORY_2 (level 55,
/// party level 71) at NPC_KT_ACCESSORY: one gather mission (kind 1) of 100 ITEM_QNO_KT_ACCESSORY_3_01 from MOB_TK_BONESOLDIER_CLON / MOB_TK_BONESOLDIER (20 %). Slot 22 is
/// QuestScript::PlainTalk (sub_8A5CA0).
/// </summary>
public sealed class QNO_KT_ACCESSORY_3() : BasicQuest("QNO_KT_ACCESSORY_3")
{
    /// <summary>vf55 (0x8A6160): the stores in the binary's order; the reward (slot 95 with 0): 1 when it loaded.</summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_KT_ACCESSORY_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_KT_ACCESSORY_2");
        cond.Flags |= 1;
        cond.PartyLevel = 71;
        cond.MinLevel = 55;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_KT_ACCESSORY";
        Npcs2.Add("NPC_KT_ACCESSORY");
        RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_KT_ACCESSORY",
            Contents = "SN_CON_QNO_KT_ACCESSORY_3",
            MonsterCount = 2,
            ItemNeed = 100,
            ItemCodeName = "ITEM_QNO_KT_ACCESSORY_3_01",
        };
        gather.DropRatios[0] = 20.0f;
        gather.DropRatios[1] = 20.0f;
        gather.Monsters[0] = "MOB_TK_BONESOLDIER_CLON";
        gather.Monsters[1] = "MOB_TK_BONESOLDIER";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_KT_ACCESSORY_QS";
        TalkProgress = "SN_TALK_QNO_KT_ACCESSORY_3_01";
        TalkAccept = "SN_TALK_QNO_KT_ACCESSORY_3_02";
        TalkNoReward = "SN_TALK_QNO_KT_ACCESSORY_3_03";
        TalkCannot = "SN_TALK_QNO_KT_ACCESSORY_3_04";
        TalkReward = "SN_TALK_QNO_KT_ACCESSORY_3_05";
        ChatComplete = "SN_TALK_QNO_KT_ACCESSORY_3_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>Slot 22 (sub_8A5CA0, folded): <see cref="QuestScriptUtil.PlainTalk"/>.</summary>
    /// <remarks>
    /// Deviation: the C++ port declares only slot 55 for this class (BASIC_QUEST_CLASS, so slot 22 is
    /// CBasicQuest::OnEvent01 there); QuestScriptUtil.h documents sub_8A5CA0 as the binary's slot 22
    /// of this class too, which is followed here.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.PlainTalk(game, this, obj, nKind, other);
}
