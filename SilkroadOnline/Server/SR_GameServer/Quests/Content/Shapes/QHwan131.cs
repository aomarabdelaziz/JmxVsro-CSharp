using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.China;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// sQHwan131Text (QHwan131.h): the texts of a HWAN_1_3_1 quest (the CH values: "QNO_CH_HWAN_1_3",
/// "NPC_CH_SHAMAN", "SN_CON_QNO_CH_HWAN_1_3_1", "SN_NPC_CH_SHAMAN_QS", SN_TALK_QNO_CH_HWAN_1_3_1_01 .. 12).
/// </summary>
/// <param name="PreQuest">pszPreQuest.</param>
/// <param name="SecondNpc">pszSecondNPC: the NPC that pays.</param>
/// <param name="Contents">pszContents.</param>
/// <param name="SecondTitle">pszSecondTitle.</param>
/// <param name="QuestName">The quest whose talk texts "SN_TALK_&lt;quest&gt;_01 .. 12" fill apszTalk[1 .. 12].</param>
public sealed record QHwan131Text(string PreQuest, string SecondNpc, string Contents, string SecondTitle, string QuestName)
{
    /// <summary>apszTalk[n] (1 .. 12; [0] is NULL).</summary>
    public string?[] Talk { get; } = MakeTalk(QuestName, 12);

    /// <summary>The two answers of the first page (apszTalk[2], "SN_TALK_COMMON_DENY").</summary>
    public string[] AcceptAnswers => _acceptAnswers ??= [Talk[2]!, "SN_TALK_COMMON_DENY"];

    private string[]? _acceptAnswers;

    /// <summary>The talk texts "SN_TALK_&lt;quest&gt;_nn" for 1 .. <paramref name="nCount"/>, [0] null.</summary>
    internal static string?[] MakeTalk(string questName, int nCount)
    {
        string?[] talk = new string?[nCount + 1];
        for (int i = 1; i <= nCount; ++i)
            talk[i] = $"SN_TALK_{questName}_{i:00}";
        return talk;
    }
}

/// <summary>
/// CQHwan131&lt;TQuest&gt; (QHwan131.h / QHwan131.inl, C133): the shape of QNO_CH_HWAN_1_3_1 and
/// QNO_EU_HWAN_1_3_1 (groups Q092 .. Q095; one copy per .obj in the binary). After the pre-quest
/// (level and party level 95), taken at NPC_CH_PRIEST, paid at the second NPC: the accept gives the
/// bell ITEM_QNO_CH_HWAN_1_3_02; rung at the tomb (region 23980) it spawns MOB_QT_CH_TOMBSTONE_01,
/// whose kill swaps the bell for ITEM_QNO_CH_HWAN_1_3_03 (the gather mission, kind 1).
/// </summary>
public abstract class QHwan131 : BasicQuest
{
    /// <summary>s_pszHwan131Bell.</summary>
    public const string Bell = "ITEM_QNO_CH_HWAN_1_3_02";
    /// <summary>s_pszHwan131Proof.</summary>
    public const string Proof = "ITEM_QNO_CH_HWAN_1_3_03";
    /// <summary>s_pszHwan131Mob.</summary>
    public const string Mob = "MOB_QT_CH_TOMBSTONE_01";
    /// <summary>s_pszHwan131Priest: the first NPC.</summary>
    public const string Priest = "NPC_CH_PRIEST";

    /// <summary>The quest with its code name and texts (TQuest::s_Text).</summary>
    protected QHwan131(string codeName, QHwan131Text text) : base(codeName) => Text = text;

    /// <summary>TQuest::s_Text.</summary>
    public QHwan131Text Text { get; }

    /// <summary>
    /// vf55 (group Q092; CH 0x8F39A0 / EU 0x8FB770). The stores in the binary's order. LoadReward's
    /// result when it is 0, else whether RegisterAtItem of the bell is not 0.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        QHwan131Text t = Text;
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQHwan131::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add(t.PreQuest);
        cond.Flags |= 1;
        cond.PartyLevel = 95;
        cond.MinLevel = 95;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = Priest;
        npcList.Npcs[1] = t.SecondNpc;
        Npcs2.Add(t.SecondNpc);
        RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            MonsterCount = 1,
            ItemNeed = 1,
            QuestID = ID,
            Index = 0,
            NpcCodeName = t.SecondNpc,
            Contents = t.Contents,
            PayKind = 0,
            ItemCodeName = Proof,
        };
        gather.DropRatios[0] = 0.0f;
        gather.Monsters[0] = Mob;
        Missions.Add(gather);
        TalkMenuTitles[0] = "SN_NPC_CH_PRIEST_QS";
        TalkMenuTitles[1] = t.SecondTitle;
        TalkProgress = t.Talk[1];
        TalkAccept = t.Talk[3];
        TalkNoReward = t.Talk[4];
        TalkCannot = t.Talk[5];
        TalkFail = t.Talk[6];
        TalkReward = t.Talk[7];
        ChatDeliver = t.Talk[8];
        ChatComplete = t.Talk[9];
        int nResult = LoadReward(game, ID, 0);
        if (nResult == 0)
            return nResult;
        return RegisterAtItem(game, Bell) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (group Q093; CH 0x8F3C60 / EU 0x8FBA30; the NPC, the event, the answer kind, the player).
    /// NPC_CH_PRIEST (handler 0) takes the quest, the second NPC (handler 1) pays. Kind 0: status 4
    /// page 1 with the progress text (the answers "_02" / COMMON_DENY); running without a reward: at
    /// the priest the "cannot" text, elsewhere "_11" (handler 1; page 2 both); with a reward: away
    /// from the second NPC "_12" (page 2), at it the reward window (page 3, handler 1); status 2 the
    /// reward window. Kind 1: the spots. Kind 2, status 4: page 1 accepts (answer 5; the mission
    /// items of kind 8 first) with a free slot (else the fail text): one bell given (a failed
    /// AddItem_EXT is logged), the quest started, the accept text and the save, then the deliver
    /// chat; page 2 closes. Otherwise page 2 closes and updates the spots, page 3 pays; then the menu
    /// closed, COMMON_END after a pay and the spots.
    /// </summary>
    /// <remarks>Without the player (a NULL dereference in the original): 0.</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        QHwan131Text t = Text;
        if (Ready == 0)
            return 0;
        if (other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        pc.GetQuestData(ID);
        QuestEventRegistration? priest = NpcHandlers01[0];
        QuestEventRegistration? second = NpcHandlers01[1];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, ID, TalkProgress, t.AcceptAnswers, 2, priest);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (HasReward(game, pc) == 0)
                {
                    int nOther = QuestServer.CompareText(Priest, CodeNameOf(obj) ?? string.Empty);
                    menu.Page = 2;
                    if (nOther != 0)
                        return QuestScriptUtil.ShowMenu(pc, this, t.Talk[11], 0, 1, second);
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, priest);
                }
                if (QuestServer.CompareText(t.SecondNpc, CodeNameOf(obj) ?? string.Empty) != 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, t.Talk[12], 0, 1, priest);
                }
            }
            else
            {
                byte byStatus = pc.GetQuestStatus(ID);
                if (byStatus != 2)
                    return byStatus;
            }
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, second);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return HelpersHWAN.Minus2(unchecked((uint)nKind));
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return HelpersHWAN.Minus2(menu.Page);
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, priest);
            byte byKinds = GetMissionKinds(pc);
            if ((byKinds & 8) != 0 && GiveMissionItems(game, pc, priest, byKinds) == 2)
                return 2;
            if (pc.FindEmptySlotNum(0, out _) == 0)
                return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, priest);
            pc.AddItemExt(game, 0, Bell, 1, out ushort wResult, 0, 0, 0, 0, true);
            if (wResult != 1)
                return HelpersHWAN.LogAddItemFailed(game, pc);
            if (pc.PrepareQuestData(game, ID) == 1)
            {
                StartQuest(game, pc);
                QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, priest);
                if (pc.GetQuestData(ID) != null)
                    pc.SaveQuestNow(game, ID);
            }
            return pc.SendQuestEventMessage(ChatDeliver) ? 1 : 0;
        }
        bool bPaid = false;
        uint dwPage = menu.Page;
        if (dwPage == 2)
        {
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, obj);
        }
        else if (dwPage == 3)
        {
            if (pc.GetQuestData(ID) is not { } payEntry)
            {
                HelpersHWAN.LogPayNoData(game, this, pc);
            }
            else
            {
                new BasicQuestData(payEntry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) != 0)
                    bPaid = true;
                else
                    HelpersHWAN.LogPayFailed(game, this, pc);
            }
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// vf01 (group Q094; CH 0x8F41D0 / EU 0x8FBFA0; the player, the item): the bell rung while
    /// running (7 / 1; else "cannot use") by a player without an earlier run (else "cannot use") who
    /// has no proof yet: within 100 of the tomb (region 23980, 706 / 230 / 1218; else "_10")
    /// MOB_QT_CH_TOMBSTONE_01 is spawned in the player's world at the player's position with a random
    /// angle (rand() / 32767 * 2 pi, as a WORD) and distance (90 .. 100). True when the spawn
    /// succeeded. A missing monster row asserts.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Bell, CodeNameOf(item) ?? string.Empty) != 0 || pc.GetQuestData(ID) == null)
            return false;
        if (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 1)
        {
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_ERR_CANNOT_USE_ITEM");
            return false;
        }
        if (pc.GetQuestAchievementCount(ID) != 0)
        {
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_ERR_CANNOT_USE_ITEM");
            return false;
        }
        if (QuestScriptUtil.InquireItem(game, pc, Proof, 2, -1) != 0)
            return false;
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        NavPlace placeTomb = new(new RegionId(23980), new Vector3(706.0f, 230.0f, 1218.0f));
        if (!QuestServer.IsInRange(placePlayer, placeTomb, 100))
        {
            pc.SendQuestEventMessage(Text.Talk[10]);
            return false;
        }
        if (QuestScriptUtil.InquireItem(game, pc, Proof, 2, -1) != 0)
            return false;
        NavPlace placeSpawn = new(pc.Place.Region, pc.Place.Position);
        QuestServer server = game.Quests.Server;
        float fUnit = (float)(server.Rand() / 32767.0);
        float fAngle = (float)(fUnit * 6.2831854820251465 + 0.0);
        fUnit = (float)(server.Rand() / 32767.0);
        float fRadius = (float)(fUnit * 10.0 + 90.0);
        if (game.RefData.FindRefObjByCodeName(Mob) is not { } refMob)
        {
            Diagnostics.AssertFail("CQHwan131::CheckRaise: no " + Mob);
            return false;
        }
        uint dwAI = server.GetAIOfCodeName(Mob, 0);
        uint dwAngle = unchecked((ushort)(int)fAngle);
        return server.SpawnMonster(HelpersHWAN.WorldInstanceOf(pc), 1, refMob.ID, dwAI, placeSpawn, dwAngle, fRadius, null, 0) != null;
    }

    /// <summary>
    /// vf24 (group Q095; CH 0x8F4640 / EU 0x8FC370; event 4: the player, the killed monster last).
    /// With quest data, MOB_QT_CH_TOMBSTONE_01 killed and no proof held: the bell removed, one proof
    /// given (a failed AddItem_EXT is logged with the JID), "_09", CBasicQuest::OnEvent04 and slot 69.
    /// The failing check's value, the log's or slot 69's result.
    /// </summary>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) == null)
            return 0;
        int nResult = QuestServer.CompareText(Mob, CodeNameOf(other) ?? string.Empty);
        if (nResult != 0)
            return nResult;
        nResult = QuestScriptUtil.InquireItem(game, pc, Proof, 2, -1);
        if (nResult != 0)
            return nResult;
        QuestTemplates.RemoveItems(game, pc, Bell);
        pc.AddItemExt(game, 0, Proof, 1, out ushort wResult, 0, 0, 0, 0, true);
        if (wResult != 1)
            return HelpersHWAN.LogAddItemFailed(game, pc);
        pc.SendQuestEventMessage(Text.Talk[9]);
        base.OnEvent04(game, obj, nEvent, nKind, other);
        return CheckComplete(game, pc, 0, 0, null, 0);
    }

    /// <summary>70 (sub_8F4770, folded; C135, QNO_CH_HWAN_1_4.cpp): CBasicQuest::UpdateHwanSpots.</summary>
    public override int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc) => UpdateHwanSpots(game, pc, npc);
}
