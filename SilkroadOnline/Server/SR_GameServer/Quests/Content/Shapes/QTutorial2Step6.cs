using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>sQTutorial2Step6Text (QTutorial2Step6.h): the texts of a step 6 quest (the CH_6 values in the docs).</summary>
/// <param name="PreQuest">"QTUTORIAL2_CH_5".</param>
/// <param name="Country">The start condition's country (CH 0, EU 1).</param>
/// <param name="Npc">"NPC_CH_SOLDIER_SO1" (EU: "NPC_EU_ADVICE3").</param>
/// <param name="Contents">"SN_CON_QTUTORIAL2_CH_6_1".</param>
/// <param name="MissionTalks">"SN_TALK_QTUTORIAL2_CH_3_04", "..._CH_6_09" (EU: _6_04, _6_10).</param>
/// <param name="Title">"SN_NPC_CH_SOLDIER_SO1_QS".</param>
/// <param name="Talks">[n]: "SN_TALK_QTUTORIAL2_CH_6_&lt;nn&gt;" (12 entries, 1 .. 11).</param>
/// <param name="TalkFail">m_pszTalkFail: CH "_11", EU "_07".</param>
/// <param name="Clothes">GiveArmor: the armour type of the clothes (CH 1, EU 9).</param>
/// <param name="Light">GiveArmor: the light armour type (CH 2, EU 10).</param>
/// <param name="Armor">GiveArmor: [gender 0 woman / 1 man, clothes / light / heavy, _AA_C / _FA_B].</param>
public sealed record QTutorial2Step6Text(
    string PreQuest, byte Country, string Npc, string Contents, string[] MissionTalks, string Title,
    string?[] Talks, string TalkFail, byte Clothes, byte Light, string[,,] Armor);

/// <summary>
/// CQTutorial2Step6&lt;TQuest&gt; (QTutorial2Step6.h / .inl, C133): the tutorial step 6 quests
/// CQTUTORIAL2_CH_6 and CQTUTORIAL2_EU_6 (QTUTORIAL2_EU_6.cpp). The soldier NPC gives the quest
/// with a weapon by the equipped weapon type (<see cref="GiveWeapon"/>); wearing armour (event 40)
/// completes the dialog mission; the reward (1100 exp, the reward slots) adds a pair of armour
/// items by gender and armour type. Overrides 22, 51, 55, 58, 61, 62, 63, 66 and 67.
/// </summary>
/// <remarks>
/// The addresses (CH_6 / EU_6): 22 0x889730 / 0x88A970 (group Q061), 51 0x889690 / 0x88A690
/// (Q060), 55 0x888F40 / 0x889E30, 58 0x8895D0 / 0x88A610 (Q059), 67 0x8891D0 / 0x88A0D0 (Q016),
/// GiveArmor sub_8893E0 / sub_88A2E0 (Q058); folded: 61 sub_889650, 62 sub_889590, 63 sub_88A5C0,
/// 66 sub_88A490. The slots 58 / 61 / 62 / 63 are <see cref="TutorialEventQuest"/>'s (event 40).
/// </remarks>
public abstract class QTutorial2Step6 : TutorialEventQuest
{
    /// <summary>The quest of the code name with its texts.</summary>
    protected QTutorial2Step6(string codeName, QTutorial2Step6Text text)
        : base(codeName, 40, BasicQuestHandlerSlot.Event40, text.Contents)
    {
        Text = text;
    }

    /// <summary>The texts of the quest (TQuest::s_Text).</summary>
    public QTutorial2Step6Text Text { get; }

    /// <summary>
    /// TQuest::GiveWeapon (CH_6 QTutorial2_GiveWeapon sub_8821A0, EU_6 QTutorial2_GiveEuWeapon
    /// sub_88A730): the weapon of the equipped weapon type given; AddItem_EXT's result.
    /// </summary>
    protected abstract int GiveWeapon(Game game, PlayerCharacter pc);

    /// <summary>
    /// Slot 55 (vf55; CH_6 0x888F40, EU_6 0x889E30): level 1, one NPC, one dialog mission, the talk
    /// texts, then its own reward (1100 exp). 1; 0 (asserted) without the set-up blocks.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQTutorial2Step6::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        QTutorial2Step6Text t = Text;
        cond.Flags |= QuestCondition.FlagQuestLists;
        AchievementLimit = 1;
        PreQuests.Add(t.PreQuest);
        cond.Flags |= QuestCondition.FlagCountry;
        cond.Country = t.Country;
        cond.Flags |= QuestCondition.FlagMinLevel;
        cond.PartyLevel = 1;
        cond.MinLevel = 1;
        RetryAfterDrop = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = t.Npc;
        Npcs2.Add(t.Npc);
        RewardChoices = 1;
        QuestMission6 mission = new()
        {
            Server = game.Quests.Server,
            Dw11 = 1,
            QuestID = ID,
            Index = 0,
            Contents = t.Contents,
            NpcCodeName = t.Npc,
            PayFlag = 1,
        };
        mission.Talks[0] = t.MissionTalks[0];
        mission.Talks[1] = t.MissionTalks[1];
        Missions.Add(mission);
        TalkMenuTitle = t.Title;
        TalkProgress = t.Talks[1];
        TalkAccept = t.Talks[2];
        TalkNoReward = t.Talks[3];
        TalkCannot = t.Talks[10];
        TalkFail = t.TalkFail;
        TalkReward = t.Talks[4];
        RewardIndexCount = 0;
        AddReward(new QuestReward { Exp = 1100 });
        return 1;
    }

    /// <summary>
    /// GiveArmor (CH_6 sub_8893E0, EU_6 sub_88A2E0; group Q058): the armour pair (_AA_C and _FA_B)
    /// of the player's gender (147: 1 man, 0 woman) and armour type (146: Clothes, Light, else
    /// heavy) given; another gender gives nothing. Both results go to the same WORD (only the
    /// second one counts). True when it is 1.
    /// </summary>
    public bool GiveArmor(Game game, ref ushort wResult, PlayerCharacter pc)
    {
        QTutorial2Step6Text t = Text;
        byte byArmor = pc.GetCurArmorType(null);
        int nType = byArmor == t.Clothes ? 0 : byArmor == t.Light ? 1 : 2;
        int nGender = -1;
        if (pc.GetGender() != 0)
        {
            if (pc.GetGender() == 1)
                nGender = 1;
        }
        else
        {
            nGender = 0;
        }
        if (nGender >= 0)
        {
            pc.AddItemExt(game, 0, t.Armor[nGender, nType, 0], 1, out wResult, 0, 0, 0, 0, true);
            pc.AddItemExt(game, 0, t.Armor[nGender, nType, 1], 1, out wResult, 0, 0, 0, 0, true);
        }
        return wResult == 1;
    }

    /// <summary>Slot 67 (group Q016): QuestScript::GiveSlotReward with <see cref="GiveArmor"/>.</summary>
    public override int GiveReward(Game game, PlayerCharacter pc, GameObject? npc) =>
        QTutorial2.GiveReward(game, this, pc, npc, GiveArmor);

    /// <summary>Slot 66 (sub_88A490): QuestScript::CanPaySlotReward with the two armour items.</summary>
    public override int CanPayQuest(Game game, PlayerCharacter pc) => QuestScriptUtil.CanPaySlotReward(game, this, pc, 2);

    /// <summary>
    /// Slot 51 (group Q060; event 40, armour worn, the player first): the dialog mission marked done
    /// (<see cref="TutorialQuest.MarkDialogMissionDone"/>, sent), then the spots with the object the
    /// first NPC's reference ID finds. 0 without quest data.
    /// </summary>
    /// <remarks>
    /// The original looks the NPC up with Quest::CGameServer slot 6 (CGame::FindObjectByID) by its
    /// reference object ID, as the port does.
    /// </remarks>
    public override int OnEvent40(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || NpcList is not { } list)
            return 0;
        GameObject? npc = game.Quests.Server.FindObject(game.Quests.Server.GetRefObjIDByCodeName(list.Npcs[0] ?? string.Empty));
        if (pc.Quests.Find(ID) is not { } entry)
            return 0;
        MarkDialogMissionDone(game, pc, entry, Text.Contents, false);
        return UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// Slot 22 (group Q061; the NPC, the event, the answer kind, the player): CBasicQuest::OnEvent01's
    /// pages without the script function and without the mission talk (slot 85). The accept needs a
    /// free slot (else talk [7]) and an equipped weapon (else talk [9]) and gives
    /// <see cref="GiveWeapon"/>'s weapon; the reward page needs armour worn (else talk [8]). A quest
    /// that is not ready or a kind other than 0 .. 2 gives 0 (the original's leftover eax).
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc || Condition is not { } condition)
            return 0;
        QTutorial2Step6Text t = Text;
        QuestEventRegistration? handler = NpcHandlerAt(FindNPCIndex(obj));
        QuestMenuContext menu = pc.Menu;
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind == 2)
        {
            if (pc.Quests.GetQuestStatus(ID) != 4)
                return ShowAnswerClosePage(game, pc, obj, true);
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return 0;
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return ShowQuestMenu(pc, TalkNoReward, 0, 1, handler);
            if (pc.FindEmptySlotNum(0, out _) < 1)
                return ShowQuestMenu(pc, t.Talks[7], 0, 1, handler);
            pc.GetEquipedWeaponType(out _, out uint dwWeaponIndex);
            if (dwWeaponIndex == 0)
                return ShowQuestMenu(pc, t.Talks[9], 0, 1, handler);
            GiveWeapon(game, pc);
            if (pc.Quests.PrepareQuestData(game, ID) != 1)
                return 0;
            StartQuest(game, pc);
            return ShowQuestMenu(pc, TalkAccept, 0, 1, handler);
        }
        if (nKind != 0)
            return 0;
        if (pc.Quests.GetQuestStatus(ID) == 4)
            return ShowOfferPage(game, pc, condition, handler);
        if (QuestScriptUtil.IsInProgress(pc, ID))
            return ShowRewardPage(game, pc, handler, t.Talks[8]);
        if (pc.Quests.GetQuestStatus(ID) != 2)
            return 0;
        menu.Page = 3;
        return ShowQuestMenu(pc, TalkReward, 5, 1, handler);
    }
}
