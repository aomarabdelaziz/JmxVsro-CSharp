using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Player;

/// <summary>
/// The quests of a player as their records hold them (the record part of CGObjPC_QuestManager,
/// GObjPC_QuestManager.cpp): the finished quests and the quests in progress, in load order.
/// </summary>
/// <remarks>
/// The quest scripts run in the Lua quest manager of Phase 8, which gives a quest in progress its
/// contents, time limit, NPC marks and counters. Until then each quest in progress is written with
/// its status only (mask 8), no time limit and the counters of the scripts 0, and the automatic
/// quests are not added (AddAutoQuests). The quest manager of Phase 8 replaces this class.
/// </remarks>
public sealed class PlayerQuests
{
    /// <summary>The statuses of a finished quest.</summary>
    public static bool IsFinished(byte byStatus) => byStatus is 4 or 5 or 6;

    private readonly List<InstanceQuest> _quests = [];

    /// <summary>m_listQuest: the quest records, in load order.</summary>
    public IReadOnlyList<InstanceQuest> Quests => _quests;

    /// <summary>CGObjPC_QuestManager::Init: the quest records (the list is emptied).</summary>
    public bool Load(List<InstanceQuest> rows)
    {
        _quests.AddRange(rows);
        rows.Clear();
        return true;
    }

    /// <summary>
    /// CGObjPC_QuestManager::CollectUpdateQueries (sub_56FDF0; 0x10 of the save): per quest, in the
    /// order of the quest IDs (the original's map), the UPDATE of its dirty group 2 when one was
    /// built. (StoreQuestData, the script data into the record, comes with the quest manager of
    /// Phase 8: the records hold all there is until then.)
    /// </summary>
    public void CollectUpdateQueries(List<string> queries)
    {
        foreach (InstanceQuest quest in _quests.OrderBy(static q => unchecked((uint)q.QuestID)))
        {
            quest.BuildUpdate(out string sql, 2);
            if (sql.Length != 0)
                queries.Add(sql);
        }
    }

    /// <summary>The record of the quest, null without one (FindQuestData's record).</summary>
    public InstanceQuest? Find(uint dwQuestID) => _quests.Find(q => unchecked((uint)q.QuestID) == dwQuestID);

    /// <summary>
    /// CGObjPC_QuestManager::WriteToStream (sub_570010): the count and IDs of the finished quests;
    /// the count of the quests in progress and for each its ID, the BYTE achievement count | max &lt;&lt; 4,
    /// the BYTE of the quest manager and its data (mask 8: the status).
    /// </summary>
    public void Write(ByteStream stream)
    {
        int nDonePos = stream.WritePos;
        stream.WriteWord(0);
        ushort wDone = 0;
        foreach (InstanceQuest quest in _quests)
        {
            if (!IsFinished(quest.Status))
                continue;
            ++wDone;
            stream.WriteDword(unchecked((uint)quest.QuestID));
        }
        BitConverter.TryWriteBytes(stream.Buffer.AsSpan(nDonePos, 2), wDone);

        int nActivePos = stream.WritePos;
        stream.WriteByte(0);
        byte byActive = 0;
        foreach (InstanceQuest quest in _quests)
        {
            if (IsFinished(quest.Status))
                continue;
            ++byActive;
            const byte byMask = 8;
            const byte byMax = 0;       // Sub580A90 / the composite item maximum (Phase 8)
            const byte byManager = 0;   // Sub580AB0 (Phase 8)
            byte byAchievement = unchecked((byte)quest.AchievementCount);
            stream.WriteDword(unchecked((uint)quest.QuestID))
                  .WriteByte(unchecked((byte)(byAchievement | (byMax << 4))))
                  .WriteByte(byManager);
            // sQuestManagerData::WriteToStream (sub_578470) with mask 8.
            stream.WriteByte(byMask).WriteByte(quest.Status);
        }
        stream.Buffer[nActivePos] = byActive;
    }
}
