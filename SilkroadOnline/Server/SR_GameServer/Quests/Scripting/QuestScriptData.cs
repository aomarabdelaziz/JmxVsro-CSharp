using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.Quests.Scripting;

/// <summary>
/// GAMEWORLD_CREATE_REQUEST (GObjPC.h, 0x30 bytes; sub_4F37F0): the world and layer an instance
/// quest asks for (LuaSetWorldConfig / LuaSetInstanceWorldConfig), world and layer 1 to begin with.
/// </summary>
public sealed class QuestWorldRequest
{
    /// <summary>+00 wWorldID (1).</summary>
    public ushort WorldID = 1;
    /// <summary>+02 wLayer (1).</summary>
    public ushort Layer = 1;
    /// <summary>+04 Param: the creation parameters of the world.</summary>
    public GameWorldCreateParam Param { get; } = new();
}

/// <summary>
/// sQuestScriptListT (0x28 bytes): a name list a script fills. ListA (+0x3788) is the event list
/// (LuaInsertEvent, "EVENT_LIST()"), ListB (+0x37B0) the quest list (LuaInsertQuest, "QUEST_LIST()").
/// </summary>
public sealed class QuestScriptNameList
{
    /// <summary>+00 m_dw00: the value of the last entry (not set by the constructor).</summary>
    public uint Value;
    /// <summary>+04 m_nCount: the entries the script listed.</summary>
    public int Count;
    /// <summary>+08 m_vecName: the code names (the third argument).</summary>
    public List<string> Names { get; } = [];
    /// <summary>+18 m_vec18: the second argument of each entry.</summary>
    public List<string> Kinds { get; } = [];

    /// <summary>The names and the count dropped (the start of a list pass).</summary>
    public void Clear()
    {
        Names.Clear();
        Kinds.Clear();
        Count = 0;
    }
}

/// <summary>sQuestScriptAchievedItem (0x50 bytes): an achieved item of LuaSetAchievedItem; only the code name is written.</summary>
public struct QuestScriptAchievedItem
{
    /// <summary>+00 m_pszCodeName.</summary>
    public string? CodeName;
}

/// <summary>
/// sQuestScriptBlock (+0x7A8 of the script data, 0x2FE0 bytes): what the quest script functions
/// ("Lua...", QuestBase.cpp) write while a quest's script runs, and what CBasicQuest::BuildMissions
/// copies into the quest. The per-mission arrays are indexed by the script's mission index (0 .. 7).
/// </summary>
/// <remarks>
/// The fields keep the order and the offsets of the original in their documentation. The strings
/// are the script's strings (the original keeps the Lua state's char pointers). Fields nobody reads
/// keep their offset names.
/// </remarks>
public sealed class QuestScriptBlock
{
    /// <summary>The missions of a quest (the per-mission arrays).</summary>
    public const int MaxMissions = 8;
    /// <summary>The quest NPCs of the menu strings.</summary>
    public const int MaxMenuNpcs = 5;
    /// <summary>The menu strings of a quest NPC (REQUEST_ACCEPT_QUEST .. NOT_PARTY).</summary>
    public const int MenuStrings = 16;

    /// <summary>+0000 m_adwNPCHandler: the quest's NPC handlers.</summary>
    public readonly QuestEventRegistration?[] NpcHandlers = new QuestEventRegistration?[8];
    /// <summary>
    /// +0020 m_apszScriptFunc: LuaInsertQuestFunctionStringList (CONVERSATION_SINGLE, ABORTQUEST,
    /// ENDQUEST, RESTARTQUEST, STARTQUEST, UNIQUE_DEAD); the quest copies all ten.
    /// </summary>
    public readonly string?[] ScriptFunctions = new string?[10];
    /// <summary>+0048 m_nScriptFuncCount.</summary>
    public int ScriptFunctionCount;
    /// <summary>+004C m_nMissionCount: LuaSetMissionDataSize.</summary>
    public int MissionCount;
    /// <summary>+0050 m_str50.</summary>
    public string Str50 = string.Empty;
    /// <summary>+006C m_dwQuestID: the quest the script runs for.</summary>
    public uint QuestID;
    /// <summary>+0078 m_nMinLevel: LuaSetStartCodition (the last argument).</summary>
    public int MinLevel;
    /// <summary>+007C.</summary>
    public byte B7C;
    /// <summary>+007D m_byAchievementLimit: LuaSetAchievementLimit, the quest's +0x2D.</summary>
    public byte AchievementLimit;
    /// <summary>+007E m_byDivideType: LuaSetDivideType, the quest's +0x2E.</summary>
    public byte DivideType;
    /// <summary>+007F.</summary>
    public byte B7F;
    /// <summary>+0080 m_nAchievedItemCount: LuaSetAchievedItem.</summary>
    public int AchievedItemCount;
    /// <summary>+0084 m_apszNPC: LuaQuestInsertNpc, the quest's +0x30.</summary>
    public readonly string?[] Npcs = new string?[5];
    /// <summary>+0098 m_nNPCCount.</summary>
    public int NpcCount;
    /// <summary>+009C m_nMenuNPC: the NPC InsertQuestMenuStringList fills.</summary>
    public int MenuNpc;
    /// <summary>+00A0 m_dwFlags: the flags of the quest being set up (0x100000 LuaSetRealTime, ...).</summary>
    public uint Flags;
    /// <summary>+00A4 m_nRepeatMax: LuaStartDayLimit, the condition's +0C.</summary>
    public int RepeatMax;
    /// <summary>+00A8 m_abA8 (8 bytes).</summary>
    public readonly byte[] BA8 = new byte[8];
    /// <summary>+00B0 m_nTimeLimit: LuaSetLimitTimeStartCondition.</summary>
    public int TimeLimit;
    /// <summary>+00B4 m_byOtherStart: LuaSetOtherStartCondition.</summary>
    public byte OtherStart;
    /// <summary>+00B5 m_byDifferentString: LuaSetDifferentString.</summary>
    public byte DifferentString;
    /// <summary>+00B8 m_byJob: LuaSetJobTypeStartCondition.</summary>
    public byte Job;
    /// <summary>+00B9 m_bJobEqual.</summary>
    public byte JobEqual;
    /// <summary>+00BC m_dwBC: LuaSetDisableQuest, the quest's +0x304.</summary>
    public uint DisableQuest;
    /// <summary>+00C4 m_dwPartyLevel: LuaSetStartCodition.</summary>
    public uint PartyLevel;
    /// <summary>+00C8 m_byCountry: LuaSetRaceStartCodition.</summary>
    public byte Country;
    /// <summary>+00CC m_dwStartMethod: LuaSetStartMethod, the NPC list's +00.</summary>
    public uint StartMethod;
    /// <summary>+00D0 m_nNPCHandlerCount: the entries of <see cref="NpcHandlers"/> (the start NPCs of LuaSetStartMethod).</summary>
    public int NpcHandlerCount;
    /// <summary>+00D4 m_apszStartNPC.</summary>
    public readonly string?[] StartNpcs = new string?[8];
    /// <summary>+00F4 m_abF4 (0x24 bytes; QuestScriptData_Reset zeroes the first four).</summary>
    public readonly byte[] BF4 = new byte[0x24];
    /// <summary>+0118 m_nAchievedItem118: LuaSetAchievedItem argument 4.</summary>
    public int AchievedItem118;
    /// <summary>+011C m_nAchievedItem11C: argument 2.</summary>
    public int AchievedItem11C;
    /// <summary>+0120 m_nAchievedItem120: argument 3.</summary>
    public int AchievedItem120;
    /// <summary>+0124 m_nAchievedPoint: LuaSetAchievedPoint.</summary>
    public int AchievedPoint;
    /// <summary>+0128 m_pszAchievedPoint.</summary>
    public string? AchievedPointText;
    /// <summary>+012C m_nHwanLevel: LuaSetHwanLevel.</summary>
    public int HwanLevel;
    /// <summary>+0130 m_nSkillPoint: LuaSetAchievedSkillPont.</summary>
    public int SkillPoint;
    /// <summary>+0134 m_aAchievedItem.</summary>
    public readonly QuestScriptAchievedItem[] AchievedItems = new QuestScriptAchievedItem[10];
    /// <summary>+0454 m_anAchievedItemB.</summary>
    public readonly int[] AchievedItemsB = new int[10];
    /// <summary>+047C m_anAchievedItemA.</summary>
    public readonly int[] AchievedItemsA = new int[10];
    /// <summary>+04A4.</summary>
    public byte B4A4;
    /// <summary>+04A5 m_abyMissionIndex: the mission's index (the head +08).</summary>
    public readonly byte[] MissionIndex = new byte[MaxMissions];
    /// <summary>+04B0 m_anMissionKind: QUEST_MISSION_*.</summary>
    public readonly int[] MissionKind = new int[MaxMissions];
    /// <summary>+04D0 m_apszContents: the head +0D.</summary>
    public readonly string?[] Contents = new string?[MaxMissions];
    /// <summary>+04F0 m_apszDeliverNPC: kind 3 +15.</summary>
    public readonly string?[] DeliverNpc = new string?[MaxMissions];
    /// <summary>+0510 m_anDeliverCount: kind 3 +19.</summary>
    public readonly int[] DeliverCount = new int[MaxMissions];
    /// <summary>+0530 m_aanDeliverCount: kind 3 +1A.</summary>
    public readonly int[,] DeliverItemCount = new int[MaxMissions, 10];
    /// <summary>+0670 m_aapszDeliverItem: kind 3 +42.</summary>
    public readonly string?[,] DeliverItem = new string?[MaxMissions, 10];
    /// <summary>+07B0 m_aabyKillPlayer: kind 12 +1E.</summary>
    public readonly byte[,] KillPlayer = new byte[MaxMissions, 10];
    /// <summary>+0800 m_anKillPlayerCount: kind 12 +1D (a BYTE).</summary>
    public readonly int[] KillPlayerCount = new int[MaxMissions];
    /// <summary>+0820 m_anKillPlayer820: kind 12 +19 (a BYTE).</summary>
    public readonly int[] KillPlayer820 = new int[MaxMissions];
    /// <summary>+0840 m_adwKillPlayerFlags: kind 12 +15.</summary>
    public readonly uint[] KillPlayerFlags = new uint[MaxMissions];
    /// <summary>+0860 m_anMonsterCount.</summary>
    public readonly int[] MonsterCount = new int[MaxMissions];
    /// <summary>+0880 m_aanMonster880: kinds 1 / 2 (BYTEs +111 / +10D).</summary>
    public readonly int[,] Monster880 = new int[MaxMissions, 60];
    /// <summary>+1000 m_aapszMonster: kind 2 +19.</summary>
    public readonly string?[,] Monster = new string?[MaxMissions, 60];
    /// <summary>+1780 m_anMission1780: kind 1 +10D / kind 2 +109.</summary>
    public readonly int[] Mission1780 = new int[MaxMissions];
    /// <summary>+17A0 m_anMission17A0: kind 2 +149 / kind 12 +31.</summary>
    public readonly int[] Mission17A0 = new int[MaxMissions];
    /// <summary>+17C0 m_anMission17C0: kind 2 +14D (a BYTE).</summary>
    public readonly int[] Mission17C0 = new int[MaxMissions];
    /// <summary>+17E0 m_nRewardIndexCount: LuaSetMissionCompleteNum (a BYTE).</summary>
    public int RewardIndexCount;
    /// <summary>
    /// +17E4 m_aapszMenu: the 16 menu strings of the quest NPCs (InsertQuestMenuStringList:
    /// REQUEST_ACCEPT_QUEST, AT_ACCEPT, AT_DENY, NOT_ACHIEVED, ACHIEVED, NOT_ACHIEVED2,
    /// INVENTORY_FULL, CONTENT_STRING, GREETING, ACHIEVED_NOW, ABORT_BY_LEVELUP, COUNT_LIMIT,
    /// TIME_LIMIT_AUTO_ABORT, MIDDLE_ACHIEVED, ACCEPT_AFTER_ONE_CLEAR, NOT_PARTY).
    /// </summary>
    public readonly string?[,] Menu = new string?[MaxMenuNpcs, MenuStrings];
    /// <summary>+1924 m_abyDeliver2Count: kind 3 +6A.</summary>
    public readonly byte[] Deliver2Count = new byte[MaxMissions];
    /// <summary>+192C m_aanDeliver2Count: kind 3 +6B.</summary>
    public readonly int[,] Deliver2ItemCount = new int[MaxMissions, 10];
    /// <summary>+1A6C m_aapszDeliver2Item: kind 3 +93.</summary>
    public readonly string?[,] Deliver2Item = new string?[MaxMissions, 10];
    /// <summary>+1BAC m_abyDeliverTalkCount: kind 3 +BF.</summary>
    public readonly byte[] DeliverTalkCount = new byte[MaxMissions];
    /// <summary>+1BB4 m_aapszDeliverTalk: kind 3 +E8.</summary>
    public readonly string?[,] DeliverTalk = new string?[MaxMissions, 8];
    /// <summary>+1CB4 m_apszMission1CB4: kind 3 +108.</summary>
    public readonly string?[] Mission1CB4 = new string?[MaxMissions];
    /// <summary>+1CD4 m_anMission1CD4: kind 1 +249 / 3 +10C / 13 +1D.</summary>
    public readonly int[] Mission1CD4 = new int[MaxMissions];
    /// <summary>+1CF4 m_abyMission1CF4: kind 3 +110.</summary>
    public readonly byte[] Mission1CF4 = new byte[MaxMissions];
    /// <summary>+1CFC m_anMission1CFC: kind 3 +111.</summary>
    public readonly int[] Mission1CFC = new int[MaxMissions];
    /// <summary>+1D1C m_anGoldPerItem: kinds 1 / 3.</summary>
    public readonly int[] GoldPerItem = new int[MaxMissions];
    /// <summary>+1D3C m_anExpPerItem.</summary>
    public readonly int[] ExpPerItem = new int[MaxMissions];
    /// <summary>+1D5C m_anSPExpPerItem.</summary>
    public readonly int[] SPExpPerItem = new int[MaxMissions];
    /// <summary>+1D7C m_anTalkCount: kind 3 (the strings of <see cref="Talk"/>).</summary>
    public readonly int[] TalkCount = new int[MaxMissions];
    /// <summary>+1D9C m_abyExtended: 1 when an _EX mission function set the mission.</summary>
    public readonly byte[] Extended = new byte[MaxMissions];
    /// <summary>+1DA4 m_aapszTalk: kinds 3 / 6.</summary>
    public readonly string?[,] Talk = new string?[MaxMissions, 10];
    /// <summary>+1EE4 m_anMission1EE4: LuaSetCollectionItemMissionData_EX.</summary>
    public readonly int[] Mission1EE4 = new int[MaxMissions];
    /// <summary>+1F04 m_anMonster880Count.</summary>
    public readonly int[] Monster880Count = new int[MaxMissions];
    /// <summary>+1F24 m_anPayKind: kind 1 +24D (a BYTE).</summary>
    public readonly int[] PayKind = new int[MaxMissions];
    /// <summary>+1F44 m_nDependencyCount: LuaSetDependencyQuestCount.</summary>
    public int DependencyCount;
    /// <summary>+1F48 m_anDependency: the quest's +0x418 (BYTEs).</summary>
    public readonly int[] Dependencies = new int[17];
    /// <summary>+1F8C m_nTimeKind: LuaSetDayOrNight, the condition's +08.</summary>
    public int TimeKind;
    /// <summary>+1F90 m_anMission1F90: kind 2 +14E.</summary>
    public readonly int[] Mission1F90 = new int[MaxMissions];
    /// <summary>+1FB0 m_apszMissionNPC: kinds 1 / 13 +15.</summary>
    public readonly string?[] MissionNpc = new string?[MaxMissions];
    /// <summary>+1FD0 m_aafDropRatio: kind 1 +14D.</summary>
    public readonly float[,] DropRatio = new float[MaxMissions, 60];
    /// <summary>+2750 m_aapszDropMonster: kind 1 +1D.</summary>
    public readonly string?[,] DropMonster = new string?[MaxMissions, 60];
    /// <summary>+2ED0 m_anItemNeed: kind 1 +23D.</summary>
    public readonly int[] ItemNeed = new int[MaxMissions];
    /// <summary>+2EF0 m_apszItemCodeName: kind 1 +241.</summary>
    public readonly string?[] ItemCodeName = new string?[MaxMissions];
    /// <summary>+2F10 m_anDifferentQuest: kind 9 +15.</summary>
    public readonly int[] DifferentQuest = new int[MaxMissions];
    /// <summary>+2F30 m_apszDifferentQuest: kind 9 +19.</summary>
    public readonly string?[] DifferentQuestName = new string?[MaxMissions];
    /// <summary>+2F50 m_apszTalismanTheme: kind 13 +19.</summary>
    public readonly string?[] TalismanTheme = new string?[MaxMissions];
    /// <summary>+2F70 m_wKillPlayerSet: kind 12 (the set +25).</summary>
    public ushort KillPlayerSet;
    /// <summary>+2F74 m_vec2F74: LuaInsertMissionNPC.</summary>
    public List<string> MissionNpcNames { get; } = [];
    /// <summary>+2F84 m_vec2F84: LuaInsertMissionOrCompleteNpc.</summary>
    public List<string> MissionOrCompleteNpcNames { get; } = [];
    /// <summary>+2F94 m_vec2F94: LuaInsertQuestNeedItem.</summary>
    public List<string> NeedItemNames { get; } = [];
    /// <summary>+2FA4 m_vec2FA4: LuaInsertDependancyQuests.</summary>
    public List<string> DependencyQuestNames { get; } = [];
    /// <summary>+2FB4 m_vec2FB4: LuaInsertDependancyQuestsOneClear.</summary>
    public List<string> DependencyOneClearNames { get; } = [];
    /// <summary>+2FC4 m_map2FC4 (sub_92D3C0): a 4-byte key and value.</summary>
    public SortedDictionary<uint, uint> Map2FC4 { get; } = [];
    /// <summary>+2FD0 m_pPlayer: the player the quest script runs for.</summary>
    public GameObject? Player;
    /// <summary>+2FD4 m_pObject: the other object of the event.</summary>
    public GameObject? Object;
    /// <summary>+2FD8 m_nKind: the kind of the event.</summary>
    public int Kind;
    /// <summary>+2FDC m_dwHandlers: the event handlers of the running COnEnterWorld.</summary>
    public EventHandlers? Handlers;

    /// <summary>
    /// The block zeroed by LuaSetStartCodition (sub_869F90): every value, string and count. The
    /// original memsets over the string, the five name vectors and the map as well (their buffers
    /// leak, the map loses its head node); here they are cleared.
    /// </summary>
    public void Clear()
    {
        Array.Clear(NpcHandlers);
        Array.Clear(ScriptFunctions);
        ScriptFunctionCount = 0;
        MissionCount = 0;
        Str50 = string.Empty;
        QuestID = 0;
        MinLevel = 0;
        B7C = 0;
        AchievementLimit = 0;
        DivideType = 0;
        B7F = 0;
        AchievedItemCount = 0;
        Array.Clear(Npcs);
        NpcCount = 0;
        MenuNpc = 0;
        Flags = 0;
        RepeatMax = 0;
        Array.Clear(BA8);
        TimeLimit = 0;
        OtherStart = 0;
        DifferentString = 0;
        Job = 0;
        JobEqual = 0;
        DisableQuest = 0;
        PartyLevel = 0;
        Country = 0;
        StartMethod = 0;
        NpcHandlerCount = 0;
        Array.Clear(StartNpcs);
        Array.Clear(BF4);
        AchievedItem118 = 0;
        AchievedItem11C = 0;
        AchievedItem120 = 0;
        AchievedPoint = 0;
        AchievedPointText = null;
        HwanLevel = 0;
        SkillPoint = 0;
        Array.Clear(AchievedItems);
        Array.Clear(AchievedItemsB);
        Array.Clear(AchievedItemsA);
        B4A4 = 0;
        Array.Clear(MissionIndex);
        Array.Clear(MissionKind);
        Array.Clear(Contents);
        Array.Clear(DeliverNpc);
        Array.Clear(DeliverCount);
        Array.Clear(DeliverItemCount);
        Array.Clear(DeliverItem);
        Array.Clear(KillPlayer);
        Array.Clear(KillPlayerCount);
        Array.Clear(KillPlayer820);
        Array.Clear(KillPlayerFlags);
        Array.Clear(MonsterCount);
        Array.Clear(Monster880);
        Array.Clear(Monster);
        Array.Clear(Mission1780);
        Array.Clear(Mission17A0);
        Array.Clear(Mission17C0);
        RewardIndexCount = 0;
        Array.Clear(Menu);
        Array.Clear(Deliver2Count);
        Array.Clear(Deliver2ItemCount);
        Array.Clear(Deliver2Item);
        Array.Clear(DeliverTalkCount);
        Array.Clear(DeliverTalk);
        Array.Clear(Mission1CB4);
        Array.Clear(Mission1CD4);
        Array.Clear(Mission1CF4);
        Array.Clear(Mission1CFC);
        Array.Clear(GoldPerItem);
        Array.Clear(ExpPerItem);
        Array.Clear(SPExpPerItem);
        Array.Clear(TalkCount);
        Array.Clear(Extended);
        Array.Clear(Talk);
        Array.Clear(Mission1EE4);
        Array.Clear(Monster880Count);
        Array.Clear(PayKind);
        DependencyCount = 0;
        Array.Clear(Dependencies);
        TimeKind = 0;
        Array.Clear(Mission1F90);
        Array.Clear(MissionNpc);
        Array.Clear(DropRatio);
        Array.Clear(DropMonster);
        Array.Clear(ItemNeed);
        Array.Clear(ItemCodeName);
        Array.Clear(DifferentQuest);
        Array.Clear(DifferentQuestName);
        Array.Clear(TalismanTheme);
        KillPlayerSet = 0;
        MissionNpcNames.Clear();
        MissionOrCompleteNpcNames.Clear();
        NeedItemNames.Clear();
        DependencyQuestNames.Clear();
        DependencyOneClearNames.Clear();
        Map2FC4.Clear();
        Player = null;
        Object = null;
        Kind = 0;
        Handlers = null;
    }
}

/// <summary>An entry of the vector +0x37F4 of the script data (0x4C bytes: two strings).</summary>
public readonly record struct QuestScriptEntry37F4(string Str00, string Str20);

/// <summary>
/// CQuestScriptData (0x3804 bytes; sub_92CD90): the data the script functions of the quest and
/// event scripts fill and read while a script runs. Two exist, one per script state
/// (<see cref="QuestScriptHost.QuestData"/>, 0xC826F4, and <see cref="QuestScriptHost.EventData"/>,
/// 0xC82780).
/// </summary>
/// <remarks>
/// The constructor of the original zero-fills everything from +0x30 up to the lists; the fields
/// here start at zero, the kind is "Event" and the world request is world 1, layer 1.
/// </remarks>
public sealed class QuestScriptData
{
    /// <summary>+0000 m_WorldReq.</summary>
    public QuestWorldRequest WorldRequest { get; } = new();

    // +0x30 .. +0x7A8: the event block the event script functions fill (SetEventOne,
    // InsertPayItemCodeName, ...) and CNormalEvent::InsertScriptData copies into the event.

    /// <summary>+0030 m_pszTalkMenuItem: SetEventOne, the event's +1F0.</summary>
    public string? TalkMenuItem;
    /// <summary>+0034 m_apszNPC: LuaInsertNpc / InsertMenuStringList.</summary>
    public readonly string?[] Npcs = new string?[5];
    /// <summary>+0048 m_apszPayItem: InsertPayItemCodeName.</summary>
    public readonly string?[] PayItems = new string?[100];
    /// <summary>+01D8 m_apszDropItem: LuaInsertDropItem.</summary>
    public readonly string?[] DropItems = new string?[20];
    /// <summary>+0228 m_aapszMenu: InsertMenuStringList, per NPC.</summary>
    public readonly string?[,] Menu = new string?[5, 10];
    /// <summary>+02F0.</summary>
    public uint Dw2F0;
    /// <summary>+02F4 m_apszAnswer: SetEventTwo, the event's +878.</summary>
    public readonly string?[] Answers = new string?[6];
    /// <summary>
    /// +030C m_apszFunction: LuaInsertFunctionStringList (0 CONVERSATION_SINGLE,
    /// 1 GET_AVAILABLE_INTERACTION, 2 EVENT_NPC_SPWAN, 3 EVENT_TIMER).
    /// </summary>
    public readonly string?[] Functions = new string?[10];
    /// <summary>+0334 m_nFunctionCount.</summary>
    public int FunctionCount;
    /// <summary>+0338 m_aadwNPCHandler: the NPC handlers (per NPC).</summary>
    public readonly QuestEventRegistration?[,] NpcHandlers = new QuestEventRegistration?[5, 8];
    /// <summary>+03D8 m_nPayItemCount.</summary>
    public int PayItemCount;
    /// <summary>+03DC m_nRatioCount: InsertPayItemRatio.</summary>
    public int RatioCount;
    /// <summary>+03E0 m_nDropItemCount: SetEventOne.</summary>
    public int DropItemCount;
    /// <summary>+03E4.</summary>
    public uint Dw3E4;
    /// <summary>+03E8 m_afCumRatio.</summary>
    public readonly float[] CumulativeRatios = new float[100];
    /// <summary>+0578 m_afDropRatio.</summary>
    public readonly float[] DropRatios = new float[20];
    /// <summary>+05C8 m_afRatio: InsertPayItemRatio.</summary>
    public readonly float[] Ratios = new float[100];
    /// <summary>+0758 m_dw758: the quest ID LuaLocalTimer / LuaSetUpdateQuestTimeLimit work on; the event ID of SetEventOne.</summary>
    public uint Dw758;
    /// <summary>+075C m_byGlobalEvent: SetEventOne, the event's +2F.</summary>
    public byte GlobalEvent;
    /// <summary>+0760 m_nAutoQuest: SetEventOne, the event's +24.</summary>
    public int AutoQuest;
    /// <summary>+0764.</summary>
    public uint Dw764;
    /// <summary>+0768 m_by768: the event's +2D.</summary>
    public byte By768;
    /// <summary>+0770 m_pPlayer: the player of the event script.</summary>
    public GameObject? Player;
    /// <summary>+0774 m_pObject: the object of the event (the NPC).</summary>
    public GameObject? Object;
    /// <summary>+0778 m_dwEventKind: the talk kind (LuaGetEventID).</summary>
    public uint EventKind;
    /// <summary>+077C m_nNPCIndex: the NPC's index (LuaNpcHandlerNum).</summary>
    public int NpcIndex;
    /// <summary>+0780 m_Place: the place LuaSpawnObject may use.</summary>
    public NavPlace Place;
    /// <summary>+0798 m_nNPCCount: LuaInsertNpc.</summary>
    public int NpcCount;
    /// <summary>+079C m_nMenuNPC: the NPC InsertMenuStringList fills.</summary>
    public int MenuNpc;
    /// <summary>+07A0 m_nOtherEventFlag: LuaOtherEventFlag.</summary>
    public int OtherEventFlag;
    /// <summary>+07A4 m_nNpcSpawnCount: LuaNpcSpownCount.</summary>
    public int NpcSpawnCount;
    /// <summary>+07A8 m_Block: the quest script block.</summary>
    public QuestScriptBlock Block { get; } = new();
    /// <summary>+3788 m_ListA: the event list ("EVENT_LIST()").</summary>
    public QuestScriptNameList ListA { get; } = new();
    /// <summary>+37B0 m_ListB: the quest list ("QUEST_LIST()").</summary>
    public QuestScriptNameList ListB { get; } = new();
    /// <summary>+37D8 m_strKind: "Event".</summary>
    public string Kind = "Event";
    /// <summary>+37F4 m_vec37F4.</summary>
    public List<QuestScriptEntry37F4> Entries37F4 { get; } = [];

    /// <summary>
    /// QuestScriptData_Reset (sub_870590): before a quest list pass, the quest list (ListB, its
    /// names too: LuaInsertQuest appends on every pass) and the members of the block a script sets
    /// go back to 0, in the original's order. 0.
    /// </summary>
    public int ResetQuestBlock()
    {
        QuestScriptBlock block = Block;
        ListB.Clear();
        block.Flags = 0;
        block.Job = 0;
        block.JobEqual = 0;
        Array.Clear(block.BA8);
        block.OtherStart = 0;
        block.StartMethod = 0;
        block.NpcHandlerCount = 0;
        Array.Clear(block.BF4, 0, 4);
        block.Country = 0;
        block.DisableQuest = 0;
        block.TimeLimit = 0;
        Array.Clear(block.Extended);
        block.DependencyCount = 0;
        Array.Clear(block.Dependencies);
        block.TimeKind = 0;
        block.RepeatMax = 0;
        Array.Clear(block.Monster880Count);
        Array.Clear(block.TalkCount);
        Array.Clear(block.Mission1F90);
        return 0;
    }

    /// <summary>
    /// EventScriptData_ResetListCounts (sub_9330D0): before an event list pass, the event list
    /// (ListA, its names too: LuaInsertEvent appends) is emptied and the quest list's count is 0.
    /// </summary>
    public QuestScriptData ResetListCounts()
    {
        ListA.Clear();
        ListB.Count = 0;
        return this;
    }
}
