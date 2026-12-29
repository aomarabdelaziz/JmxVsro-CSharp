using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// The shape of the extra-inventory quests CQSP_CH_EXINVENTORY_1, CQSP_WC_EXINVENTORY_2,
/// CQSP_KT_EXINVENTORY_3, CQSP_RM_EXINVENTORY_4, CQSP_EU_EXINVENTORY_1 and CQSP_CA_EXINVENTORY_2
/// (each a CBasicQuest with a vftable of its own, C139 / C141): their SetupConfig (vf55) is the same
/// code with other values: one gather mission (kind 1) of one monster at one NPC.
/// </summary>
/// <remarks>
/// The C++ has no shared shape: the six SetupConfig bodies are written out per class (diffed).
/// The stores of the binary differ only in their order inside the new mission, which has no effect.
/// </remarks>
public abstract class QspExInventoryQuest : BasicQuest
{
    /// <summary>The set-up values of one quest.</summary>
    /// <param name="codeName">The quest's code name (also the SN_CON_ / SN_TALK_ prefix).</param>
    /// <param name="preQuest">m_vecPreQuest's one entry, or null (the first quests have none).</param>
    /// <param name="anyPreQuests">m_vecAnyPreQuest (one of them achieved), or null.</param>
    /// <param name="nLevel">The minimum level and the party level.</param>
    /// <param name="byCountry">m_byCountry of the condition (flag 0x100).</param>
    /// <param name="npc">The NPC (the NPC list's one entry, m_vecNPC2, the mission's NPC; its talk menu title is SN_&lt;npc&gt;_QS).</param>
    /// <param name="fDropRatio">The drop ratio of the monster.</param>
    /// <param name="monster">The monster of the mission.</param>
    /// <param name="nItemNeed">The count of the quest item (ITEM_&lt;quest&gt;_01).</param>
    /// <param name="nRewardText">The number of the reward text (05; CQSP_KT_EXINVENTORY_3 06); the complete chat is the next one.</param>
    protected QspExInventoryQuest(string codeName, string? preQuest, string[]? anyPreQuests, int nLevel, byte byCountry,
                                  string npc, float fDropRatio, string monster, int nItemNeed, int nRewardText)
        : base(codeName)
    {
        PreQuest = preQuest;
        AnyPreQuestNames = anyPreQuests;
        Level = nLevel;
        Country = byCountry;
        Npc = npc;
        DropRatio = fDropRatio;
        Monster = monster;
        ItemNeed = nItemNeed;
        RewardText = nRewardText;
    }

    /// <summary>The pre-quest (m_vecPreQuest), or null.</summary>
    public string? PreQuest { get; }
    /// <summary>The any-pre-quests (m_vecAnyPreQuest), or null.</summary>
    public string[]? AnyPreQuestNames { get; }
    /// <summary>The minimum level and the party level.</summary>
    public int Level { get; }
    /// <summary>The country of the condition.</summary>
    public byte Country { get; }
    /// <summary>The NPC of the quest.</summary>
    public string Npc { get; }
    /// <summary>The drop ratio of the monster.</summary>
    public float DropRatio { get; }
    /// <summary>The monster.</summary>
    public string Monster { get; }
    /// <summary>The count of the quest item.</summary>
    public int ItemNeed { get; }
    /// <summary>The number of the reward text.</summary>
    public int RewardText { get; }

    /// <summary>
    /// vf55 (SetupConfig; C139 / C141): the quest lists flag (2), the achievement limit 1, the
    /// pre-quest(s), the minimum level and party level, the country (flag 0x100), the NPC (list,
    /// m_vecNPC2), one reward choice, the gather mission (the monster, its drop ratio, the item
    /// ITEM_&lt;quest&gt;_01 and its count at the NPC; contents SN_CON_&lt;quest&gt;), the talk menu
    /// title and the texts _01 .. _04, the reward text and the complete chat; then the reward
    /// (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QspExInventoryQuest::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        if (PreQuest != null)
            PreQuests.Add(PreQuest);
        if (AnyPreQuestNames != null)
        {
            foreach (string quest in AnyPreQuestNames)
                AnyPreQuests.Add(quest);
        }
        cond.Flags |= 1;
        cond.PartyLevel = unchecked((uint)Level);
        cond.MinLevel = Level;
        cond.Flags |= 0x100;
        cond.Country = Country;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = Npc;
        Npcs2.Add(Npc);
        RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            MonsterCount = 1,
            QuestID = ID,
            Index = 0,
            NpcCodeName = Npc,
            Contents = "SN_CON_" + CodeName,
            ItemNeed = ItemNeed,
            ItemCodeName = "ITEM_" + CodeName + "_01",
        };
        gather.DropRatios[0] = DropRatio;
        gather.Monsters[0] = Monster;
        Missions.Add(gather);
        TalkMenuTitle = "SN_" + Npc + "_QS";
        TalkProgress = "SN_TALK_" + CodeName + "_01";
        TalkAccept = "SN_TALK_" + CodeName + "_02";
        TalkNoReward = "SN_TALK_" + CodeName + "_03";
        TalkCannot = "SN_TALK_" + CodeName + "_04";
        TalkReward = $"SN_TALK_{CodeName}_{RewardText:D2}";
        ChatComplete = $"SN_TALK_{CodeName}_{RewardText + 1:D2}";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
