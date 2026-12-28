using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Quests.Engine;

namespace JmxVsro.GameServer.Quests.Basic;

/// <summary>
/// sQuestMissionHead (BasicQuest.h, 0x15 bytes, packed): the head of a quest's mission objects
/// (CBasicQuest::m_vecMission, built by BuildMissions sub_929660 or the quest's own SetupConfig).
/// The kind picks the mission handler (<see cref="MissionHandler"/>) at the same index.
/// </summary>
/// <remarks>
/// The members keep the offsets of the original in their documentation. The mission classes of
/// the kinds name only what their users read; the rest keeps its offset name.
/// </remarks>
public abstract class QuestMission
{
    /// <summary>The head of a mission of the kind: +04 0, +08 0, +11 1.</summary>
    protected QuestMission(int nKind)
    {
        Kind = nKind;
    }

    /// <summary>+00 m_dwQuest: the quest game server (the mission handlers call its slots 11 / 12 / 40); not set by the constructors.</summary>
    public QuestServer? Server;
    /// <summary>+04 m_dw04: the ID of the quest the mission belongs to.</summary>
    public uint QuestID;
    /// <summary>+08 m_by08: the mission's index (its bit in the mission mask).</summary>
    public byte Index;
    /// <summary>+09 m_dw09: the kind (<see cref="QuestMissionKind"/>).</summary>
    public int Kind;
    /// <summary>+0D m_dw0D: the contents string.</summary>
    public string? Contents;
    /// <summary>+11 m_dw11: 1; CheckComplete skips a mission whose value is not 1.</summary>
    public uint Dw11 = 1;
}

/// <summary>Kind 1 (0x25A bytes): gather an item from monsters.</summary>
public sealed class QuestMission1() : QuestMission(QuestMissionKind.GatherFromMonster)
{
    /// <summary>The most monsters of the mission.</summary>
    public const int MaxMonsters = 60;

    /// <summary>+015 m_dwNPCCodeName: the NPC the mission is paid at.</summary>
    public string? NpcCodeName;
    /// <summary>+019 m_nMonsterCount: 0.</summary>
    public int MonsterCount;
    /// <summary>+01D m_adwMonster: the monster code names.</summary>
    public readonly string?[] Monsters = new string?[MaxMonsters];
    /// <summary>+10D m_dw10D: 0.</summary>
    public uint Dw10D;
    /// <summary>+111 m_ab111: a BYTE per monster (the script's m_aanMonster880).</summary>
    public readonly byte[] B111 = new byte[MaxMonsters];
    /// <summary>+14D m_afDropRatio: the drop ratio per monster.</summary>
    public readonly float[] DropRatios = new float[MaxMonsters];
    /// <summary>+23D m_nItemNeed: the items needed.</summary>
    public int ItemNeed;
    /// <summary>+241 m_dwItemCodeName: the item gathered.</summary>
    public string? ItemCodeName;
    /// <summary>+245 m_dw245: 1.</summary>
    public uint Dw245 = 1;
    /// <summary>+249 m_bTakeAll: 1; the pay takes every item, not the extra ones.</summary>
    public uint TakeAll = 1;
    /// <summary>+24D m_byPayKind: 0; 1 gold / exp per extra item.</summary>
    public byte PayKind;
    /// <summary>+24E m_nGoldPerItem.</summary>
    public int GoldPerItem;
    /// <summary>+252 m_nExpPerItem.</summary>
    public int ExpPerItem;
    /// <summary>+256 m_nSPExpPerItem.</summary>
    public int SPExpPerItem;
}

/// <summary>Kind 2 (0x152 bytes): kill monsters.</summary>
public sealed class QuestMission2() : QuestMission(QuestMissionKind.KillMonster)
{
    /// <summary>The most monsters of the mission.</summary>
    public const int MaxMonsters = 60;

    /// <summary>+015 m_nMonsterCount: 0.</summary>
    public int MonsterCount;
    /// <summary>+019 m_adwMonster: the monster code names.</summary>
    public readonly string?[] Monsters = new string?[MaxMonsters];
    /// <summary>+109 m_dw109: 0 (the script's m_anMission1780).</summary>
    public uint Dw109;
    /// <summary>+10D m_ab10D: a BYTE per monster (the script's m_aanMonster880).</summary>
    public readonly byte[] B10D = new byte[MaxMonsters];
    /// <summary>+149 m_dw149 (the script's m_anMission17A0).</summary>
    public uint Dw149;
    /// <summary>+14D m_by14D: 0 (the script's m_anMission17C0).</summary>
    public byte By14D;
    /// <summary>+14E m_dw14E: 1 (the script's m_anMission1F90).</summary>
    public uint Dw14E = 1;
}

/// <summary>Kind 3 (0x121 bytes; ctor sub_872040): deliver items to an NPC (and get items).</summary>
public sealed class QuestMission3() : QuestMission(QuestMissionKind.DeliverItem)
{
    /// <summary>+015 m_dw15: the NPC code name.</summary>
    public string? NpcCodeName;
    /// <summary>+019 m_by19: 0, the deliver item count.</summary>
    public byte DeliverCount;
    /// <summary>+01A m_adw1A: 0, the count per deliver item.</summary>
    public readonly int[] DeliverItemCounts = new int[10];
    /// <summary>+042 m_adw42: the deliver item code names.</summary>
    public readonly string?[] DeliverItems = new string?[10];
    /// <summary>+06A m_by6A: 0, the second item count.</summary>
    public byte Deliver2Count;
    /// <summary>+06B m_adw6B: 0, the count per second item.</summary>
    public readonly int[] Deliver2ItemCounts = new int[10];
    /// <summary>+093 m_adw93[0 .. 9]: the second item code names.</summary>
    public readonly string?[] Deliver2Items = new string?[10];
    /// <summary>+0BB m_adw93[10]: the talk handler of the NPC (CBasicQuest::OnMissionTalk sets it).</summary>
    public QuestEventRegistration? NpcHandler;
    /// <summary>+0BF m_byBF: 0, the talk count.</summary>
    public byte TalkCount;
    /// <summary>+0C0 m_adwC0[0 .. 9]: the talk strings (the script's m_aapszTalk).</summary>
    public readonly string?[] Talks = new string?[10];
    /// <summary>+0E8 m_adwC0[10 .. 17]: the deliver talk strings (the script's m_aapszDeliverTalk).</summary>
    public readonly string?[] DeliverTalks = new string?[8];
    /// <summary>+108 m_adwC0[18] (the script's m_apszMission1CB4).</summary>
    public string? Text108;
    /// <summary>+10C m_dw10C: 1 (the script's m_anMission1CD4).</summary>
    public uint Dw10C = 1;
    /// <summary>+110 m_by110: 0; the pay flag of the talk (the reward window flow of slot 65).</summary>
    public byte PayFlag;
    /// <summary>+111 m_dw111: 1 (the script's m_anMission1CFC).</summary>
    public uint Dw111 = 1;
    /// <summary>+115 m_dw115: 0.</summary>
    public uint Dw115;
    /// <summary>+119 m_dw119: 0.</summary>
    public uint Dw119;
    /// <summary>+11D m_dw11D: 0.</summary>
    public uint Dw11D;

    /// <summary>
    /// m_adwC0[nIndex]: the talk strings as the original indexes them (0 .. 9 <see cref="Talks"/>,
    /// 10 .. 17 <see cref="DeliverTalks"/>, 18 <see cref="Text108"/>); null outside.
    /// </summary>
    public string? TalkAt(int nIndex) => nIndex switch
    {
        >= 0 and < 10 => Talks[nIndex],
        >= 10 and < 18 => DeliverTalks[nIndex - 10],
        18 => Text108,
        _ => null,
    };
}

/// <summary>Kind 4 (0x71 bytes; ctor sub_8720D0): gather items an NPC gives.</summary>
public class QuestMission4 : QuestMission
{
    /// <summary>A mission of kind 4.</summary>
    public QuestMission4() : base(QuestMissionKind.GatherFromNpc)
    {
    }

    /// <summary>The kind 4 members for a derived kind (kind 8).</summary>
    protected QuestMission4(int nKind) : base(nKind)
    {
    }

    /// <summary>+15 m_dw15: the NPC code name.</summary>
    public string? NpcCodeName;
    /// <summary>+19 m_adw19: 0.</summary>
    public readonly uint[] Dw19 = new uint[11];
    /// <summary>+45 m_adw45: the item code names.</summary>
    public readonly string?[] Items = new string?[10];
    /// <summary>+6D m_dw6D: 0.</summary>
    public uint Dw6D;
}

/// <summary>Kind 6 (0xA7 bytes; ctor sub_872110): talk to an NPC.</summary>
public sealed class QuestMission6() : QuestMission(QuestMissionKind.Dialog)
{
    /// <summary>+15 m_dw15: the NPC code name.</summary>
    public string? NpcCodeName;
    /// <summary>+19 m_dw19: the talk handler of the NPC (CBasicQuest::OnMissionTalk sets it).</summary>
    public QuestEventRegistration? NpcHandler;
    /// <summary>+1D m_by1D: 0, the talk count.</summary>
    public byte TalkCount;
    /// <summary>+1E m_adw1E: the talk strings.</summary>
    public readonly string?[] Talks = new string?[19];
    /// <summary>+6A m_by6A: 0; the pay flag of the talk.</summary>
    public byte PayFlag;
    /// <summary>+6B m_dw6B: 1.</summary>
    public uint Dw6B = 1;
    /// <summary>+6F m_adw6F[0 .. 2]: 0 (not read).</summary>
    public readonly uint[] Dw6F = new uint[3];
    /// <summary>+7B m_adw6F[3]: 0; set: the NPCs of <see cref="NpcCodeNames"/> take the talk instead of <see cref="NpcCodeName"/>.</summary>
    public uint UsesNpcList;
    /// <summary>+7F m_adw6F[4 .. 13]: the NPC code names of the talk (with <see cref="UsesNpcList"/>; the original keeps the string pointers in the DWORDs).</summary>
    public readonly string?[] NpcCodeNames = new string?[10];
}

/// <summary>Kind 8 (0x7E bytes; ctor sub_872170): catch a monster; kind 4's members and four more.</summary>
public sealed class QuestMission8 : QuestMission4
{
    /// <summary>A mission of kind 8.</summary>
    public QuestMission8() : base(QuestMissionKind.CatchMonster)
    {
    }

    /// <summary>+71 m_dw71: 1.</summary>
    public uint Dw71 = 1;
    /// <summary>+75 m_dw75: 1.</summary>
    public uint Dw75 = 1;
    /// <summary>+79 m_by79: 0; 1: the catch item <see cref="CatchItemCodeName"/> is used (checked, taken).</summary>
    public byte By79;
    /// <summary>+7A m_dw7A: 0, the code name of the catch item (the original keeps the string pointer in the DWORD).</summary>
    public string? CatchItemCodeName;
}

/// <summary>Kind 9 (0x1D bytes): another quest cleared often enough.</summary>
public sealed class QuestMission9() : QuestMission(QuestMissionKind.DifferentQuestClear)
{
    /// <summary>+15 m_dw15: 0, the clears needed (the script's m_anDifferentQuest).</summary>
    public uint Count;
    /// <summary>+19 m_pszQuestCodeName.</summary>
    public string? QuestCodeName;
}

/// <summary>Kind 10 (0x26 bytes): have an item (changed into).</summary>
public sealed class QuestMission10() : QuestMission(QuestMissionKind.ChangeItem)
{
    /// <summary>+15 m_dwItem2CodeName.</summary>
    public string? Item2CodeName;
    /// <summary>+19 m_dw19: 0, the count of <see cref="Item2CodeName"/>.</summary>
    public uint Item2Count;
    /// <summary>+1D m_dwItemCodeName.</summary>
    public string? ItemCodeName;
    /// <summary>+21 m_dw21: 1.</summary>
    public uint Dw21 = 1;
    /// <summary>+25 m_by25: 0.</summary>
    public byte By25;
}

/// <summary>Kind 11 (0x25 bytes): the time limit.</summary>
public sealed class QuestMission11() : QuestMission(QuestMissionKind.TimeCheck)
{
    /// <summary>+15 m_by15.</summary>
    public byte By15;
    /// <summary>+16 m_dwMinutes.</summary>
    public uint Minutes;
    /// <summary>+1A m_dw1A: 1.</summary>
    public uint Dw1A = 1;
    /// <summary>+1E m_ab1E.</summary>
    public readonly byte[] B1E = new byte[3];
    /// <summary>+21 m_dw21: 1; the contents carry the mission.</summary>
    public uint ShowContents = 1;
}

/// <summary>Kind 12 (0x3A bytes; ctor sub_91B9E0): kill players.</summary>
public sealed class QuestMission12() : QuestMission(QuestMissionKind.KillPlayer)
{
    /// <summary>+15 m_dw15 (the script's m_adwKillPlayerFlags).</summary>
    public uint Flags;
    /// <summary>+19 m_by19: the victim's minimum level.</summary>
    public byte MinLevel;
    /// <summary>+1A m_by1A: the victim's maximum level, 0 none.</summary>
    public byte MaxLevel;
    /// <summary>+1B m_by1B: 3; else the victim's country must be this.</summary>
    public byte Country = 3;
    /// <summary>+1C m_by1C: 3; else the victim's country must not be this.</summary>
    public byte NotCountry = 3;
    /// <summary>+1D m_byCount: the BYTEs used of <see cref="JobStates"/>.</summary>
    public byte JobStateCount;
    /// <summary>+1E m_ab1E: the job states (GetJobState) counted.</summary>
    public readonly byte[] JobStates = new byte[6];
    /// <summary>+24 m_by24: 2 any; else the victim's gender.</summary>
    public byte Gender = 2;
    /// <summary>+25 m_setWord: the regions counted.</summary>
    public SortedSet<ushort> Regions { get; } = [];
    /// <summary>+31 m_dw31: the kills needed.</summary>
    public uint KillsNeeded;
    /// <summary>+35 m_by35: the kill counter (0 .. 2) of the quest data.</summary>
    public byte KillCounter;
    /// <summary>+36 m_dw36: 1; the contents carry the mission.</summary>
    public uint ShowContents = 1;
}

/// <summary>Kind 13 (0x21 bytes): a talisman (collection book theme) collected.</summary>
public sealed class QuestMission13() : QuestMission(QuestMissionKind.Talisman)
{
    /// <summary>+15 m_dw15: 0 (the script's m_apszMissionNPC).</summary>
    public string? NpcCodeName;
    /// <summary>+19 m_pszThemeCodeName: the collection book theme.</summary>
    public string? ThemeCodeName;
    /// <summary>+1D m_dw1D: 0 (the script's m_anMission1CD4).</summary>
    public uint Dw1D;
}
