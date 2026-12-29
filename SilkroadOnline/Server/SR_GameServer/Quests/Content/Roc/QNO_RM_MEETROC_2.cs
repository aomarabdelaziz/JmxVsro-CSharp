using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_MEETROC_2 (QNO_RM_MEETROC_2.cpp; object g_QNO_RM_MEETROC_2 0xD60A58, dynamic initializer
/// sub_90BDF0, template Q001; C140 porter; vftable 0xB3D104): after QNO_RM_MEETROC_1 (any of; level
/// 80, party level 100) at NPC_RM_VILLAGECHIEF; two gather missions (kind 1): five
/// ITEM_QNO_RM_MEETROC_2_01 from the wing tribe (20 % each) and seven _02 from the wing tribe
/// spearmen (15 % each).
/// </summary>
public sealed class QNO_RM_MEETROC_2() : BasicQuest("QNO_RM_MEETROC_2")
{
    /// <summary>vf55 (0x90BE60): the stores in the binary's order; 1 when the reward loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_MEETROC_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        AnyPreQuests.Add("QNO_RM_MEETROC_1");
        cond.Flags |= 1;
        cond.PartyLevel = 100;
        cond.MinLevel = 80;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_RM_VILLAGECHIEF";
        Npcs2.Add("NPC_RM_VILLAGECHIEF");
        RewardChoices = 2;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            MonsterCount = 2,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_RM_VILLAGECHIEF",
            Contents = "SN_CON_QNO_RM_MEETROC_2_01",
            ItemNeed = 5,
            PayKind = 0,
            ItemCodeName = "ITEM_QNO_RM_MEETROC_2_01",
        };
        gather.DropRatios[0] = 20.0f;
        gather.DropRatios[1] = 20.0f;
        gather.Monsters[0] = "MOB_RM_WINGTRIBE_CLON";
        gather.Monsters[1] = "MOB_RM_WINGTRIBE";
        Missions.Add(gather);
        gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = "NPC_RM_VILLAGECHIEF",
            Contents = "SN_CON_QNO_RM_MEETROC_2_02",
            MonsterCount = 2,
            ItemNeed = 7,
            PayKind = 0,
            ItemCodeName = "ITEM_QNO_RM_MEETROC_2_02",
        };
        gather.DropRatios[0] = 15.0f;
        gather.DropRatios[1] = 15.0f;
        gather.Monsters[0] = "MOB_RM_WINGTRIBESPEAR_CLON";
        gather.Monsters[1] = "MOB_RM_WINGTRIBESPEAR";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_RM_VILLAGECHIEF_QS";
        TalkProgress = "SN_TALK_QNO_RM_MEETROC_2_01";
        TalkAccept = "SN_TALK_QNO_RM_MEETROC_2_02";
        TalkNoReward = "SN_TALK_QNO_RM_MEETROC_2_03";
        TalkCannot = "SN_TALK_QNO_RM_MEETROC_2_04";
        TalkReward = "SN_TALK_QNO_RM_MEETROC_2_05";
        ChatComplete = "SN_TALK_QNO_RM_MEETROC_2_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Slot 29 (vf29 0x90C1C0; event 8, the player first): the quest data is asked (not read), slot
    /// 63 (1); a ready quest updates the spots (no NPC) and gives back a repeat. Then
    /// QNO_RM_MEETROC_1's quest data gets W0C, the started flag and the reward key cleared and the
    /// mission mask 0xFF, its achievement count 0 (slot 109), saved, and its event 8 raised (the
    /// result). Without QNO_RM_MEETROC_1's data: an assert, 0.
    /// </summary>
    /// <remarks>Without a player: 0 (the original dereferences NULL). The assert returns 0 (the original: the assert's eax).</remarks>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        pc.GetQuestData(ID);
        DropQuest(game, pc, 1);
        if (Ready != 0)
        {
            UpdateSpots(game, pc, null);
            if (Condition is { } cond && cond.RepeatMax > 0 && cond.RepeatLeft < cond.RepeatMax)
                ++cond.RepeatLeft;
        }
        uint dwQuest1 = game.Quests.Server.GetQuestIDByCodeName("QNO_RM_MEETROC_1");
        if (pc.GetQuestData(dwQuest1) is not { } entry1)
        {
            Diagnostics.AssertFail("CQNO_RM_MEETROC_2::OnEvent08: no quest data of QNO_RM_MEETROC_1");
            return 0;
        }
        BasicQuestData data1 = new(entry1.Data);
        data1.W0C = 0;
        data1.Started = 0;
        data1.MissionMask = 0xFF;
        data1.RewardKey = 0;
        pc.SetQuestAchievementCount(game, dwQuest1, 0);
        pc.SaveQuestNow(game, dwQuest1);
        return pc.RaiseEvent(dwQuest1, 8, 0, null);
    }
}
