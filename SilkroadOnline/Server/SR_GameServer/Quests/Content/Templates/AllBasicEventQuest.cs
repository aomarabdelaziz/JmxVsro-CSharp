using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Templates;

/// <summary>
/// QEV_ALL_BASIC_CLASS (QuestTemplates.h): the base of the potion merchant event quests
/// CQEV_ALL_BASIC_0 .. 12. SetupConfig is template Q014 / Q015 (QEV_ALL_BASIC_SETUP), slot 23
/// template Q002 (QEV_ALL_BASIC_ONEVENT05), slot 31 QEV_AllBasicTalkMenu (sub_87BE20).
/// </summary>
/// <remarks>
/// <para>
/// How to use: one sealed class per quest with its code name, level and event message text, e.g.
/// <code>
/// // QEV_ALL_BASIC_SETUP(CQEV_ALL_BASIC_12, "QEV_ALL_BASIC_12", 60),
/// // QEV_ALL_BASIC_ONEVENT05(CQEV_ALL_BASIC_12, "SN_TALK_QEV_ALL_BASIC_12_03")
/// public sealed class QEV_ALL_BASIC_12() : AllBasicEventQuest("QEV_ALL_BASIC_12", 60, "SN_TALK_QEV_ALL_BASIC_12_03");
/// </code>
/// (<see cref="Events.QEV_ALL_BASIC_12"/> is the ported example). CQEV_ALL_BASIC_0 has a slot 31 of its
/// own (vf31 0x878470): override <see cref="OnEvent11"/> there.
/// </para>
/// <para>The quest name of the macros is the code name.</para>
/// </remarks>
public abstract class AllBasicEventQuest : BasicQuest
{
    /// <summary>The quest's code name.</summary>
    /// <param name="codeName">The code name (also the Quest argument of the set-up macro).</param>
    /// <param name="nLevel">nLevel of QEV_ALL_BASIC_SETUP: the minimum level and the party level.</param>
    /// <param name="eventText">The Text of QEV_ALL_BASIC_ONEVENT05: the event message of the start.</param>
    protected AllBasicEventQuest(string codeName, int nLevel, string eventText) : base(codeName)
    {
        Level = nLevel;
        EventText = eventText;
    }

    /// <summary>nLevel of QEV_ALL_BASIC_SETUP (1 for CQEV_ALL_BASIC_0, 5 .. 60 for the others).</summary>
    public int Level { get; }

    /// <summary>Text of QEV_ALL_BASIC_ONEVENT05: the event message sent at the start.</summary>
    public string EventText { get; }

    /// <summary>The five potion merchants of the set-up (the NPC list's entries 1 .. 5).</summary>
    private static readonly string[] PotionNpcs = ["NPC_EU_POTION", "NPC_CA_POTION", "NPC_CH_POTION", "NPC_WC_POTION", "NPC_KT_POTION"];

    /// <summary>
    /// Q014 / Q015 (QEV_ALL_BASIC_SETUP; vf55 0x87BA60 / 0x87C070 ..): the achievement limit 1, the
    /// minimum level and PartyLevel <see cref="Level"/>, the five potion merchants (entry 0 "NONE"),
    /// one dialog mission (kind 6) at any of the listed merchants (the list in the binary's order,
    /// WC before CH; the single NPC NPC_EU_POTION; PayFlag 1; the first text SN_TALK_&lt;quest&gt;_01),
    /// the menu titles per merchant, the talk texts ("NONE"; fail _02, reward _01, deliver _03), then
    /// the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>
    /// The stores are in the binary's order. The condition and the NPC list are made by slot 17
    /// before SetupConfig; without them the set-up asserts and fails (0).
    /// </remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QEV_ALL_BASIC_SETUP: no set-up blocks " + CodeName);
            return 0;
        }
        AchievementLimit = 1;
        cond.PartyLevel = unchecked((uint)Level);
        cond.MinLevel = Level;
        npcList.Flags = 1;
        npcList.Count = 6;
        npcList.Npcs[0] = "NONE";
        for (int i = 0; i < PotionNpcs.Length; ++i)
            npcList.Npcs[1 + i] = PotionNpcs[i];
        foreach (string npc in PotionNpcs)
            MissionNpcs.Add(npc);
        RewardChoices = 1;
        QuestMission6 mission = new()
        {
            Server = game.Quests.Server,
            Dw11 = 1,
            UsesNpcList = 1,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_POTION",
            Contents = "SN_CON_" + CodeName,
            PayFlag = 1,
        };
        mission.NpcCodeNames[0] = "NPC_EU_POTION";
        mission.NpcCodeNames[1] = "NPC_CA_POTION";
        mission.NpcCodeNames[2] = "NPC_WC_POTION";
        mission.NpcCodeNames[3] = "NPC_CH_POTION";
        mission.NpcCodeNames[4] = "NPC_KT_POTION";
        mission.Talks[0] = "SN_TALK_" + CodeName + "_01";
        Missions.Add(mission);
        TalkMenuTitles[0] = "SN_NPC_KT_POTION_QS";
        TalkMenuTitles[5] = "SN_NPC_KT_POTION_QS";
        TalkProgress = "NONE";
        TalkAccept = "NONE";
        TalkNoReward = "NONE";
        TalkCannot = "NONE";
        TalkMenuTitles[1] = "SN_NPC_EU_POTION_QS";
        TalkMenuTitles[2] = "SN_NPC_CA_POTION_QS";
        TalkMenuTitles[3] = "SN_NPC_CH_POTION_QS";
        TalkMenuTitles[4] = "SN_NPC_WC_POTION_QS";
        TalkFail = "SN_TALK_" + CodeName + "_02";
        TalkReward = "SN_TALK_" + CodeName + "_01";
        ChatDeliver = "SN_TALK_" + CodeName + "_03";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Q002 (QEV_ALL_BASIC_ONEVENT05; CQEV_ALL_BASIC_0 .. 12::vf23): CBasicQuest's slot 23, then for
    /// kind 0 the player's quest data gets the reward key 1 and the mission mask 1, the quest is
    /// saved and the event message <see cref="EventText"/> is sent (its result returned); else the
    /// base slot's result, 0 without quest data. A quest that is not ready asserts, 0.
    /// </summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0)
        {
            Diagnostics.AssertFail("QEV_ALL_BASIC_ONEVENT05: not ready " + CodeName);
            return 0;
        }
        int nResult = base.OnEvent05(game, obj, nEvent, nKind, other);
        if (nKind != 0)
            return nResult;
        if (other is not PlayerCharacter pc || pc.Quests.Find(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        data.RewardKey = 1;
        data.MissionMask = 1;
        pc.Quests.SaveQuestNow(game, ID);
        return pc.SendQuestEventMessage(EventText) ? 1 : 0;
    }

    /// <summary>
    /// Slot 31 (sub_87BE20, QEV_ALL_BASIC_ONEVENT11; the player last): the talk menu item of the
    /// quest (<see cref="QuestTemplates.AllBasicTalkMenu"/>).
    /// </summary>
    public override int OnEvent11(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestTemplates.AllBasicTalkMenu(game, this, pc) : 0;
}
