using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;

namespace JmxVsro.GameServer.Objects;

// The IGObj / IGObjPC slots the quest code calls on a player (GObj.h slots 82 .. 210; their CGObjPC
// bodies in GObjPC.cpp 0x4EC8C0 .. 0x4F2AF0). Most are thin wrappers of the player's quest manager
// (Quests, PlayerQuestManager) and of the player's members; the quest code calls them by these names.
//
// Index: slot -> C# member (* = in this file or PlayerCharacter.QuestSlots.Items.cs; others exist
// elsewhere and are listed so the quest code finds them).
//    82 SetEventResult                  GameObject.SetEventResult (GameObject.QuestSlots.cs)
//    83 RaiseEventSingle                GameObject.RaiseEventSingle
//    84 ShowMenu                        ShowMenu (PlayerCharacter.TalkMenu.cs)
//    85 TerminateMenu                   * TerminateMenu
//    86 GetMenuContext                  Menu (PlayerCharacter.Npc.cs)
//    89 AddAvailableInteraction         NpcObject.AddAvailableInteraction
//    90 CompareGold                     * CompareGold
//    91 OffsetGold                      OffsetGold (PlayerCharacter.Trade.cs); * QuestOffsetGold
//    92 OffsetExpPoint                  OffsetExpPoint (PlayerCharacter.Experience.cs)
//    93 OffsetSkillPoint                OffsetSkillPoint (PlayerCharacter.Experience.cs)
//    94 GetGuildName                    Guild?.Name
//    97 GetQuestData                    * GetQuestData (the entry; BasicQuestData over entry.Data)
//    98 PrepareQuestData                * PrepareQuestData
//    99 PrepareClosedQuestData          * PrepareClosedQuestData
//   100 SaveClearQuestNow               * SaveClearQuestNow
//   101 GetQuestStatus                  * GetQuestStatus
//   102 GetQuestStatusByName            * GetQuestStatusByName
//   103 UpdateQuestStatus               * UpdateQuestStatus
//   104 SaveQuestNow                    * SaveQuestNow
//   105 GetQuestAchievementCount        * GetQuestAchievementCount
//   106 GetQuestEndDate                 * GetQuestEndDate
//   107 GetQuestAchievementCountByName  GetAchievementCountByName (PlayerCharacter.Quests.cs)
//   108 AddQuestAchievementCount        * AddQuestAchievementCount
//   109 SetQuestAchievementCount        * SetQuestAchievementCount
//   110 GetRecvQuestCount               * GetRecvQuestCount
//   111 UpdateQuestContentsString       * UpdateQuestContentsString
//   112 UpdateQuestStartDataAll         * UpdateQuestStartDataAll
//   113 UpdateQuestTimeLimit            * UpdateQuestTimeLimit
//   114 UpdateQuestNpcID               * UpdateQuestNpcID
//   115 SendQuestEventMessage           * SendQuestEventMessage
//   116 SendQuestNpcChat                * SendQuestNpcChat
//   117 SendQuestStartTimeBar           * SendQuestStartTimeBar
//   118 SendQuestCatchMobResult         * SendQuestCatchMobResult
//   119 IsCatchMob                      * IsCatchMob
//   120 DeleteMobForCatchQuest          * DeleteMobForCatchQuest
//   121 SpawnCatchCOSForCatchQuest      * SpawnCatchCosForCatchQuest
//   122 SearchHaveCatchMob              * SearchHaveCatchMob
//   123 DeleteCatchCOS                  * DeleteCatchCos
//   124 SetLifeState                    SetLifeState (CharacterObject)
//   125 SetChangeObjActiveState         CharacterObject.SetChangeObjActiveState (GameObject.QuestSlots.cs)
//   126 SetInsDungeonInfo               * SetInsDungeonInfo
//   127 GetInsDungeonInfo               * GetInsDungeonInfo
//   128 SetEventResultInfo              * SetEventResultInfo
//   129 GetEventResultInfo              * GetEventResultInfo
//   130 Zoe                             CharacterObject.Zoe (GameObject.QuestSlots.cs)
//   131 GetVolatileQuestData            * GetVolatileQuestData
//   132 GetVolatileEventData            * GetVolatileEventData
//   133 RegisterSpot_Object             * RegisterSpotObject
//   134 RegisterSpot_Position           * RegisterSpotPosition
//   135 UnregisterSpot                  * UnregisterSpot
//   136 UnregisterSpotByQuest           * UnregisterSpotByQuest
//   137 InquireSameItem                 * InquireSameItem (QuestSlots.Items.cs)
//   138 FindEmptySlotNum                FindEmptySlotNum (PlayerCharacter.AddItem.cs)
//   139 AddItem_EXT                     AddItemExt (PlayerCharacter.AddItem.cs)
//   140 DelItem_EXT                     InventoryOps.DelItemExt; * DelItemExt
//   141 MutateItemAt                    MutateItemAt (PlayerCharacter.ItemUse.cs)
//   142 CompareMyAndGuildMaster         * CompareMyAndGuildMaster
//   143 QB_ForceBlockOperation          * ForceBlockOperation
//   144 QB_ReleaseBlockedJob            * ReleaseBlockedJob
//   145 QB_IsBlocked                    IsQuestBlocked (PlayerCharacter.Trade.cs)
//   146 GetCurArmorType                 * GetCurArmorType (QuestSlots.Items.cs)
//   147 GetGender                       CharacterObject.GetGender (GameObject.QuestSlots.cs)
//   149 ForceDropItem                   CharacterObject.ForceDropItem (CharacterObject.ForceDrop.cs)
//   150 GetWorldLayerData               GameObject.GetWorldLayerData (GameObject.QuestSlots.cs)
//   151 SetWorldLayerData               GameObject.SetWorldLayerData
//   152 GetInstanceWorldUsers           GameObject.GetInstanceWorldUsers
//   153 SaveCurPosAsLastTelPosition     SaveCurPosAsLastTelPosition (PlayerCharacter.Teleport.cs)
//   154 GetEquipedWeaponType            * GetEquipedWeaponType (QuestSlots.Items.cs)
//   155 RefreshEventGuideData           RefreshEventGuideData (PlayerCharacter.Quests.cs)
//   157 BackupData                      Game.BackupPlayer
//   158 AllocMsgForPeer                 AllocClientMsg (PlayerObject)
//   159 SendMsgToPeer                   SendClientMsg (PlayerObject)
//   160 SetTalkMenuTitle                NpcNpcObject.SetTalkMenuTitle
//   161 RegisterTalkMenuItem            NpcNpcObject.RegisterTalkMenuItem
//   162 IsFirstTalkMenuEnable           IsFirstTalkMenuEnable (PlayerCharacter.TalkMenu.cs)
//   163 ShowFirstTalkMenu               ShowFirstTalkMenu
//   164 EnableTalkMenuItem              EnableTalkMenuItem
//   165 ResetQuestBlock                 Quests.ResetQuestBlock
//   166 RegisterNPCInteractionBlock     Quests.RegisterNpcInteractionBlock
//   167 UnregisterNPCInteractionBlock   Quests.UnregisterNpcInteractionBlock
//   168 IsInteractionAble               Quests.IsInteractionAble
//   171 SetCharacterState               SetCharacterState (PlayerCharacter.cs)
//   173 ExpandInventory                 ExpandInventory (PlayerCharacter.ExpandInventory.cs)
//   174 ExpandInventory2                ExpandInventory2
//   175 IsUsingBunusTimeOfGoldTimeItem  * IsUsingBonusTimeOfGoldTimeItem
//   176 IsPremiumItemPlayState          * IsPremiumItemPlayState
//   177 .. 180 (composite items)        PlayerCharacter.Quests.cs
//   181 GetEventHandlers                GameObject.EventHandlers
//   182 GetWorldLayerEventHandlers      GameObject.WorldLayerEventHandlers
//   183 LeaveWorldReq                   * LeaveWorldReq
//   185 GetCurSelectedObj               Relations.FirstTarget
//   186 IHaveTradeItem                  CosMgr (CosManager.cs)
//   187 IHaveCart                       CosMgr
//   189 IHaveMercenary                  CosMgr
//   190 BanToDefaultWorld               * BanToDefaultWorld
//   191 ActivateAI                      MonsterObject.ActivateAI (Npc\MonsterObject.QuestSlots.cs)
//   194 ConsumeHpMp                     ConsumeHpMp (CharacterObject.Vitals.cs)
//   195 IsChinsTombMonster              GameObject.IsChinsTombMonster
//   196 EnterScriptMode                 * EnterScriptMode
//   197 UpdateHwanLevel                 * UpdateHwanLevel
//   198 SetBodyMode                     SetBodyMode (PlayerCharacter.Revive.cs)
//   199 CountEmptyInventory             * CountEmptyInventory (QuestSlots.Items.cs)
//   200 EngageBuffSkill                 * EngageBuffSkill
//   201 PostTempleReputationSetReq      * PostTempleReputationSetReq
//   202 PostTempleReputationCheckReq    * PostTempleReputationCheckReq
//   203 NotifyClientAPIconStatus        PlayerCharacter.cs
//   204 IsActiveBuff                    * IsActiveBuff
//   205 GetRemainSkillPoint             * GetRemainSkillPoint
//   206 ShowRewardWindow                ShowRewardWindow (PlayerCharacter.TalkMenu.cs)
//   210 IsRegisteredCollectionBook_Item2 CollectionBook.IsItemRegisteredByName
// Not on the player (no quest class calls them on a player; the NPC / monster ones that are called
// are on those classes): 87 OutputChatMsg (a nullsub), 88 SetCharName, 95 / 96 the guild member
// levels, 148 AddDisplayEffect, 156 SetAvailableInteractionPerGObj (NpcNpcObject), 170
// ChattingByProxyArg (169 is CharacterObject.ChattingByProxy), 172 EnterWorld, 184 REH_OnTrapped
// (MonsterObject), 192 / 193 the monster types, 207 / 209 (208 is PlayerCharacter.QuestSlots.Basic.cs).
public sealed partial class PlayerCharacter
{
    /// <summary>0x30EC: a quest event message {text} (slot 115).</summary>
    public const ushort MsgQuestEventMessage = 0x30EC;
    /// <summary>0x30DA: the quest start time bar {DWORD, BYTE} (slot 117).</summary>
    public const ushort MsgQuestStartTimeBar = 0x30DA;
    /// <summary>0x30DC: the catch-monster result {DWORD, BYTE} (slot 118).</summary>
    public const ushort MsgQuestCatchMobResult = 0x30DC;
    /// <summary>0x3CA2: the script mode {text, DWORD time} (slot 196).</summary>
    public const ushort MsgEnterScriptMode = 0x3CA2;
    /// <summary>0x74DB: the temple reputation set request to the shard manager (slot 201).</summary>
    public const ushort MsgTempleReputationSet = 0x74DB;
    /// <summary>0x7CDC: the temple reputation check request to the shard manager (slot 202).</summary>
    public const ushort MsgTempleReputationCheck = 0x7CDC;
    /// <summary>The chat kind of a quest NPC's chat (0x3026 kind 0x0C, slot 116).</summary>
    public const byte ChatKindQuestNpc = 0x0C;

    private PlayerSpots? _spots;

    /// <summary>+0x1DE8 m_SpotManager: the spots the quests mark for the player (slots 133 .. 136).</summary>
    public PlayerSpots Spots => _spots ??= new PlayerSpots(this);

    /// <summary>CGObjPC::TerminateMenu (slot 85, 0x4ECB60): TerminateMenuReq.</summary>
    public void TerminateMenu(Game game) => TerminateMenuReq(game);

    /// <summary>
    /// CGObjPC::CompareGold (slot 90, 0x4ECB70): the gold of the record against the amount (as an
    /// int): 1 more, 0 equal, -1 less.
    /// </summary>
    public int CompareGold(int nAmount)
    {
        long nGold = Record.RemainGold;
        if (nGold > nAmount)
            return 1;
        return nGold == nAmount ? 0 : -1;
    }

    /// <summary>CGObjPC::OffsetGold (slot 91) as the quest code calls it: the game's log for the _LogItem row.</summary>
    public bool QuestOffsetGold(Game game, long nAmount, int nReason, int nArg3, int nArg4) =>
        OffsetGold(game.Services.Log, nAmount, nReason, nArg3, nArg4);

    /// <summary>CGObjPC::GetQuestData (slot 97, 0x4ECE70): the quest of the player (its 16 bytes of quest data are <see cref="QuestEntry.Data"/>); null without it.</summary>
    public QuestEntry? GetQuestData(uint dwQuestID) => Quests.Find(dwQuestID);

    /// <summary>CGObjPC::PrepareQuestData (slot 98, 0x4ECE90; the other two arguments are not used).</summary>
    public int PrepareQuestData(Game game, uint dwQuestID) => Quests.PrepareQuestData(game, dwQuestID);

    /// <summary>CGObjPC::PrepareClosedQuestData (slot 99, 0x4ECEB0).</summary>
    public int PrepareClosedQuestData(Game game, uint dwQuestID) => Quests.PrepareClosedQuestData(game, dwQuestID);

    /// <summary>CGObjPC::SaveClearQuestNow (slot 100, 0x4ECED0).</summary>
    public int SaveClearQuestNow(Game game, uint dwQuestID) => Quests.SaveClearQuestNow(game, dwQuestID);

    /// <summary>CGObjPC::GetQuestStatus (slot 101, 0x4ECEF0): 4 without the quest.</summary>
    public byte GetQuestStatus(uint dwQuestID) => Quests.GetQuestStatus(dwQuestID);

    /// <summary>
    /// CGObjPC::GetQuestStatusByName (slot 102, 0x4ECF10): the status of the quest of the code name
    /// (asserted). Deviation: an unknown code name answers 4 (no quest); the original reads its ID
    /// through NULL.
    /// </summary>
    public byte GetQuestStatusByName(Game game, string codeName)
    {
        if (game.Quests.FindQuestByCodeName(codeName) is not { } refQuest)
        {
            Diagnostics.AssertFail("CGObjPC::GetQuestStatusByName: " + codeName);
            return 4;
        }
        return Quests.GetQuestStatus(unchecked((uint)refQuest.ID));
    }

    /// <summary>CGObjPC::UpdateQuestStatus (slot 103, 0x4ECF50).</summary>
    public bool UpdateQuestStatus(Game game, uint dwQuestID, byte byStatus, bool bNotify, bool bClearData) =>
        Quests.UpdateQuestStatus(game, dwQuestID, byStatus, bNotify, bClearData);

    /// <summary>CGObjPC::SaveQuestNow (slot 104, 0x4ECF80).</summary>
    public bool SaveQuestNow(Game game, uint dwQuestID) => Quests.SaveQuestNow(game, dwQuestID);

    /// <summary>CGObjPC::GetQuestAchievementCount (slot 105, 0x4ECFA0).</summary>
    public ushort GetQuestAchievementCount(uint dwQuestID) => Quests.GetAchievementCount(dwQuestID);

    /// <summary>CGObjPC::GetQuestEndDate (slot 106, 0x4ECFC0): the end time of the record (zero without the quest).</summary>
    public DBTimestamp GetQuestEndDate(uint dwQuestID) => Quests.GetQuestEndDate(dwQuestID);

    /// <summary>CGObjPC::AddQuestAchievementCount (slot 108, 0x4ED000).</summary>
    public bool AddQuestAchievementCount(Game game, uint dwQuestID) => Quests.AddAchievementCount(game, dwQuestID);

    /// <summary>CGObjPC::SetQuestAchievementCount (slot 109, 0x4ED030): the count as a BYTE.</summary>
    public bool SetQuestAchievementCount(Game game, uint dwQuestID, uint dwCount) =>
        Quests.SetAchievementCount(game, dwQuestID, unchecked((byte)dwCount));

    /// <summary>CGObjPC::GetRecvQuestCount (slot 110, 0x4ED020).</summary>
    public byte GetRecvQuestCount() => Quests.GetRecvQuestCount();

    /// <summary>CGObjPC::UpdateQuestContentsString (slot 111, 0x4ED050).</summary>
    public bool UpdateQuestContentsString(Game game, uint dwQuestID, byte byIndex, string text, byte byValueCount,
                                          uint dwValue0, uint dwValue1, uint dwValue2, byte byKind, bool bNoSend) =>
        Quests.UpdateContentsString(game, dwQuestID, byIndex, text, byValueCount, dwValue0, dwValue1, dwValue2, byKind, bNoSend);

    /// <summary>CGObjPC::UpdateQuestStartDataAll (slot 112, 0x4ED0C0).</summary>
    public bool UpdateQuestStartDataAll(Game game, uint dwQuestID) => Quests.UpdateStartDataAll(game, dwQuestID);

    /// <summary>
    /// CGObjPC::UpdateQuestTimeLimit (slot 113, 0x4ED090): the arguments go on as the original hands
    /// them (the scripts pass minutes and seconds where the manager reads hours and a month).
    /// </summary>
    public bool UpdateQuestTimeLimit(Game game, uint dwQuestID, uint dwArg2, uint dwArg3, uint dwArg4) =>
        Quests.UpdateTimeLimit(game, dwQuestID, unchecked((int)dwArg2), dwArg3, dwArg4 != 0);

    /// <summary>CGObjPC::UpdateQuestNpcID (slot 114, 0x4ED0E0).</summary>
    public bool UpdateQuestNpcID(uint dwQuestID, uint dwNpcID) => Quests.UpdateNpcID(dwQuestID, dwNpcID);

    /// <summary>
    /// CGObjPC::SendQuestEventMessage (slot 115, 0x4ED4A0): 0x30EC {text}; the other two arguments
    /// are not used. False without a message.
    /// </summary>
    public bool SendQuestEventMessage(string? text)
    {
        if (AllocClientMsg(MsgQuestEventMessage) is not { } msg)
            return false;
        msg.WriteString(text);
        SendClientMsg(msg);
        return true;
    }

    /// <summary>
    /// CGObjPC::SendQuestNpcChat (slot 116, 0x4ED180): 0x3026 kind 0x0C {the game ID of the speaking
    /// object, the text} to the region of the player. True (the original returns what the send
    /// leaves in eax).
    /// </summary>
    public bool SendQuestNpcChat(GameObject speaker, string? text)
    {
        Msg msg = new(Protocol.GameOpcodes.ChatNotice);
        msg.WriteByte(ChatKindQuestNpc).WriteUInt32(speaker.GameID).WriteString(text);
        SendToBlock(msg);
        return true;
    }

    /// <summary>CGObjPC::SendQuestStartTimeBar (slot 117, 0x4ED1F0): 0x30DA {DWORD, BYTE}.</summary>
    public bool SendQuestStartTimeBar(uint dwValue, byte byValue) => SendDwordByte(MsgQuestStartTimeBar, dwValue, byValue);

    /// <summary>CGObjPC::SendQuestCatchMobResult (slot 118, 0x4ED240): 0x30DC {DWORD, BYTE}.</summary>
    public bool SendQuestCatchMobResult(uint dwValue, byte byValue) => SendDwordByte(MsgQuestCatchMobResult, dwValue, byValue);

    private bool SendDwordByte(ushort wOpcode, uint dwValue, byte byValue)
    {
        if (AllocClientMsg(wOpcode) is not { } msg)
            return false;
        msg.WriteUInt32(dwValue).WriteByte(byValue);
        SendClientMsg(msg);
        return true;
    }

    /// <summary>CGObjPC::IsCatchMob (slot 119, 0x4ED290): the first target is a monster of the code name.</summary>
    public bool IsCatchMob(string codeName) =>
        Relations.FirstTarget is { IsMonster: true } target && QuestServer.CompareText(target.QuestCodeName, codeName) == 0;

    /// <summary>
    /// CGObjPC::DeleteMobForCatchQuest (slot 120, 0x4ED310): the place and the angle (degrees,
    /// truncated) of the targeted monster, which then leaves (life state 3). False without a
    /// monster target.
    /// </summary>
    public bool DeleteMobForCatchQuest(out NavPlace place, out ushort wAngle)
    {
        if (Relations.FirstTarget is not { IsMonster: true } target)
        {
            place = default;
            wAngle = 0;
            return false;
        }
        place = target.Place;
        float fAngle = MathF.Atan2(target.Direction.Z, target.Direction.X);
        wAngle = unchecked((ushort)(int)(fAngle * (180.0f / MathF.PI)));
        target.SetLifeState(3);
        return true;
    }

    /// <summary>CGObjPC::SpawnCatchCOSForCatchQuest (slot 121, 0x4ED3F0): a COS joins the monsters of the COS manager; asserted for another object.</summary>
    public bool SpawnCatchCosForCatchQuest(GameObject? cos)
    {
        if (cos is Cos.CosObject cosObject)
            return CosMgr.AddMonster(cosObject);
        Diagnostics.AssertFail("CGObjPC::SpawnCatchCOSForCatchQuest: not a COS");
        return false;
    }

    /// <summary>CGObjPC::SearchHaveCatchMob (slot 122, 0x4ED430): the COS manager has a monster of the key.</summary>
    public bool SearchHaveCatchMob(uint dwKey) => CosMgr.FindMonster(dwKey) != null;

    /// <summary>CGObjPC::DeleteCatchCOS (slot 123, 0x4ED450).</summary>
    public bool DeleteCatchCos(Game game, uint dwKey) => CosMgr.RemoveMonster(game, dwKey);

    /// <summary>CGObjPC::SetInsDungeonInfo (slot 126, 0x4ED460).</summary>
    public bool SetInsDungeonInfo(uint dwKey, uint dwValue) => Quests.SetInsDungeonInfo(dwKey, dwValue);

    /// <summary>CGObjPC::GetInsDungeonInfo (slot 127, 0x4ED470).</summary>
    public int GetInsDungeonInfo(uint dwKey) => Quests.GetInsDungeonInfo(dwKey);

    /// <summary>CGObjPC::SetEventResultInfo (slot 128, 0x4ED480).</summary>
    public bool SetEventResultInfo(uint dwEventID, byte byKind, byte byResult) => Quests.SetEventResultInfo(dwEventID, byKind, byResult);

    /// <summary>CGObjPC::GetEventResultInfo (slot 129, 0x4ED490).</summary>
    public byte GetEventResultInfo(uint dwEventID, byte byKind) => Quests.GetEventResultInfo(dwEventID, byKind);

    /// <summary>CGObjPC::GetVolatileQuestData (slot 131, 0x4ED4E0): the volatile slots of the quest; null without it.</summary>
    public object?[]? GetVolatileQuestData(uint dwQuestID) => Quests.Find(dwQuestID)?.Volatile;

    /// <summary>CGObjPC::GetVolatileEventData (slot 132, 0x4ED500): the volatile slots of the event; null without it.</summary>
    public object?[]? GetVolatileEventData(uint dwEventID) => Quests.FindEventData(dwEventID);

    /// <summary>
    /// CGObjPC::RegisterSpot_Object (slot 133, 0x4ED520): a spot on the object of the ID (kind 0x82
    /// with <paramref name="bFlag"/>, else 2) at its place. 0 without the object, else the spot's ID.
    /// </summary>
    public uint RegisterSpotObject(Game game, uint dwQuestID, uint dwObjID, bool bFlag, uint dwArg4, bool bReplace)
    {
        if (game.FindObject(dwObjID) is not CharacterObject obj)
            return 0;
        NavPlace place = new(obj.Place.Region, obj.Place.Position);
        return Spots.RegisterSpot(dwQuestID, bFlag ? (byte)0x82 : (byte)2, dwArg4, dwObjID, bReplace, place);
    }

    /// <summary>CGObjPC::RegisterSpot_Position (slot 134, 0x4ED5D0): a spot of kind 1 at the region and position.</summary>
    public uint RegisterSpotPosition(uint dwQuestID, ushort wRegionID, float x, float y, float z, byte byArg6, bool bReplace) =>
        Spots.RegisterSpot(dwQuestID, 1, 0, byArg6, bReplace, new NavPlace(new RegionId(wRegionID), new System.Numerics.Vector3(x, y, z)));

    /// <summary>CGObjPC::UnregisterSpot (slot 135, 0x4ED640).</summary>
    public bool UnregisterSpot(uint dwSpotID) => Spots.UnregisterSpot(dwSpotID);

    /// <summary>CGObjPC::UnregisterSpotByQuest (slot 136, 0x4ED660).</summary>
    public bool UnregisterSpotByQuest(uint dwQuestID) => Spots.UnregisterSpotByQuest(dwQuestID);

    /// <summary>
    /// CGObjPC::CompareMyAndGuildMaster (slot 142, 0x4E4B30): the player is the master of his guild;
    /// false without a guild.
    /// </summary>
    public bool CompareMyAndGuildMaster() => Guild?.MasterRecord is { } master && unchecked((uint)master.CharID) == CharID;

    /// <summary>CGObjPC::QB_ForceBlockOperation (slot 143, 0x4DDD10): the quest blocks get the bits; the bits.</summary>
    public uint ForceBlockOperation(uint dwFlags)
    {
        QuestBlocks |= dwFlags;
        return dwFlags;
    }

    /// <summary>CGObjPC::QB_ReleaseBlockedJob (slot 144, 0x4DDD20): the bits are cleared; their complement.</summary>
    public uint ReleaseBlockedJob(uint dwFlags)
    {
        QuestBlocks &= ~dwFlags;
        return ~dwFlags;
    }

    /// <summary>
    /// CGObjPC::IsUsingBunusTimeOfGoldTimeItem (slot 175, 0x4F1030): the premium keeper (category 3)
    /// is in its bonus time.
    /// </summary>
    public bool IsUsingBonusTimeOfGoldTimeItem() =>
        TimedJobMgr.FindByCategory(TimedJobs.TimedJobCategory.Premium) is TimedJobs.PremiumKeeper keeper && keeper.IsBonusTime;

    /// <summary>
    /// CGObjPC::IsPremiumItemPlayState (slot 176, 0x4F1080): the premium job (category 3) has Data4 0.
    /// </summary>
    public bool IsPremiumItemPlayState() =>
        TimedJobMgr.FindByCategory(TimedJobs.TimedJobCategory.Premium) is { Record: { } record } && record.Data4 == 0;

    /// <summary>
    /// CGObj::LeaveWorldReq (slot 183): CGameWorldMgr::LeaveWorld of the player (2 without a game).
    /// </summary>
    public ushort LeaveWorldReq(Game game) => game.Worlds.LeaveWorld(this);

    /// <summary>
    /// CGObjPC::BanToDefaultWorld (slot 190, 0x4F1190): nothing in a world the player may return to
    /// (true); without a delay the player leaves the world (slot 183), otherwise he leaves after
    /// 1 .. 10 seconds (the teleport state 2 with the leave target). False then (the original
    /// returns what the state change leaves in eax).
    /// </summary>
    public bool BanToDefaultWorld(Game game, uint dwDelay)
    {
        if (game.Worlds.CanReturnTo(WorldID))
            return true;
        if (dwDelay == 0)
            return LeaveWorldReq(game) != 0;
        if (dwDelay >= 10)
            dwDelay = 10;
        SetTeleportState(new TeleportTarget(TeleportTargetKind.Slot183, null), 2, 3, dwDelay);
        return false;
    }

    /// <summary>
    /// CGObjPC::EnterScriptMode (slot 196, 0x4F12B0): event 26 of kind 1 {player, time} unless it is
    /// blocked, body mode 2 for the time, 0x3CA2 {text, time}. 1.
    /// </summary>
    public int EnterScriptMode(string? text, uint dwTime)
    {
        if (!IsEventBlocked(1, 26))
        {
            GameEventArg arg = new();
            arg.WriteObject(this);
            arg.WriteUInt32(dwTime);
            FireEvent(1, 26, arg);
        }
        SetBodyMode(2, 0, dwTime, 0);
        if (AllocClientMsg(MsgEnterScriptMode) is { } msg)
        {
            msg.WriteString(text).WriteUInt32(dwTime);
            SendClientMsg(msg);
        }
        return 1;
    }

    /// <summary>
    /// CGObjPC::PostTempleReputationSetReq (slot 201, 0x4F1640): 0x74DB {name, job state, value} to
    /// the shard manager, then the stat update 16 with the value. 1.
    /// </summary>
    public int PostTempleReputationSetReq(Game game, string name, uint dwValue)
    {
        Msg msg = new(MsgTempleReputationSet);
        msg.WriteString(name).WriteByte(JobState).WriteUInt32(dwValue);
        game.ShardManagerSender(msg);
        SendStatUpdate(16, dwValue);
        return 1;
    }

    /// <summary>CGObjPC::PostTempleReputationCheckReq (slot 202, 0x4F1740): 0x7CDC {JID, name} to the shard manager. 1.</summary>
    public int PostTempleReputationCheckReq(Game game, string name)
    {
        Msg msg = new(MsgTempleReputationCheck);
        msg.WriteUInt32(JID).WriteString(name);
        game.ShardManagerSender(msg);
        return 1;
    }

    /// <summary>CGObjPC::GetRemainSkillPoint (slot 205, 0x4DDD00): RemainSkillPoint of the record.</summary>
    public int GetRemainSkillPoint() => Record.RemainSkillPoint;

    /// <summary>The Hwan level of a player to its region (CGObjChar::SendHwanLevel).</summary>
    public const ushort MsgHwanLevel = 0x30DF;

    /// <summary>
    /// CGObjChar::UpdateHwanLevel (slot 197, GObjChar.cpp): the Hwan level of the record
    /// (SetRecordHwanLevel: a level above the count of the Hwan level rows asserts; the column of
    /// group 13 updated, AQ_BrutalQuery::Post), then with a command source 0x30DF {game ID DWORD,
    /// level BYTE} to the region (SendHwanLevel). TRUE.
    /// </summary>
    /// <remarks>m_byHwanLevel is the record's level here (see <see cref="PlayerCharacter"/>'s Hwan bonuses).</remarks>
    public bool UpdateHwanLevel(Game game, byte byLevel)
    {
        if (byLevel > game.RefData.HwanLevels.Count)
            Diagnostics.AssertFail("CGObjChar::SetRecordHwanLevel: level " + byLevel);
        Record.HwanLevel = byLevel;
        Record.BuildUpdate(out string sql, 13);
        game.PostTimedJobBrutalQuery(sql);
        if (CommandSource != null)
        {
            Msg msg = new(MsgHwanLevel);
            msg.WriteUInt32(GameID).WriteByte(byLevel);
            SendToBlock(msg);
        }
        return true;
    }

    /// <summary>
    /// CGObjPC::EngageBuffSkill (slot 200): the skill of the code name (unknown: asserted, false);
    /// its running buff is ended, then the skill is used (CGCharSkillBlock::UseSkill). The second
    /// code name is not read.
    /// </summary>
    public bool EngageBuffSkill(Game game, string? codeName, string? unused)
    {
        if (codeName == null || game.RefData.FindSkillByCodeName(codeName) is not { } skill)
        {
            Diagnostics.AssertFail("CGObjPC::EngageBuffSkill: no skill " + codeName);
            return false;
        }
        SkillBlock.FindBuff(unchecked((uint)skill.ID), 0)?.End(0);
        return game.SkillEngine.UseSkill(this, unchecked((uint)skill.ID), 0, 0);
    }

    /// <summary>
    /// CGObjPC::IsActiveBuff (slot 204, 0x4F1920): 1 when the buff of the skill of the code name
    /// runs; 0 (asserted) without the skill.
    /// </summary>
    public int IsActiveBuff(Game game, string? codeName)
    {
        if (codeName == null || game.RefData.FindSkillByCodeName(codeName) is not { } skill)
        {
            Diagnostics.AssertFail("CGObjPC::IsActiveBuff: no skill " + codeName);
            return 0;
        }
        return SkillBlock.FindBuff(unchecked((uint)skill.ID), 0) != null ? 1 : 0;
    }
}
