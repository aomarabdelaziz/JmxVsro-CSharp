using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.Player;

// The quest updates the quest scripts make (CGObjPC slots 103, 111 .. 114) and the 0x30D5 messages.
public sealed partial class PlayerQuestManager
{
    /// <summary>MSG_QUEST_UPDATE: the quest data of a player's quest (kind 1 the start data, 2 an update, 3 done / failed, 4 abandoned).</summary>
    public const ushort MsgQuestUpdate = 0x30D5;

    /// <summary>
    /// SendQuestUpdate (inlined): 0x30D5 {kind, quest ID, the achievement limit &lt;&lt; 4 | the
    /// achievement count, the divide type, the parts of the mask}. False without a message.
    /// </summary>
    private bool SendQuestUpdate(Game game, QuestEntry entry, byte byKind, byte byMask)
    {
        if (_owner.AllocClientMsg(MsgQuestUpdate) is not { } msg)
            return false;
        byte byCounts = unchecked((byte)((game.Quests.GetAchievementLimit(entry.QuestID) << 4) | (byte)GetAchievementCount(entry.QuestID)));
        msg.WriteByte(byKind).WriteUInt32(entry.QuestID).WriteByte(byCounts).WriteByte(game.Quests.GetDivideType(entry.QuestID));
        entry.Write(msg, byMask);
        _owner.SendClientMsg(msg);
        return true;
    }

    /// <summary>SendQuestNotice (inlined): 0x30D5 {kind, quest ID} (3: done / failed, 4: abandoned).</summary>
    private void SendQuestNotice(QuestEntry entry, byte byKind)
    {
        if (_owner.AllocClientMsg(MsgQuestUpdate) is not { } msg)
            return;
        msg.WriteByte(byKind).WriteUInt32(entry.QuestID);
        _owner.SendClientMsg(msg);
    }

    /// <summary>
    /// sub_5703B0 (UpdateContentsString; CGObjPC slot 111): the contents line of the index (new or
    /// the one there) gets the text, the kind and the values, changed. Unless <paramref name="bNoSend"/>
    /// an active quest sends its update (mask 0x10, 0x50 with NPC marks). False without the quest;
    /// true with <paramref name="bNoSend"/> or for an inactive quest, else the send result.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="dwQuestID">The quest.</param>
    /// <param name="byIndex">The index of the line.</param>
    /// <param name="text">The text.</param>
    /// <param name="byValueCount">The count of the values the line writes.</param>
    /// <param name="dwValue0">The first value (+26).</param>
    /// <param name="dwValue1">The second value (+2A).</param>
    /// <param name="dwValue2">The third value (+2E).</param>
    /// <param name="byKind">The kind (+32).</param>
    /// <param name="bNoSend">No update is sent.</param>
    public bool UpdateContentsString(Game game, uint dwQuestID, byte byIndex, string text, byte byValueCount,
                                     uint dwValue0, uint dwValue1, uint dwValue2, byte byKind, bool bNoSend)
    {
        if (Find(dwQuestID) is not { } entry)
            return false;
        if (!entry.Contents.TryGetValue(byIndex, out QuestContents? contents))
        {
            contents = new QuestContents();
            entry.Contents.Add(byIndex, contents);
        }
        contents.Kind = byKind;
        contents.Text = text;
        contents.ValueCount = byValueCount;
        contents.Values[0] = dwValue0;
        contents.Values[1] = dwValue1;
        contents.Values[2] = dwValue2;
        contents.Changed = true;

        if (bNoSend || !IsActiveQuest(dwQuestID))
            return true;
        byte byMask = entry.NpcIDs.Count != 0 ? (byte)0x50 : (byte)0x10;
        return SendQuestUpdate(game, entry, 2, byMask);
    }

    /// <summary>
    /// sub_570650 (UpdateTimeLimit; CGObjPC slot 113): the time limit of an active quest (or with
    /// <paramref name="bNoSend"/>): -1 for none, else the month in bits 20 .. 25, the days (hours / 24)
    /// in bits 10 .. 14 and the hour (hours % 24) in bits 15 .. 19; without <paramref name="bNoSend"/>
    /// the update is sent (mask 4). False without the quest, the send result when sent, else true.
    /// </summary>
    public bool UpdateTimeLimit(Game game, uint dwQuestID, int nHours, uint dwMonth, bool bNoSend)
    {
        if (Find(dwQuestID) is not { } entry)
            return false;
        if (!IsActiveQuest(dwQuestID) && !bNoSend)
            return true;
        if (nHours == -1)
        {
            entry.TimeLimit = QuestEntry.NoTimeLimit;
        }
        else
        {
            int nDays = nHours / 24;
            uint dwHourBits = unchecked(((uint)nHours + 8u * (uint)nDays) << 15) & 0xF8000;
            entry.TimeLimit = dwHourBits | unchecked((uint)(((nDays & 0x1F) | (((int)dwMonth & 0x3F) << 10)) << 10));
        }
        if (bNoSend)
            return true;
        return SendQuestUpdate(game, entry, 2, 4);
    }

    /// <summary>
    /// sub_5707E0 (UpdateStartDataAll; CGObjPC slot 112): the start data of the quest (kind 1) with
    /// its full mask. False without the quest or a message.
    /// </summary>
    /// <remarks>The original reads the contents of the indexes 1 .. count through the map's operator[], which inserts an empty line for a missing index; the port walks the lines.</remarks>
    public bool UpdateStartDataAll(Game game, uint dwQuestID)
    {
        if (Find(dwQuestID) is not { } entry)
            return false;
        return SendQuestUpdate(game, entry, 1, entry.FullMask());
    }

    /// <summary>sub_570960 (UpdateNpcID; CGObjPC slot 114): a non-zero NPC ID joins the marks of an active quest. False without the quest.</summary>
    public bool UpdateNpcID(uint dwQuestID, uint dwNpcID)
    {
        if (Find(dwQuestID) is not { } entry)
            return false;
        if (IsActiveQuest(dwQuestID) && dwNpcID != 0)
            entry.NpcIDs.Add(dwNpcID);
        return true;
    }

    /// <summary>
    /// sub_5709C0 (UpdateQuestStatus; CGObjPC slot 103): a new status into the record (the same
    /// status: true). With <paramref name="bNotify"/>: 4 / 5 / 6 send {3, ID} (4 with
    /// <paramref name="bClearData"/> also clears the quest data) and drop the ID from the accepted and
    /// completed IDs; 1 / 8 move the ID; then the update is sent (mask 8, 0x48 for 8 with NPC marks).
    /// Without it: 6 sends {4, ID}, clears the quest data and drops the ID; 1 / 8 move it.
    /// </summary>
    /// <remarks>A quest the player does not have asserts (false); the original goes on through NULL.</remarks>
    public bool UpdateQuestStatus(Game game, uint dwQuestID, byte byStatus, bool bNotify, bool bClearData)
    {
        if (Find(dwQuestID) is not { } entry)
        {
            Diagnostics.AssertFail("CGObjPC_QuestManager::UpdateQuestStatus: no quest " + dwQuestID);
            return false;
        }
        if (byStatus == entry.Record.Status)
            return true;
        entry.Record.Status = byStatus;

        bool bClear;
        if (bNotify)
        {
            switch (byStatus)
            {
                case 5:
                case 4:
                case 6:
                    SendQuestNotice(entry, 3);
                    bClear = byStatus == 4 && bClearData;
                    Drop(entry, bClear);
                    return true;
                case 1:
                    AddAcceptedQuestID(game, dwQuestID);
                    break;
                case 8:
                    RemoveAcceptedQuestID(dwQuestID);
                    AddCompletedQuestID(dwQuestID);
                    break;
            }
            byte byMask = entry.NpcIDs.Count != 0 && byStatus == 8 ? (byte)0x48 : (byte)8;
            return SendQuestUpdate(game, entry, 2, byMask);
        }

        switch (byStatus)
        {
            case 6:
                SendQuestNotice(entry, 4);
                Drop(entry, true);
                return true;
            case 1:
                AddAcceptedQuestID(game, dwQuestID);
                return true;
            case 8:
                RemoveAcceptedQuestID(dwQuestID);
                AddCompletedQuestID(dwQuestID);
                return true;
            default:
                return true;
        }
    }

    // The end of UpdateQuestStatus for a quest that is over: the quest data cleared when asked, the ID out of both lists.
    private void Drop(QuestEntry entry, bool bClearData)
    {
        if (bClearData)
        {
            entry.Record.QuestData1 = 0;
            entry.Record.QuestData2 = 0;
            entry.QuestData1 = 0;
            entry.QuestData2 = 0;
        }
        RemoveAcceptedQuestID(entry.QuestID);
        RemoveCompletedQuestID(entry.QuestID);
    }
}
