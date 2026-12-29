using System.Numerics;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_ADVENTURER_1 (QNO_EU_ADVENTURER_1.cpp, C137; object g_QNO_EU_ADVENTURER_1 0xD43408,
/// dynamic initializer sub_8B64D0, template Q001): three runs (m_by2D 3; level 16, party level 26)
/// at NPC_EU_ADVENTURER: five ITEM_QNO_EU_ADVENTURER_1_01 from MOB_AM_ARCHER_CLON (50 %), each used
/// within 420 of the beach (region 26714, 986 / 20 / 340) spawns MOB_QT_01_CRAB near the player;
/// five _02 from the crabs (50 %).
/// </summary>
public sealed class QNO_EU_ADVENTURER_1() : BasicQuest("QNO_EU_ADVENTURER_1")
{
    private const string AdventurerItem = "ITEM_QNO_EU_ADVENTURER_1_01";
    private const string AdventurerMob = "MOB_QT_01_CRAB";

    /// <summary>
    /// vf55 (0x8B6540): the stores in the binary's order; two gather missions (kind 1): five _02
    /// from MOB_QT_01_CRAB (bit 0) and five _01 from MOB_AM_ARCHER_CLON (bit 1, m_bTakeAll 0); the
    /// counted accept text (m_by1D 1, m_pszTalkStarted); the reward (slot 95 with 1): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_ADVENTURER_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 3;
        cond.Flags |= 1;
        cond.PartyLevel = 26;
        cond.MinLevel = 16;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.AcceptTextCounted = 1;
        npcList.Npcs[0] = "NPC_EU_ADVENTURER";
        Npcs2.Add("NPC_EU_ADVENTURER");
        RewardChoices = 2;
        QuestMission1 crab = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_ADVENTURER",
            Contents = "SN_CON_QNO_EU_ADVENTURER_1",
            MonsterCount = 1,
            ItemNeed = 5,
            ItemCodeName = "ITEM_QNO_EU_ADVENTURER_1_02",
        };
        crab.DropRatios[0] = 50.0f;
        crab.Monsters[0] = AdventurerMob;
        Missions.Add(crab);
        QuestMission1 archer = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = "NPC_EU_ADVENTURER",
            Contents = "SN_CON_QNO_EU_ADVENTURER_1",
            MonsterCount = 1,
            ItemNeed = 5,
            ItemCodeName = AdventurerItem,
            TakeAll = 0,
        };
        archer.DropRatios[0] = 50.0f;
        archer.Monsters[0] = "MOB_AM_ARCHER_CLON";
        Missions.Add(archer);
        TalkMenuTitle = "SN_NPC_EU_ADVENTURER_QS";
        TalkProgress = "SN_TALK_QNO_EU_ADVENTURER_1_01";
        TalkStarted = "SN_TALK_QNO_EU_ADVENTURER_1_02";
        TalkAccept = "SN_TALK_QNO_EU_ADVENTURER_1_03";
        TalkNoReward = "SN_TALK_QNO_EU_ADVENTURER_1_04";
        TalkCannot = "SN_TALK_QNO_EU_ADVENTURER_1_05";
        TalkReward = "SN_TALK_QNO_EU_ADVENTURER_1_06";
        ChatComplete = "SN_TALK_QNO_EU_ADVENTURER_1_07";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf01 (0x8B6840; the player, the item). Only ITEM_QNO_EU_ADVENTURER_1_01 (CompareText) with
    /// quest data: status 8 "_09"; status 7 / 1: the player's place (slot 86) within 420 of the beach
    /// (region 26714, 986 / 20 / 340): MOB_QT_01_CRAB spawned in the quest's world (m_570) at the
    /// player's place with a random angle (rand() / 32767 * 2 pi, as a WORD) and distance (20 .. 100),
    /// true (the monster's result is not read; a missing reference object asserts, false); farther
    /// "_08". Else false.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        QuestServer server = game.Quests.Server;
        if (QuestServer.CompareText(AdventurerItem, CodeNameOf(item) ?? string.Empty) != 0 || pc.GetQuestData(ID) == null)
            return false;
        if (pc.GetQuestStatus(ID) == 8)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_ADVENTURER_1_09");
            return false;
        }
        if (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 1)
            return false;
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        NavPlace placeTarget = new(new RegionId(26714), new Vector3(986.0f, 20.0f, 340.0f));
        if (!QuestServer.IsInRange(placePlayer, placeTarget, 420))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_ADVENTURER_1_08");
            return false;
        }
        if (game.RefData.FindRefObjByCodeName(AdventurerMob) is not { } refMob)
        {
            Diagnostics.AssertFail("CQNO_EU_ADVENTURER_1::CheckRaise: no " + AdventurerMob);
            return false;
        }
        uint dwAI = server.GetAIOfCodeName(AdventurerMob, 0);
        float fUnit = (float)(server.Rand() / 32767.0);
        float fAngle = (float)(fUnit * 6.2831854820251465 + 0.0);
        fUnit = (float)(server.Rand() / 32767.0);
        float fRadius = (float)(fUnit * 80.0 + 20.0);
        uint dwAngle = unchecked((ushort)(int)fAngle);
        uint dwWorld = Value570 | (uint)Value570Set << 16;
        server.SpawnMonster(dwWorld, 1, refMob.ID, dwAI, placePlayer, dwAngle, fRadius, null, 0);
        return true;
    }
}
