using JmxVsro.GameServer.Objects;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Basic;

// CBasicQuest's quest slots 55 .. 102 (79 .. 82 and 89 are in BasicQuest.cs) and the helpers the
// quest classes share.
public abstract partial class BasicQuest
{
    /// <summary>Slot 55 (pure): the quest's set-up (missions, reward, NPCs) from its own class.</summary>
    public abstract int SetupConfig(Game game);

    /// <summary>
    /// Slot 17 (vf17 0x91E7F0, "Initialize"): the quest ID, the condition / NPC / catch blocks,
    /// SetupConfig, the mission handlers by mission kind (the code names checked), the reward flags,
    /// the NPCs, the repeat timer. 1 when ready.
    /// </summary>
    public override int Initialize(Game game)
    {
        QuestNotes.NotPorted("CBasicQuest::Initialize (vf17 0x91E7F0)");
        return 0;
    }

    /// <summary>Slot 19 (vf19 0x927BA0): slot 17 with the missions built from the code name (BuildMissions) instead of SetupConfig.</summary>
    public override int InitializeFromQuestList(Game game)
    {
        QuestNotes.NotPorted("CBasicQuest::InitializeFromQuestList (vf19 0x927BA0)");
        return 1;
    }

    /// <summary>Slot 56 (ReturnConst_1_3: mov eax, 1 / ret): 1.</summary>
    public virtual int Slot56() => 1;

    /// <summary>Slot 57 (vf57 0x91F7D0): the reward key from the reward's index list (with a reward index count), else the bits 0 .. RewardChoices - 1 added. The original returns the quest.</summary>
    public virtual void SetRewardKey(QuestReward reward)
    {
        QuestNotes.NotPorted("CBasicQuest::SetRewardKey (vf57 0x91F7D0)");
    }

    /// <summary>Slot 58 (vf58 0x922800): the quest resumes for the player (the script, the handlers, the spots).</summary>
    public virtual int ResumeQuest(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::ResumeQuest (vf58 0x922800)");
        return 0;
    }

    /// <summary>Slot 59 (vf59 0x922CF0): the player's reward key has a reward.</summary>
    public virtual int HasReward(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::HasReward (vf59 0x922CF0)");
        return 0;
    }

    /// <summary>Slot 60 (vf60 0x922D60): the reward of the player's reward key.</summary>
    public virtual QuestReward? GetReward(PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::GetReward (vf60 0x922D60)");
        return null;
    }

    /// <summary>Slot 61 (vf61 0x922DE0): the quest starts for the player (status 1, the handlers, log 200).</summary>
    public virtual int StartQuest(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::StartQuest (vf61 0x922DE0)");
        return 0;
    }

    /// <summary>Slot 62 (vf62 0x9235C0): the quest is closed for the player (the handlers off, log 201).</summary>
    public virtual int CloseQuest(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::CloseQuest (vf62 0x9235C0)");
        return 0;
    }

    /// <summary>Slot 63 (vf63 0x923930): the quest is dropped (the items taken, status 6, log 202).</summary>
    public virtual int DropQuest(Game game, PlayerCharacter pc, int nArg)
    {
        QuestNotes.NotPorted("CBasicQuest::DropQuest (vf63 0x923930)");
        return 0;
    }

    /// <summary>Slot 64 (nullsub_4, ret 4).</summary>
    public virtual void Slot64(uint dwArg)
    {
    }

    /// <summary>Slot 65 (vf65 0x924250, "CBasicQuest::PayQuest"): the mission items taken (gold / exp per item), then the reward (slot 67) and the close.</summary>
    public virtual int PayQuest(Game game, PlayerCharacter pc, GameObject? npc, int nArg)
    {
        QuestNotes.NotPorted("CBasicQuest::PayQuest (vf65 0x924250)");
        return 0;
    }

    /// <summary>Slot 66 (vf66 0x925130): the player has room for the reward and can give the mission items.</summary>
    public virtual int CanPayQuest(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::CanPayQuest (vf66 0x925130)");
        return 0;
    }

    /// <summary>Slot 67 (vf67 0x924CF0): the reward (items, exp, gold, inventory, skill points, reputation, Hwan level; log 204).</summary>
    public virtual int GiveReward(Game game, PlayerCharacter pc, GameObject? npc)
    {
        QuestNotes.NotPorted("CBasicQuest::GiveReward (vf67 0x924CF0)");
        return 0;
    }

    /// <summary>Slot 68 (vf68 0x9250A0): the reward items of the collection books noticed (the AP icon).</summary>
    public virtual void RefreshAPIcon(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::RefreshAPIcon (vf68 0x9250A0)");
    }

    /// <summary>Slot 69 (vf69 0x9259C0): the missions checked; the contents and the completed status.</summary>
    public virtual int CheckComplete(Game game, PlayerCharacter pc, int nArg, int bNoMission, string? codeName, int nArg5)
    {
        QuestNotes.NotPorted("CBasicQuest::CheckComplete (vf69 0x9259C0)");
        return 0;
    }

    /// <summary>Slot 70 (vf70 0x925D20): the spots (quest marks) of the NPCs for the player.</summary>
    public virtual int UpdateSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        QuestNotes.NotPorted("CBasicQuest::UpdateSpots (vf70 0x925D20)");
        return 0;
    }

    /// <summary>sub_87F5D0 (QTUTORIAL2_CH_3.cpp): slot 70 of CQTUTORIAL2_CH_2 / CH_3 / EU_2 / EU_3 (one body): UpdateSpots with the in-progress marks only at the first NPC (2) and the second one (3 with a reward, else 2).</summary>
    public int UpdateTutorialSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        QuestNotes.NotPorted("CBasicQuest::UpdateTutorialSpots (sub_87F5D0)");
        return 0;
    }

    /// <summary>sub_8F4770 (QNO_CH_HWAN_1_4.cpp): slot 70 of CQNO_CH_HWAN_1_3 / 1_3_1 / 1_4_1 and the EU ones (one body): UpdateSpots whose in-progress mark of a quest with several NPCs goes to the second NPC (3) with a reward, else to the first one (2).</summary>
    public int UpdateHwanSpots(Game game, PlayerCharacter pc, GameObject? npc)
    {
        QuestNotes.NotPorted("CBasicQuest::UpdateHwanSpots (sub_8F4770)");
        return 0;
    }

    /// <summary>sub_9108B0 (QNO_RM_ARCHEMY_8.cpp): slot 63 of CQNO_RM_MEETROC_ECT_1 .. 3 and CQNO_RM_ARCHEMY_1 .. 8 (one body): DropQuest without the script and the item removal: the timer, event 17 and gather handlers unregistered, the achievement, status 6, saved, logged 202, the quest block reset.</summary>
    public int DropGatherQuest(Game game, PlayerCharacter pc, int nArg)
    {
        QuestNotes.NotPorted("CBasicQuest::DropGatherQuest (sub_9108B0)");
        return 0;
    }

    /// <summary>Slot 71 (vf71 0x9262A0): the player may start the quest (the start conditions).</summary>
    public virtual int CanStart(Game game, PlayerCharacter pc, GameObject? npc, int bTimerFree)
    {
        QuestNotes.NotPorted("CBasicQuest::CanStart (vf71 0x9262A0)");
        return 0;
    }

    /// <summary>The slot 71 of CQTUTORIAL2_EU_1 (0x882C10) and CQTUTORIAL2_EU_7 (0x888640): a talk at an NPC other than the first nGivers (more than one NPC) fails, then CanStart's checks without the daily reset.</summary>
    public int CanStartTutorial2(Game game, PlayerCharacter pc, GameObject? npc, int bTimerFree, int nGivers)
    {
        QuestNotes.NotPorted("CBasicQuest::CanStartTutorial2 (0x882C10)");
        return 0;
    }

    /// <summary>Slot 72 (vf72 0x926ED0): the NPCs of the NPC list found, their handlers and talk menu. 1.</summary>
    public virtual int SetupNPCs(Game game)
    {
        QuestNotes.NotPorted("CBasicQuest::SetupNPCs (vf72 0x926ED0)");
        return 0;
    }

    /// <summary>Slot 73 (vf72 0x926ED0): the body of slot 72.</summary>
    public virtual int SetupNPCs73(Game game) => SetupNPCs(game);

    /// <summary>Slot 74 (vf74 0x927040): the same for the second NPC list (without the registration of slot 79). 1. The argument is not read.</summary>
    public virtual int SetupNPCs2(Game game, uint dwUnused)
    {
        QuestNotes.NotPorted("CBasicQuest::SetupNPCs2 (vf74 0x927040)");
        return 0;
    }

    /// <summary>Slot 75 (vf75 0x9271A0, "CBasicQuest::SetupMissionNPC"): the IDs of the mission NPCs sent.</summary>
    public virtual int SendMissionNpcIDs(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::SendMissionNpcIDs (vf75 0x9271A0)");
        return 0;
    }

    /// <summary>Slot 76 (vf76 0x9272F0): the IDs of the second NPCs sent.</summary>
    public virtual int SendNpcIDs2(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::SendNpcIDs2 (vf76 0x9272F0)");
        return 0;
    }

    /// <summary>Slot 77 (nullsub_2, ret 8).</summary>
    public virtual void Slot77(uint dwArg1, uint dwArg2)
    {
    }

    /// <summary>Slot 78 (vf78 0x922450): the quest ID registered at the monster of the mission.</summary>
    public virtual int RegisterAtMob(Game game, int nMission, int nIndex)
    {
        QuestNotes.NotPorted("CBasicQuest::RegisterAtMob (vf78 0x922450)");
        return 0;
    }

    /// <summary>Slot 83 (vf83 0x9208D0): the deliver / gather items of the missions given to the player.</summary>
    public virtual byte GiveMissionItems(Game game, PlayerCharacter pc, GameObject? npc, byte byKinds)
    {
        QuestNotes.NotPorted("CBasicQuest::GiveMissionItems (vf83 0x9208D0)");
        return 0;
    }

    /// <summary>Slot 84 (vf84 0x920E60): the mission kinds as bits (1: 3, 2: 4, 4: 6, 8: 8).</summary>
    public virtual byte GetMissionKinds(PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::GetMissionKinds (vf84 0x920E60)");
        return 0;
    }

    /// <summary>Slot 85 (vf85 0x91FC50): the talk of a mission NPC (deliver / dialog missions). 0 when a mission took the talk (or the NPC is not one of the quest's), 1 when none did.</summary>
    public virtual int OnMissionTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter? pc)
    {
        QuestNotes.NotPorted("CBasicQuest::OnMissionTalk (vf85 0x91FC50)");
        return 0;
    }

    /// <summary>Slot 86 (vf86 0x922340): the place of the object (its position, when its region is known).</summary>
    public virtual void GetObjPlace(GameObject obj, ref NavPlace place)
    {
        QuestNotes.NotPorted("CBasicQuest::GetObjPlace (vf86 0x922340)");
    }

    /// <summary>Slot 87 (vf87 0x9223C0): IGObj::SendQuestNpcChat.</summary>
    public virtual int SendNpcChat(Game game, GameObject obj, uint dwArg1, uint dwArg2)
    {
        QuestNotes.NotPorted("CBasicQuest::SendNpcChat (vf87 0x9223C0)");
        return 0;
    }

    /// <summary>Slot 88 (vf88 0x9223E0): the result info of a mission bit.</summary>
    public virtual int UpdateMissionResult(Game game, PlayerCharacter pc, uint dwArg, byte byBit, int bForce)
    {
        QuestNotes.NotPorted("CBasicQuest::UpdateMissionResult (vf88 0x9223E0)");
        return 0;
    }

    /// <summary>Slot 90 (vf90 0x9261D0): the party condition of the quest (the divide type) holds for the player.</summary>
    public virtual int CheckParty(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::CheckParty (vf90 0x9261D0)");
        return 0;
    }

    /// <summary>Slot 91 (vf91 0x9273E0): the catch-monster target. 1 when every value is set.</summary>
    public virtual int SetCatchMonster(Game game, string codeName, byte byArg)
    {
        QuestNotes.NotPorted("CBasicQuest::SetCatchMonster (vf91 0x9273E0)");
        return 0;
    }

    /// <summary>Slot 92 (vf92 0x927580): a value added to the list of the key (once).</summary>
    public virtual void AddListValue(uint dwKey, uint dwValue)
    {
        QuestNotes.NotPorted("CBasicQuest::AddListValue (vf92 0x927580)");
    }

    /// <summary>Slot 93 (vf93 0x9277C0): why the player cannot take the quest (0 can, 1 .. 5).</summary>
    public virtual int GetStartState(Game game, PlayerCharacter pc, byte byParty)
    {
        QuestNotes.NotPorted("CBasicQuest::GetStartState (vf93 0x9277C0)");
        return 0;
    }

    /// <summary>Slot 94 (vf94 0x9276F0): the player is in a shared party.</summary>
    public virtual byte IsInSharedParty(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::IsInSharedParty (vf94 0x9276F0)");
        return 0;
    }

    /// <summary>Slot 95 (vf95 0x9287C0): the reward of the quest ID from _RefQuestReward(_Items).</summary>
    public virtual int LoadReward(Game game, uint dwQuestID, byte byIndexCount)
    {
        QuestNotes.NotPorted("CBasicQuest::LoadReward (vf95 0x9287C0)");
        return 0;
    }

    /// <summary>Slot 96 (vf96 0x928E80): the player has a free slot per reward item stack.</summary>
    public virtual bool HasRewardSlots(Game game, PlayerCharacter pc, QuestReward reward)
    {
        QuestNotes.NotPorted("CBasicQuest::HasRewardSlots (vf96 0x928E80)");
        return false;
    }

    /// <summary>Slot 97 (vf97 0x929220): the group-0 item exchange of a count.</summary>
    public virtual int ExchangeReward(Game game, PlayerCharacter pc, GameObject? npc, byte byGroup, int nCount)
    {
        QuestNotes.NotPorted("CBasicQuest::ExchangeReward (vf97 0x929220)");
        return 0;
    }

    /// <summary>Slot 98 (vf98 0x928FC0): the group-0 exchange of everything the player has.</summary>
    public virtual int ExchangeAll(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::ExchangeAll (vf98 0x928FC0)");
        return 0;
    }

    /// <summary>Slot 99 (vf99 0x929460): an item given (IGObj::AddItem_EXT; rented when the code is known).</summary>
    public virtual int GiveItem(Game game, PlayerCharacter pc, string codeName, int nCount, string? rentCodeName, int nArg)
    {
        QuestNotes.NotPorted("CBasicQuest::GiveItem (vf99 0x929460)");
        return 0;
    }

    /// <summary>Slot 100 (sub_929540; folded with CNormalEvent::TakeItems): the items taken.</summary>
    public virtual int TakeItems(Game game, GameObject obj, string codeName, int nCount)
    {
        QuestNotes.NotPorted("CBasicQuest::TakeItems (sub_929540)");
        return 0;
    }

    /// <summary>Slot 101 (vf101 0x9295F0): the reward items' choice marks cleared.</summary>
    public virtual int ClearRewardSelection(Game game, PlayerCharacter pc)
    {
        QuestNotes.NotPorted("CBasicQuest::ClearRewardSelection (vf101 0x9295F0)");
        return 0;
    }

    /// <summary>Slot 102 (ReturnConst_0_7: xor eax, eax / ret): 0.</summary>
    public virtual int Slot102() => 0;

    /// <summary>sub_929660: the script function "&lt;code name&gt;()" fills the script block; its values are copied into the quest, the missions are built by kind and the reward is loaded (slot 95). A script that fails asserts and leaves the quest as it is.</summary>
    public void BuildMissions(Game game, string codeName)
    {
        QuestNotes.NotPorted("CBasicQuest::BuildMissions (sub_929660)");
    }
}
