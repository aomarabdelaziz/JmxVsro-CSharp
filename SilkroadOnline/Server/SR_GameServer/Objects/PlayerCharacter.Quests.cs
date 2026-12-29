using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Objects.TimedJobs;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// The quest slots of a player the game itself calls (GObjPC.cpp): the event guide data of the
/// QEVENT_GUIDE quest, the quest services of the composite items (slots 177 .. 180) and the share
/// kind of a quest (slot 423). The quest manager is <see cref="Quests"/>.
/// </summary>
public sealed partial class PlayerCharacter
{
    /// <summary>The code name of the event guide quest (the F1 guide's bits in its QuestData1).</summary>
    public const string EventGuideQuest = "QEVENT_GUIDE";
    /// <summary>MSG_EVENT_GUIDE_DATA: the 8 bytes of the event guide quest's data.</summary>
    public const ushort MsgEventGuideData = 0x30EB;

    /// <summary>
    /// The QEVENT_GUIDE value of PrepareEnterWorld (sub_4E3BB0): QuestData1 of the player's quest of
    /// that code name, 0 without it; a quest manager that does not know the code name asserts.
    /// </summary>
    public long GetEventGuideData(Game game)
    {
        if (game.Quests.FindQuestByCodeName(EventGuideQuest) is not { } refQuest)
        {
            Diagnostics.AssertFail("CGObjPC::PrepareEnterWorld: no QEVENT_GUIDE");
            return 0;
        }
        return Quests.Find(unchecked((uint)refQuest.ID))?.QuestData1 ?? 0;
    }

    /// <summary>
    /// CGObjPC::RefreshEventGuideData (slot 155, 0x4EF030): 0x30EB with the 8 bytes of QuestData1 of
    /// the QEVENT_GUIDE quest.
    /// </summary>
    /// <remarks>The original reads through NULL when the player has not got the quest; nothing is sent here.</remarks>
    public void RefreshEventGuideData(Game game)
    {
        if (game.Quests.FindQuestByCodeName(EventGuideQuest) is not { } refQuest)
        {
            Diagnostics.AssertFail("CGObjPC::RefreshEventGuideData: no QEVENT_GUIDE");
            return;
        }
        if (Quests.Find(unchecked((uint)refQuest.ID)) is not { } entry)
            return;
        if (AllocClientMsg(MsgEventGuideData) is not { } msg)
            return;
        msg.WriteUInt64(unchecked((ulong)entry.QuestData1));
        SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjPC::OnEventGuideReq (sub_516870; 0x70EA): the bits of the QWORD go into QuestData1 of the
    /// QEVENT_GUIDE quest (stored in the record at once) and 0xB0EA {1, the bits} answers; without the
    /// quest {2, 0x5C01}.
    /// </summary>
    public void OnEventGuideRequest(Game game, ulong qwBits)
    {
        if (AllocClientMsg(0xB0EA) is not { } ack)
            return;
        QuestEntry? entry = game.Quests.FindQuestByCodeName(EventGuideQuest) is { } refQuest
            ? Quests.Find(unchecked((uint)refQuest.ID))
            : null;
        if (entry != null)
        {
            entry.QuestData1 |= unchecked((long)qwBits);
            entry.StoreQuestData();
            ack.WriteByte(1).WriteUInt64(qwBits);
        }
        else
        {
            ack.WriteByte(2).WriteUInt16(0x5C01);
        }
        SendClientMsg(ack);
    }

    // The 'UQL1' composite item work of the quest, null without one (FindCompositeItemJob + ServiceEntry_GetTimedJob).
    private UsedQuestLimit? FindQuestLimit(uint dwQuestID) =>
        TimedJobMgr.FindCompositeItemJob(CompositeItemKeeper.WorkUsedQuestLimit, unchecked((int)dwQuestID)) is CompositeItemKeeper { Work: UsedQuestLimit work }
            ? work
            : null;

    /// <summary>CGObjPC::IsQuestByCompositeItem (slot 177, 0x4F0F30): the player has the composite item quest service of the quest.</summary>
    public bool IsQuestByCompositeItem(uint dwQuestID) =>
        TimedJobMgr.FindCompositeItemJob(CompositeItemKeeper.WorkUsedQuestLimit, unchecked((int)dwQuestID)) != null;

    /// <summary>
    /// CGObjPC::UseQuestByCompositeItem (slot 178, 0x4F0F70): one use of the quest service while it
    /// has uses left (the work's use, CUsedQuestLimit::vf07, always allows it). True when used.
    /// </summary>
    public bool UseQuestByCompositeItem(uint dwQuestID)
    {
        if (FindQuestLimit(dwQuestID) is not { } work || unchecked((byte)work.GetRemainCount()) == 0)
            return false;
        work.UseOnce();
        return true;
    }

    /// <summary>CGObjPC::GetRemainCountOfQuestByCompositeItem (slot 179, 0x4F0FD0): the uses left, 0 without the service.</summary>
    public byte GetRemainCountOfQuestByCompositeItem(uint dwQuestID) =>
        FindQuestLimit(dwQuestID) is { } work ? unchecked((byte)work.GetRemainCount()) : (byte)0;

    /// <summary>CGObjPC::GetMaxCountOfQuestByCompositeItem (slot 180, 0x4F1000): the uses the service started with, 0 without it.</summary>
    public byte GetMaxCountOfQuestByCompositeItem(uint dwQuestID) =>
        FindQuestLimit(dwQuestID) is { } work ? unchecked((byte)work.GetMaxCount()) : (byte)0;

    /// <summary>
    /// CGObjPC_QuestManager::GetAchievementCountByName (sub_571450): the achievement count of the
    /// player's quest of the code name (<see cref="PlayerQuestManager.GetAchievementCountByName"/>).
    /// </summary>
    public ushort GetAchievementCountByName(Game game, string codeName) => Quests.GetAchievementCountByName(game, codeName);

    /// <summary>
    /// CGObjPC::HasExInventoryQuest (sub_4E13B0): true when one of the six inventory quests (their
    /// IDs by code name in the reference data, 0 when unknown) has status 8 or a nonzero achievement
    /// count.
    /// </summary>
    public bool HasExInventoryQuest(ServerCommon.Reference.ReferenceData refData)
    {
        foreach (string codeName in ExInventoryQuests)
        {
            uint dwQuestID = FindQuestID(refData, codeName);
            if (Quests.GetQuestStatus(dwQuestID) == 8)
                return true;
            if (Quests.GetAchievementCount(dwQuestID) != 0)
                return true;
        }
        return false;
    }

    /// <summary>CReferenceData::FindQuestID (0x4F9380): the ID of the first quest (in ID order) of the code name, 0 without one.</summary>
    public static uint FindQuestID(ServerCommon.Reference.ReferenceData refData, string codeName)
    {
        uint dwFound = 0;
        foreach ((uint dwID, ServerCommon.Reference.RefQuest quest) in refData.Quests)
        {
            if (quest.CodeName == codeName && (dwFound == 0 || dwID < dwFound))
                dwFound = unchecked((uint)quest.ID);
        }
        return dwFound;
    }

    /// <summary>CGObjPC::vf423 (0x4ED100): the share kind of a quest for the party (the quest's divide type, sub_580AB0).</summary>
    public byte GetQuestShareKind(Game game, uint dwQuestID) => game.Quests.GetDivideType(dwQuestID);
}
