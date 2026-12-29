using System.Numerics;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_GENERAL_2 (QNO_EU_GENERAL_1.cpp, C136 porter, chunk 135; object g_QNO_EU_GENERAL_2
/// 0xD44470, dynamic initializer sub_8B88F0, template Q001): after QNO_EU_GENERAL_1, level 13 (party
/// level 23, the party condition) at NPC_EU_GENERAL. Two gather missions (kind 1): one
/// ITEM_QNO_EU_GENERAL_2_03 from MOB_QT_01_ROGUE (100 %) and one ITEM_QNO_EU_GENERAL_2_01 from
/// MOB_AM_ROGUE (25 %, not all taken). The item _01 used near the spot spawns MOB_QT_01_ROGUE and
/// four MOB_QT_01_ROGUE_CLON around the player (each with an OnTimer, 300000 ms).
/// </summary>
public sealed class QNO_EU_GENERAL_2() : BasicQuest("QNO_EU_GENERAL_2")
{
    private const string General2Item1 = "ITEM_QNO_EU_GENERAL_2_01";
    private const string General2Item3 = "ITEM_QNO_EU_GENERAL_2_03";
    private const string General2Mob = "MOB_QT_01_ROGUE";
    private const string General2Clone = "MOB_QT_01_ROGUE_CLON";

    /// <summary>
    /// vf55 (0x8B8960): the stores in the binary's order; the two gather missions (kind 1) are built
    /// by a loop over m_dw484 (2); the reward (slot 95 with 1): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_GENERAL_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_GENERAL_1");
        cond.Flags |= 1;
        cond.PartyLevel = 23;
        cond.MinLevel = 13;
        cond.Flags |= 0x10000;
        DivideType = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_GENERAL";
        Npcs2.Add("NPC_EU_GENERAL");
        RewardChoices = 2;
        for (int i = 0; i < (int)RewardChoices; ++i)
        {
            QuestMission1 gather = new()
            {
                Server = game.Quests.Server,
                QuestID = ID,
                NpcCodeName = "NPC_EU_GENERAL",
                Contents = "SN_CON_QNO_EU_GENERAL_2",
            };
            if (i == 0 || i == 1)
            {
                float fRatio;
                if (i == 0)
                {
                    fRatio = 100.0f;
                    gather.Index = 0;
                    gather.Monsters[0] = General2Mob;
                    gather.ItemCodeName = General2Item3;
                }
                else
                {
                    fRatio = 25.0f;
                    gather.Index = 1;
                    gather.Monsters[0] = "MOB_AM_ROGUE";
                    gather.ItemCodeName = General2Item1;
                    gather.Dw10D = 1;
                    gather.B111[0] = 1;
                    gather.TakeAll = 0;
                }
                gather.DropRatios[0] = fRatio;
                gather.ItemNeed = 1;
                gather.MonsterCount = 1;
            }
            Missions.Add(gather);
        }
        TalkMenuTitle = "SN_NPC_EU_GENERAL_QS";
        TalkProgress = "SN_TALK_QNO_EU_GENERAL_2_01";
        TalkAccept = "SN_TALK_QNO_EU_GENERAL_2_02";
        TalkNoReward = "SN_TALK_QNO_EU_GENERAL_2_03";
        TalkCannot = "SN_TALK_QNO_EU_GENERAL_2_04";
        TalkFail = "SN_TALK_QNO_EU_GENERAL_2_05";
        TalkReward = "SN_TALK_QNO_EU_GENERAL_2_06";
        TalkParty = "SN_TALK_QNO_EU_GENERAL_2_10";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf01 (0x8B8C40; the player, the item). The item _01 used by a player with the running quest
    /// (7 / 1); with the party condition (m_by2E; else "_08") and within 700 of the spot (region
    /// 25690, 773 / 124 / 110; else "_09"): MOB_QT_01_ROGUE is spawned in the player's world at the
    /// player's place, then four MOB_QT_01_ROGUE_CLON, each with a random angle (rand() / 32767 * 2
    /// pi, as a WORD) and distance (20 .. 100) and, when the spawn succeeded, an OnTimer. A missing
    /// reference row asserts: false. Else true (also when spawns fail).
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        QuestServer server = game.Quests.Server;
        if (QuestServer.CompareText(General2Item1, CodeNameOf(item) ?? string.Empty) != 0 || pc.GetQuestData(ID) == null ||
            (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 1))
            return false;
        if (DivideType == 1 && CheckParty(game, pc) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_GENERAL_2_08");
            return false;
        }
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        NavPlace placeSpot = new(new RegionId(25690), new Vector3(773.0f, 124.0f, 110.0f));
        if (!QuestServer.IsInRange(placePlayer, placeSpot, 700))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_GENERAL_2_09");
            return false;
        }
        if (game.RefData.FindRefObjByCodeName(General2Mob) is not { } refMob)
        {
            Diagnostics.AssertFail("CQNO_EU_GENERAL_2::CheckRaise: no " + General2Mob);
            return false;
        }
        uint dwAI = server.GetAIOfCodeName(General2Mob, 0);
        float fUnit = (float)(server.Rand() / 32767.0);
        float fAngle = (float)(fUnit * 6.2831854820251465 + 0.0);
        fUnit = (float)(server.Rand() / 32767.0);
        float fRadius = (float)(fUnit * 80.0 + 20.0);
        GameObject? mob = server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 1, refMob.ID, dwAI, placePlayer,
                                              unchecked((ushort)(int)fAngle), fRadius, null, 0);
        if (mob != null)
            AddTimer(mob);
        if (game.RefData.FindRefObjByCodeName(General2Clone) is not { } refClone)
        {
            Diagnostics.AssertFail("CQNO_EU_GENERAL_2::CheckRaise: no " + General2Clone);
            return false;
        }
        uint dwCloneAI = server.GetAIOfCodeName(General2Clone, 0);
        for (int nLeft = 4; nLeft != 0; --nLeft)
        {
            fUnit = (float)(server.Rand() / 32767.0);
            fAngle = (float)(fUnit * 6.2831854820251465 + 0.0);
            fUnit = (float)(server.Rand() / 32767.0);
            fRadius = (float)(fUnit * 80.0 + 20.0);
            GameObject? clone = server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 1, refClone.ID, dwCloneAI,
                                                    placePlayer, unchecked((ushort)(int)fAngle), fRadius, null, 0);
            if (clone != null)
                AddTimer(clone);
        }
        return true;
    }

    /// <summary>
    /// General2AddTimer (inline in vf01): a spawned monster gets its QNO_EU_GENERAL_2::OnTimer (kind
    /// 1, event 20, once after 300000 ms).
    /// </summary>
    private static void AddTimer(GameObject mob)
    {
        QuestMonsterTimeOutHandler timer = new();
        timer.SetTimer(300000, 0);
        mob.EventHandlers.AddHandler(1, 20, timer, null);
    }

    /// <summary>sub_8B73B0 (slot 24, folded with CQNO_EU_FERRY2_1): QuestScript::PartyGatherMissions.</summary>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.PartyGatherMissions(game, this, pc, nEvent, nKind, other as GameObject) : 0;

    /// <summary>
    /// vf27 (0x8B91C0; event 9: the deleted item in the fourth argument): _01 sends "_07", _03
    /// "_11"; then CBasicQuest::OnEvent09 (its result).
    /// </summary>
    /// <remarks>The original has no NULL tests; a missing player sends nothing here.</remarks>
    public override int OnEvent09(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        string code = CodeNameOf(other) ?? string.Empty;
        PlayerCharacter? pc = obj as PlayerCharacter;
        if (QuestServer.CompareText(General2Item1, code) == 0)
            pc?.SendQuestEventMessage("SN_TALK_QNO_EU_GENERAL_2_07");
        else if (QuestServer.CompareText(General2Item3, code) == 0)
            pc?.SendQuestEventMessage("SN_TALK_QNO_EU_GENERAL_2_11");
        return base.OnEvent09(game, obj, nEvent, nKind, other);
    }
}
