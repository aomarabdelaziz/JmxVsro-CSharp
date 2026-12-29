using System.Buffers.Binary;

namespace JmxVsro.GameServer.Quests.Basic;

/// <summary>
/// sQuestCondition (BasicQuest.h, 0x48 bytes at CBasicQuest +0x308, packed; ctor sub_91B950): the
/// start conditions of a quest. The script sets them (LuaSetStartCodition, BuildMissions).
/// </summary>
public sealed class QuestCondition
{
    /// <summary>Flag 0x1: the minimum level.</summary>
    public const uint FlagMinLevel = 0x1;
    /// <summary>Flag 0x2: the quest lists (pre-quests, finished / running / not achieved quests).</summary>
    public const uint FlagQuestLists = 0x2;
    /// <summary>Flag 0x4: the item lists.</summary>
    public const uint FlagItems = 0x4;
    /// <summary>Flag 0x8: <see cref="TimeLimit"/> is needed.</summary>
    public const uint FlagTimeLimit = 0x8;
    /// <summary>Flag 0x100: the country.</summary>
    public const uint FlagCountry = 0x100;
    /// <summary>Flag 0x200: the gender.</summary>
    public const uint FlagGender = 0x200;
    /// <summary>Flag 0x1000: the job.</summary>
    public const uint FlagJob = 0x1000;
    /// <summary>Flag 0x20000: day or night (<see cref="TimeKind"/>).</summary>
    public const uint FlagDayOrNight = 0x20000;
    /// <summary>Flag 0x100000: a real-time quest (the local time, a daily count).</summary>
    public const uint FlagRealTime = 0x100000;

    /// <summary>+00 m_dwFlags: the Flag* constants.</summary>
    public uint Flags;
    /// <summary>+04 m_nMinLevel.</summary>
    public int MinLevel;
    /// <summary>+08 m_nTimeKind: 1 only at night (20 .. 3 h), 2 only by day.</summary>
    public int TimeKind;
    /// <summary>+0C m_nRepeatMax: the starts per timer period (timer 5 s).</summary>
    public int RepeatMax;
    /// <summary>+10 m_nRepeatLeft.</summary>
    public int RepeatLeft;
    /// <summary>+14 m_nLastHour: the hour slot 21 saw last.</summary>
    public int LastHour;
    /// <summary>+18 m_nTimeLimit: seconds (event 14 counts down).</summary>
    public int TimeLimit;
    /// <summary>+1C m_byTimerKind: 1 / 4 event 14, 2 event 24.</summary>
    public byte TimerKind;
    /// <summary>+1D m_by1D: 1, the accept text 318 when counted.</summary>
    public byte AcceptTextCounted;
    /// <summary>+1E m_byGender.</summary>
    public byte Gender;
    /// <summary>+1F m_byCountAchievement: 1, the drop counts an achievement.</summary>
    public byte CountAchievement;
    /// <summary>+20 m_byJob.</summary>
    public byte Job;
    /// <summary>+21 m_bJobEqual: 1 the job must be <see cref="Job"/>, 0 must not.</summary>
    public byte JobEqual;
    /// <summary>+22 m_byResetBlock: 1, event 5 resets the quest block.</summary>
    public byte ResetBlock;
    /// <summary>+23 m_dwPartyLevel: the level a party member needs (slot 70).</summary>
    public uint PartyLevel;
    /// <summary>+27 m_byCountry: 3 every country.</summary>
    public byte Country = 3;
    /// <summary>+28 m_vecAllItem: every item is needed (flag 0x4).</summary>
    public List<string> AllItems { get; } = [];
    /// <summary>+38 m_vecAnyItem: one of the items is needed (flag 0x4).</summary>
    public List<string> AnyItems { get; } = [];
}

/// <summary>sQuestNPCList (BasicQuest.h, 0x28 bytes at CBasicQuest +0x310 and +0x3BC): the NPCs of a quest.</summary>
public sealed class QuestNpcList
{
    /// <summary>The most NPCs of a list.</summary>
    public const int MaxNpcs = 8;

    /// <summary>+00 m_dwFlags: bit 0, the NPCs are set up (slots 70 / 72 / 74).</summary>
    public uint Flags;
    /// <summary>+04 m_nCount: at most <see cref="MaxNpcs"/>.</summary>
    public int Count;
    /// <summary>+08 m_apszNPC: the code names.</summary>
    public readonly string?[] Npcs = new string?[MaxNpcs];
}

/// <summary>sQuestCatchMonster (BasicQuest.h, 0x0A bytes at CBasicQuest +0x568; set by slot 91): the catch-monster target of a quest.</summary>
public sealed class QuestCatchMonster
{
    /// <summary>+00 m_dwRefObjID.</summary>
    public uint RefObjID;
    /// <summary>+04 m_dwAI: Quest::CGameServer::GetAIOfCodeName.</summary>
    public uint AI;
    /// <summary>+08 m_byLevel: the Lvl of the monster's object row.</summary>
    public byte Level;
    /// <summary>+09 m_byArg: slot 91's second argument.</summary>
    public byte Arg;
}

/// <summary>
/// sBasicQuestData (BasicQuest.h): the view the CBasicQuest slots take of a player's 16 bytes of
/// quest data (<see cref="Objects.Player.QuestEntry.Data"/>, IGObj::GetQuestData). The WORDs are
/// little-endian, as in the record.
/// </summary>
public readonly ref struct BasicQuestData
{
    private readonly Span<byte> _data;

    /// <summary>The view of the quest data (16 bytes).</summary>
    public BasicQuestData(Span<byte> data)
    {
        if (data.Length < 16)
            throw new ArgumentException("The quest data has 16 bytes.", nameof(data));
        _data = data;
    }

    /// <summary>+0 m_bStarted: 1 once the quest started for the player.</summary>
    public byte Started { get => _data[0]; set => _data[0] = value; }
    /// <summary>+1 m_byPayStep: 1 the missions are done; 2 .. 8 the reward steps of slot 67; 8 paid.</summary>
    public byte PayStep { get => _data[1]; set => _data[1] = value; }
    /// <summary>+2 m_byMissionMask: a bit per mission (the mission's index).</summary>
    public byte MissionMask { get => _data[2]; set => _data[2] = value; }
    /// <summary>+3 m_byRewardKey: the key of the reward (a bit per choice).</summary>
    public byte RewardKey { get => _data[3]; set => _data[3] = value; }
    /// <summary>+4 m_byRemainTime: the seconds left of the time limit.</summary>
    public byte RemainTime { get => _data[4]; set => _data[4] = value; }
    /// <summary>+5 m_by05: the monster index of the last gathered item.</summary>
    public byte By05 { get => _data[5]; set => _data[5] = value; }
    /// <summary>+6 m_w06: kill counter 0 of the kill missions.</summary>
    public ushort W06 { get => Word(6); set => SetWord(6, value); }
    /// <summary>+8 m_by08: 1 -> 2 when the quest is completed (slot 69).</summary>
    public byte By08 { get => _data[8]; set => _data[8] = value; }
    /// <summary>+9 m_by09.</summary>
    public byte By09 { get => _data[9]; set => _data[9] = value; }
    /// <summary>+A m_w0A: 1, the dialog item was picked up (CQTUTORIAL2_CH_3); kill counter 1 of the kill missions.</summary>
    public ushort W0A { get => Word(10); set => SetWord(10, value); }
    /// <summary>+C m_w0C: cleared by the drop slots of template Q012; kill counter 2 of the kill missions.</summary>
    public ushort W0C { get => Word(12); set => SetWord(12, value); }

    /// <summary>The kill counter 0 .. 2 of the kill missions (+6, +A, +C).</summary>
    public ushort GetKillCount(int nCounter) => nCounter switch
    {
        0 => W06,
        1 => W0A,
        _ => W0C,
    };

    /// <summary>Sets the kill counter 0 .. 2.</summary>
    public void SetKillCount(int nCounter, ushort wValue)
    {
        switch (nCounter)
        {
            case 0: W06 = wValue; break;
            case 1: W0A = wValue; break;
            default: W0C = wValue; break;
        }
    }

    private ushort Word(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(_data[offset..]);

    private void SetWord(int offset, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(_data[offset..], value);
}

/// <summary>
/// sBasicQuestHandlers (BasicQuest.h): the slots of a player's volatile quest data
/// (<see cref="Objects.Player.QuestEntry.Volatile"/>, IGObj::GetVolatileQuestData) the quest keeps
/// its player event registrations in (RegisterEventHandler(1, quest ID, event)), one per event.
/// </summary>
public static class BasicQuestHandlerSlot
{
    /// <summary>+00 event 4.</summary>
    public const int Event04 = 0;
    /// <summary>+04 event 9.</summary>
    public const int Event09 = 1;
    /// <summary>+08 event 14, or event 24 (<see cref="QuestCondition.TimerKind"/> 2).</summary>
    public const int Event14 = 2;
    /// <summary>+0C event 15.</summary>
    public const int Event15 = 3;
    /// <summary>+10 event 21.</summary>
    public const int Event21 = 4;
    /// <summary>+14 event 17.</summary>
    public const int Event17 = 5;
    /// <summary>+18 m_dw18.</summary>
    public const int Slot18 = 6;
    /// <summary>+1C event 25.</summary>
    public const int Event25 = 7;
    /// <summary>+20 event 26.</summary>
    public const int Event26 = 8;
    /// <summary>+24 event 27.</summary>
    public const int Event27 = 9;
    /// <summary>+28 m_dw28.</summary>
    public const int Slot28 = 10;
    /// <summary>+2C event 29.</summary>
    public const int Event29 = 11;
    /// <summary>+30 event 30.</summary>
    public const int Event30 = 12;
    /// <summary>+34 event 32.</summary>
    public const int Event32 = 13;
    /// <summary>+38 event 33.</summary>
    public const int Event33 = 14;
    /// <summary>+3C event 59.</summary>
    public const int Event59 = 15;
    /// <summary>+40 event 38 (the CQTUTORIAL2_CH_1 / EU_1 quests).</summary>
    public const int Event38 = 16;
    /// <summary>+44 event 39 (CQTUTORIAL2_CH_2 / EU_2: the potion used).</summary>
    public const int Event39 = 17;
    /// <summary>+48 event 40 (CQTUTORIAL2_CH_6 / EU_6: the armour worn).</summary>
    public const int Event40 = 18;
    /// <summary>+4C event 12 (the CQTUTORIAL2_* quests).</summary>
    public const int Event12 = 19;
    /// <summary>+50 event 53.</summary>
    public const int Event53 = 20;
    /// <summary>+54 m_dw54.</summary>
    public const int Slot54 = 21;
    /// <summary>+58 event 61.</summary>
    public const int Event61 = 22;
}

/// <summary>The mission kinds of the quest missions (sQuestMissionHead::m_dw09; the kind picks the mission handler).</summary>
public static class QuestMissionKind
{
    /// <summary>Gather an item from monsters (<see cref="QuestMission1"/>).</summary>
    public const int GatherFromMonster = 1;
    /// <summary>Kill monsters (<see cref="QuestMission2"/>).</summary>
    public const int KillMonster = 2;
    /// <summary>Deliver items to an NPC (<see cref="QuestMission3"/>).</summary>
    public const int DeliverItem = 3;
    /// <summary>Gather items an NPC gives (<see cref="QuestMission4"/>).</summary>
    public const int GatherFromNpc = 4;
    /// <summary>Kind 5 (no handler).</summary>
    public const int Kind5 = 5;
    /// <summary>Talk to an NPC (<see cref="QuestMission6"/>).</summary>
    public const int Dialog = 6;
    /// <summary>Catch a monster (<see cref="QuestMission8"/>).</summary>
    public const int CatchMonster = 8;
    /// <summary>Another quest cleared (<see cref="QuestMission9"/>).</summary>
    public const int DifferentQuestClear = 9;
    /// <summary>Have an item (changed into; <see cref="QuestMission10"/>).</summary>
    public const int ChangeItem = 10;
    /// <summary>The time limit (<see cref="QuestMission11"/>).</summary>
    public const int TimeCheck = 11;
    /// <summary>Kill players (<see cref="QuestMission12"/>).</summary>
    public const int KillPlayer = 12;
    /// <summary>A talisman collection (<see cref="QuestMission13"/>).</summary>
    public const int Talisman = 13;
}

/// <summary>The script functions of a quest (CBasicQuest::m_apszScriptFunc, LuaInsertQuestFunctionStringList).</summary>
public static class QuestScriptFunction
{
    /// <summary>CONVERSATION_SINGLE: event 1 (count above 0).</summary>
    public const int Talk = 0;
    /// <summary>ABORTQUEST: slot 63, event 26 (count above 1).</summary>
    public const int Drop = 1;
    /// <summary>ENDQUEST: slot 62 (count above 1).</summary>
    public const int Close = 2;
    /// <summary>RESTARTQUEST: slot 58 (count above 1).</summary>
    public const int Resume = 3;
    /// <summary>STARTQUEST: slot 61 (count above 1), event 14 (count above 3).</summary>
    public const int Start = 4;
    /// <summary>UNIQUE_DEAD: event 54 (count above 1).</summary>
    public const int Event54 = 5;
}
