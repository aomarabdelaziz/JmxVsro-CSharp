using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Basic;

/// <summary>
/// CBasicQuest (BasicQuest.h/.cpp; vftable 0xB3EC04, 103 slots; ctor 0x91E200, dtor 0x91E4F0): the
/// quest object of the quest scripts (CQuestAType for the listed quests, the CQEV_ALL_BASIC_* and
/// CQ* quests with a class of their own). Its script (the quest script functions, BuildMissions)
/// fills the members; the quest manager raises the game events into <see cref="RaiseEvent"/>,
/// which dispatches them to the handler slots 21 .. 54.
/// </summary>
/// <remarks>
/// <para>
/// The slots keep their numbers in the documentation; the partial files hold the members and the
/// base slots (this file), the event handlers 21 .. 54 (BasicQuest.Events.cs) and the quest slots
/// 55 .. 102 (BasicQuest.Slots.cs). Slots 28, 35, 37 .. 39, 41, 42, 44, 45, 49 .. 52 are nullsub_6
/// in the original (eax not set; 0 here); 47 / 48 are the body of 46; 73 the one of 72.
/// </para>
/// <para>
/// The handlers take the game, the first object of the event, the event, the kind and the other
/// object of the raise (a player, an item, a value: which one depends on the event, as in the
/// original's DWORDs).
/// </para>
/// </remarks>
public abstract partial class BasicQuest : QuestObject
{
    /// <summary>The NPCs of a quest (the handler tables have one entry per NPC).</summary>
    public const int MaxNpcs = QuestNpcList.MaxNpcs;

    /// <summary>
    /// CBasicQuest::ctor (0x91E200): the answers of the menus, the pre-quest counts 1, the ID 0,
    /// +0x570 {1, 1}; the flags and counts 0, +0x48C 1.
    /// </summary>
    protected BasicQuest(string codeName) : base(codeName)
    {
        Array.Fill(PreQuestCounts, (byte)1);
        ID = 0;
    }

    /// <summary>+030 m_apszNPCCodeName: the NPCs of LuaQuestInsertNpc (BuildMissions copies up to the script's NPC count).</summary>
    public readonly string?[] NpcCodeNames = new string?[5];
    /// <summary>+048 m_aapszNPCMenu: the 16 menu strings per NPC (BuildMissions, from the script block's menus).</summary>
    public readonly string?[,] NpcMenus = new string?[10, 16];
    /// <summary>+2C8 m_apszScriptFunc: the script functions (<see cref="QuestScriptFunction"/>).</summary>
    public readonly string?[] ScriptFunctions = new string?[10];
    /// <summary>+2F0 m_nScriptFuncCount.</summary>
    public int ScriptFunctionCount;
    /// <summary>+2F4 m_HandlerLinks: the links of the handlers the quest added to event tables.</summary>
    public EventHandlerLinks HandlerLinks { get; } = new();
    /// <summary>+300 m_bReady: 1 after slot 17 / 19.</summary>
    public uint Ready;
    /// <summary>+304 m_dw304.</summary>
    public uint Dw304;
    /// <summary>+308 m_pCondition: the start conditions (made by slots 17 / 19).</summary>
    public QuestCondition? Condition;
    /// <summary>+30C m_byBlockOperation: 1, event 20 blocks 0x60000.</summary>
    public byte BlockOperation;
    /// <summary>+310 m_pNPCList: the NPCs of the quest (made by slots 17 / 19).</summary>
    public QuestNpcList? NpcList;
    /// <summary>+314 m_apNPC: the NPCs found by slot 72 / 74.</summary>
    public readonly CharacterObject?[] Npcs = new CharacterObject?[MaxNpcs];
    /// <summary>+334 m_adwNPCHandler01: the registrations of event 1 at the NPCs.</summary>
    public readonly QuestEventRegistration?[] NpcHandlers01 = new QuestEventRegistration?[MaxNpcs];
    /// <summary>+354 m_adwNPCHandler10: event 10.</summary>
    public readonly QuestEventRegistration?[] NpcHandlers10 = new QuestEventRegistration?[MaxNpcs];
    /// <summary>+374 m_adwNPCHandler11: event 11.</summary>
    public readonly QuestEventRegistration?[] NpcHandlers11 = new QuestEventRegistration?[MaxNpcs];
    /// <summary>+394 m_adwNPCHandler60: event 60.</summary>
    public readonly QuestEventRegistration?[] NpcHandlers60 = new QuestEventRegistration?[MaxNpcs];
    /// <summary>+3B4 m_bContents: slot 69 updates the contents string.</summary>
    public uint Contents;
    /// <summary>+3B8 m_dwContentsText.</summary>
    public string? ContentsText;
    /// <summary>+3BC m_pNPCList2: the second NPC list (slot 74).</summary>
    public QuestNpcList? NpcList2;
    /// <summary>+3C0 m_mapValueList: the values of a key (slot 92, each value once).</summary>
    public SortedDictionary<uint, List<uint>> ValueLists { get; } = [];
    /// <summary>+3CC m_vecMissionNPC: the mission NPCs (slot 75).</summary>
    public List<string> MissionNpcs { get; } = [];
    /// <summary>+3DC m_vecNPC2 (slot 76).</summary>
    public List<string> Npcs2 { get; } = [];
    /// <summary>+3EC m_vecMission: the missions.</summary>
    public List<QuestMission> Missions { get; } = [];
    /// <summary>+3FC m_mapReward: the rewards by reward key.</summary>
    public SortedDictionary<byte, QuestReward> Rewards { get; } = [];
    /// <summary>+408 m_vecPreQuest: the quests needed, with <see cref="PreQuestCounts"/>.</summary>
    public List<string> PreQuests { get; } = [];
    /// <summary>+418 m_abPreQuestCount: 1 each (the achievement counts needed).</summary>
    public readonly byte[] PreQuestCounts = new byte[8];
    /// <summary>+420 m_vecFinishedQuest: status 5 and no achievement.</summary>
    public List<string> FinishedQuests { get; } = [];
    /// <summary>+430 m_vecRunningQuest: in progress (1, 7, 8).</summary>
    public List<string> RunningQuests { get; } = [];
    /// <summary>+440 m_vecNoAchievementQuest: no achievement.</summary>
    public List<string> NoAchievementQuests { get; } = [];
    /// <summary>+450 m_vecAnyPreQuest: one of them achieved.</summary>
    public List<string> AnyPreQuests { get; } = [];
    /// <summary>+460 m_vec460.</summary>
    public List<string> List460 { get; } = [];
    /// <summary>+470 m_vecMissionHandler: the handler of each mission (the shared handlers of the kinds).</summary>
    public List<MissionHandler> MissionHandlerList { get; } = [];
    /// <summary>+480 m_bEvent17: the player event 17 is used.</summary>
    public uint UsesEvent17;
    /// <summary>+484 m_dw484: the reward choices (slot 57).</summary>
    public uint RewardChoices;
    /// <summary>+488 m_bOneKillPerEvent: 0, event 6 stops at the first kill.</summary>
    public uint OneKillPerEvent;
    /// <summary>+48C m_dw48C: 1.</summary>
    public uint Dw48C = 1;
    /// <summary>+494 m_byRewardIndexCount.</summary>
    public byte RewardIndexCount;
    /// <summary>+495 m_byRewardKey.</summary>
    public byte RewardKey;
    /// <summary>+498 m_adwTalkMenuTitle: the talk menu title per NPC (more than one NPC).</summary>
    public readonly string?[] TalkMenuTitles = new string?[MaxNpcs];
    /// <summary>+4C0 m_pszTalkProgress [304]: the quest is running.</summary>
    public string? TalkProgress;
    /// <summary>+4C4 m_pszTalkAccept [305]: accepted.</summary>
    public string? TalkAccept;
    /// <summary>+4C8 m_pszTalkNoReward [306]: the reward does not fit.</summary>
    public string? TalkNoReward;
    /// <summary>+4CC m_pszTalkCannot [307]: cannot pay the missions.</summary>
    public string? TalkCannot;
    /// <summary>+4D0 m_pszTalkReward [308]: the reward window.</summary>
    public string? TalkReward;
    /// <summary>+4D4 m_pszTalkGiveAgain [309]: the give-again page.</summary>
    public string? TalkGiveAgain;
    /// <summary>+4D8 m_pszTalkFail [310]: the items do not fit.</summary>
    public string? TalkFail;
    /// <summary>+4DC m_dw4DC [311]: the eighth menu string of the script (BuildMissions copies the sixteen; not read).</summary>
    public string? Text4DC;
    /// <summary>+4E0 m_dwTalkMenuTitle [312]: the single NPC's talk menu title.</summary>
    public string? TalkMenuTitle;
    /// <summary>+4E4 m_pszChatComplete [313]: completed.</summary>
    public string? ChatComplete;
    /// <summary>+4E8 m_dw4E8 [314]: the eleventh menu string of the script (BuildMissions copies the sixteen; not read).</summary>
    public string? Text4E8;
    /// <summary>+4EC m_pszTalkRepeat [315]: the repeat count is used up.</summary>
    public string? TalkRepeat;
    /// <summary>+4F0 m_pszChatTimeOver [316]: the time is over.</summary>
    public string? ChatTimeOver;
    /// <summary>+4F4 m_pszChatDeliver [317]: the deliver items given.</summary>
    public string? ChatDeliver;
    /// <summary>+4F8 m_pszTalkStarted [318]: a counted accept.</summary>
    public string? TalkStarted;
    /// <summary>+4FC m_pszTalkParty [319]: the party condition fails.</summary>
    public string? TalkParty;
    /// <summary>
    /// +500 m_apszAnswer: the answers of the menus (one answer from [0], two from [1]): OK, ACCEPT,
    /// DENY, PREVIOUS, NEXT, REWARD.
    /// </summary>
    public readonly string[] Answers =
    [
        "SN_TALK_COMMON_OK",
        "SN_TALK_COMMON_ACCEPT",
        "SN_TALK_COMMON_DENY",
        "SN_TALK_COMMON_PREVIOUS",
        "SN_TALK_COMMON_NEXT",
        "SN_TALK_COMMON_REWARD",
    ];
    /// <summary>+518 m_psz518 [326]: a text CQNO_TQ_ORNAMENT_3's set-up stores.</summary>
    public string? Text518;
    /// <summary>+540 m_bRepeatable: the start ignores the achievement.</summary>
    public uint Repeatable;
    /// <summary>+544 m_bRetryAfterDrop: a dropped quest may start again.</summary>
    public uint RetryAfterDrop;
    /// <summary>+568 m_pCatchMonster: the catch-monster target (made by slots 17 / 19, set by slot 91).</summary>
    public QuestCatchMonster? CatchMonster;
    /// <summary>+56C m_by56C: 1, the events 26 / 27 handlers (Obj::SetField_0x56C).</summary>
    public byte By56C;
    /// <summary>+570 BASIC_QUEST_570: the WORD value (1).</summary>
    public ushort Value570 = 1;
    /// <summary>+572 BASIC_QUEST_570: the WORD set flag (1).</summary>
    public ushort Value570Set = 1;

    /// <summary>
    /// Slot 2 (vf02 0x91F840): the event to its handler slot. An unknown event is asserted and
    /// logged ("UNHANDLED QUEST EVENT!! EVENTID[%d]", OutputDebugStringA in the original), 0.
    /// </summary>
    public override int RaiseEvent(Game game, GameObject? obj, int nEvent, int nKind, object? arg)
    {
        switch (nEvent)
        {
            case 1: return OnEvent01(game, obj, 1, nKind, arg);
            case 2: return OnEvent02(game, obj, 2, nKind, arg);
            case 4: return OnEvent04(game, obj, 4, nKind, arg);
            case 5: return OnEvent05(game, obj, 5, nKind, arg);
            case 6: return OnEvent06(game, obj, 6, nKind, arg);
            case 7: return OnEvent07(game, obj, 7, nKind, arg);
            case 8: return OnEvent08(game, obj, 8, nKind, arg);
            case 9: return OnEvent09(game, obj, 9, nKind, arg);
            case 10: return OnEvent10(game, obj, 10, nKind, arg);
            case 11: return OnEvent11(game, obj, 11, nKind, arg);
            case 12: return OnEvent12(game, obj, 12, nKind, arg);
            case 14: return OnEvent14(game, obj, 14, nKind, arg);
            case 15: return OnEvent15(game, obj, 15, nKind, arg);
            case 17: return OnEvent17(game, obj, 17, nKind, arg);
            case 20: return OnEvent20(game, obj, 20, nKind, arg);
            case 21: return OnEvent21(game, obj, 21, nKind, arg);
            case 23: return OnEvent23(game, obj, 23, nKind, arg);
            case 24: return OnEvent24(game, obj, 24, nKind, arg);
            case 25: return OnEvent25(game, obj, 25, nKind, arg);
            case 26: return OnEvent26(game, obj, 26, nKind, arg);
            case 27: return OnEvent27(game, obj, 27, nKind, arg);
            case 28: return OnEvent28(game, obj, 28, nKind, arg);
            case 29: return OnEvent29(game, obj, 29, nKind, arg);
            case 30: return OnEvent30(game, obj, 30, nKind, arg);
            case 32: return OnEvent32(game, obj, 32, nKind, arg);
            case 33: return OnEvent33(game, obj, 33, nKind, arg);
            case 38: return OnEvent38(game, obj, 38, nKind, arg);
            case 39: return OnEvent39(game, obj, 39, nKind, arg);
            case 40: return OnEvent40(game, obj, 40, nKind, arg);
            case 53: return OnEvent53(game, obj, 53, nKind, arg);
            case 54: return OnEvent54(game, obj, 54, nKind, arg);
            case 59: return OnEvent59(game, obj, 59, nKind, arg);
            case 60: return OnEvent60(game, obj, 60, nKind, arg);
            case 61: return OnEvent61(game, obj, 61, nKind, arg);
            default:
                Diagnostics.AssertFail($"UNHANDLED QUEST EVENT!! EVENTID[{nEvent}]");
                return 0;
        }
    }

    /// <summary>
    /// Slot 3 (vf03 0x9222D0): an accepted quest in progress (status 1, 7, 8) with quest data
    /// resumes (slot 58). Another status is returned; 0 without quest data.
    /// </summary>
    public override int OnAccepted(Game game, PlayerCharacter pc)
    {
        byte byStatus = pc.Quests.GetQuestStatus(ID);
        if (byStatus != 1 && byStatus != 7 && byStatus != 8)
            return byStatus;
        if (pc.Quests.Find(ID) == null)
            return 0;
        return ResumeQuest(game, pc);
    }

    /// <summary>
    /// Slot 4 (vf04 0x91F280): "Quest Uninitialize: %s[%d]" logged, the four handlers of every NPC
    /// found unregistered, then slot 82. 0.
    /// </summary>
    public override int Uninitialize(Game game)
    {
        game.Quests.Server.Log(0, $"Quest Uninitialize: {CodeName}[{(int)ID}]");
        int nCount = NpcList?.Count ?? 0;
        for (int i = 0; i < nCount && i < MaxNpcs; ++i)
        {
            CharacterObject? npc = Npcs[i];
            if (npc == null)
                continue;
            npc.UnregisterEventHandler(NpcHandlers01[i]);
            npc.UnregisterEventHandler(NpcHandlers10[i]);
            npc.UnregisterEventHandler(NpcHandlers11[i]);
            npc.UnregisterEventHandler(NpcHandlers60[i]);
        }
        Clear();
        return 0;
    }

    /// <summary>
    /// Slot 13 (vf13 0x927A60): the quest's script file (the script folder and the code name) run
    /// again in the quest scripts' state with the quest ID in the script block; a failure asserts.
    /// </summary>
    public override void OnScriptReset13(Game game, uint dwID, string codeName)
    {
        Scripting.QuestScriptHost scripts = game.Quests.Scripts;
        string path = Path.Combine(scripts.ScriptFolder, codeName);
        scripts.QuestData.Block.QuestID = dwID;
        if (!scripts.QuestState.DoFile(path))
            Diagnostics.AssertFail("CBasicQuest::OnScriptReset13: " + path);
    }

    /// <summary>Slot 14 (vf14 0x927B70): the quest ID into the script block, then the missions built again from the code name.</summary>
    public override void OnScriptReset14(Game game, uint dwID, string codeName)
    {
        game.Quests.Scripts.QuestData.Block.QuestID = dwID;
        BuildMissions(game, codeName);
    }

    /// <summary>Slot 15 (vf15 0x927B90, jmp sub_869B60): every quest script file loaded again.</summary>
    public override void Slot15(Game game) => game.Quests.Scripts.LoadQuestFiles();

    /// <summary>
    /// Slot 79 (vf79 0x926B20, the folded CQuestBase::RegisterAtRefObj): the quest ID registered at
    /// the NPC's reference object.
    /// </summary>
    public virtual int RegisterAtNPC(Game game, string codeName) => RegisterAtRefObj(game, codeName);

    /// <summary>Slot 80 (vf80 0x926E70): the quest ID into the kill-player quests; true when it was new.</summary>
    public virtual bool AddToKillPlayerSet(Game game) => game.Quests.Lookups.KillPlayerQuests.Add(ID);

    /// <summary>Slot 81 (vf81 0x926EA0): the quest ID into the reputation quests; true when it was new.</summary>
    public virtual bool AddToReputationSet(Game game) => game.Quests.Lookups.ReputationQuests.Add(ID);

    /// <summary>
    /// Slot 82 (vf82 0x91F330): the script data freed and emptied, in the original's order: the
    /// missions, the mission handlers, the rewards, the value lists, the pre-quests, the mission NPCs,
    /// the second NPCs, the any-pre-quests, then the condition, the NPC list and the catch block.
    /// </summary>
    /// <remarks>
    /// The original frees the condition, the NPC list and the catch block and keeps the pointers
    /// (slot 17 / 19 makes new ones); here the objects stay with the quest.
    /// </remarks>
    public virtual void Clear()
    {
        Missions.Clear();
        MissionHandlerList.Clear();
        Rewards.Clear();
        ValueLists.Clear();
        PreQuests.Clear();
        MissionNpcs.Clear();
        Npcs2.Clear();
        AnyPreQuests.Clear();
    }

    /// <summary>
    /// Slot 89 (vf89 0x926CC0): the quest ID registered at the item's reference object (the map the
    /// use of an item reads).
    /// </summary>
    public virtual int RegisterAtItem(Game game, string codeName) => RegisterAtItemObj(game, codeName);
}

/// <summary>
/// CQuestAType (vftable 0xB2A914, 103 slots; QEV_WINTER_EVENT_2009.h): the quest object of a quest
/// script without a class of its own ("QUEST_LIST()", QuestScripts_CreateQuest sub_916330):
/// CBasicQuest with slot 55 = 1.
/// </summary>
public sealed class QuestAType(string codeName) : BasicQuest(codeName)
{
    /// <summary>Slot 55 (ReturnConst_1_3 0x5ECFD0): 1.</summary>
    public override int SetupConfig(Game game) => 1;
}
