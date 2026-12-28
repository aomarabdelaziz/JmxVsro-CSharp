using JmxVsro.Lua;

namespace JmxVsro.GameServer.Quests.Scripting;

// The quest script functions not ported yet: each notes its name once and returns no results.
internal sealed partial class QuestScriptFunctions
{
    /// <summary>sub_869F90 "LuaSetStartCodition". Not ported yet.</summary>
    private int LuaSetStartCodition(LuaArgs args) => NotPorted(args);

    /// <summary>sub_869E40 "LuaSetJobTypeStartCondition" (registered twice, as in the original). Not ported yet.</summary>
    private int LuaSetJobTypeStartCondition(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86A1C0 "LuaSetStartMethod". Not ported yet.</summary>
    private int LuaSetStartMethod(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86A280 "LuaInsertMissionOrCompleteNpc". Not ported yet.</summary>
    private int LuaInsertMissionOrCompleteNpc(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86A600 "LuaSetMissionDataSize". Not ported yet.</summary>
    private int LuaSetMissionDataSize(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86C0F0 "LuaSetMissionData". Not ported yet.</summary>
    private int LuaSetMissionData(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86C2A0 "LuaSetMissionCompleteNum". Not ported yet.</summary>
    private int LuaSetMissionCompleteNum(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86C2E0 "LuaSetAchievedItem". Not ported yet.</summary>
    private int LuaSetAchievedItem(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86C4B0 "InsertQuestMenuStringList". Not ported yet.</summary>
    private int InsertQuestMenuStringList(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86CD10 "LuaQuestShowMenu". Not ported yet.</summary>
    private int LuaQuestShowMenu(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86CE00 "LuaQuestShowMenuCommon". Not ported yet.</summary>
    private int LuaQuestShowMenuCommon(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86A340 "LuaInsertQuestNeedItem". Not ported yet.</summary>
    private int LuaInsertQuestNeedItem(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86CB50 "LuaGetQuestCurPage". Not ported yet.</summary>
    private int LuaGetQuestCurPage(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86D6C0 "LuaGetMenuResponse" (registered as "LuaGetMenuResponse", "LuaGetQuestMenuResponse"). Not ported yet.</summary>
    private int LuaGetMenuResponse(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86CBE0 "LuaSaveQuestNow". Not ported yet.</summary>
    private int LuaSaveQuestNow(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86CCB0 "LuaTerminateQuestMenu". Not ported yet.</summary>
    private int LuaTerminateQuestMenu(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86CCD0 "LuaSendQuestEventMessage". Not ported yet.</summary>
    private int LuaSendQuestEventMessage(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86E2A0 "LuaGetQuestStatus". Not ported yet.</summary>
    private int LuaGetQuestStatus(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86D090 "LuaInsertQuestFunctionStringList". Not ported yet.</summary>
    private int LuaInsertQuestFunctionStringList(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86A500 "LuaInsertDependancyQuests". Not ported yet.</summary>
    private int LuaInsertDependancyQuests(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86AA20 "LuaSetMissionDifferentQuestData". Not ported yet.</summary>
    private int LuaSetMissionDifferentQuestData(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86E3E0 "LuaInQuireSameItem". Not ported yet.</summary>
    private int LuaInQuireSameItem(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86FBA0 "LuaSetPayStep". Not ported yet.</summary>
    private int LuaSetPayStep(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86CB90 "LuaSaveLocalQuestNow". Not ported yet.</summary>
    private int LuaSaveLocalQuestNow(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86FC10 "LuaEnablePayQuestItem". Not ported yet.</summary>
    private int LuaEnablePayQuestItem(LuaArgs args) => NotPorted(args);

    /// <summary>sub_870330 "LuaSetStep". Not ported yet.</summary>
    private int LuaSetStep(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86FDF0 "LuaPayQuest". Not ported yet.</summary>
    private int LuaPayQuest(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86FCD0 "LuaDelItemEXT". Not ported yet.</summary>
    private int LuaDelItemEXT(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86FEB0 "LuaSendAchieveMessage". Not ported yet.</summary>
    private int LuaSendAchieveMessage(LuaArgs args) => NotPorted(args);

    /// <summary>sub_8703A0 "LuaSetupCompleteProviso". Not ported yet.</summary>
    private int LuaSetupCompleteProviso(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86A100 "LuaSetOtherStartCondition". Not ported yet.</summary>
    private int LuaSetOtherStartCondition(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86D3A0 "LuaSetInstanceWorldConfig". Not ported yet.</summary>
    private int LuaSetInstanceWorldConfig(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86D2E0 "LuaCheckEntranceCondition". Not ported yet.</summary>
    private int LuaCheckEntranceCondition(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86D290 "LuaGetJobState". Not ported yet.</summary>
    private int LuaGetJobState(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86DC30 "LuaGoInstanceDungeonInQuest". Not ported yet.</summary>
    private int LuaGoInstanceDungeonInQuest(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86DF70 "LuaGetWorldID". Not ported yet.</summary>
    private int LuaGetWorldID(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86E060 "LuaCheckQuestAchieveCondition". Not ported yet.</summary>
    private int LuaCheckQuestAchieveCondition(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86DCD0 "LuaPrepareQuestData". Not ported yet.</summary>
    private int LuaPrepareQuestData(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86DD70 "LuaSaveCurPosAsLastTelPosition". Not ported yet.</summary>
    private int LuaSaveCurPosAsLastTelPosition(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86DD90 "LuabSetPayQuest". Not ported yet.</summary>
    private int LuabSetPayQuest(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86DEB0 "LuaGObjAppearedInSight". Not ported yet.</summary>
    private int LuaGObjAppearedInSight(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86DFC0 "LuaGetInsDungeon". Not ported yet.</summary>
    private int LuaGetInsDungeon(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86E010 "LuaGetTeleportState". Not ported yet.</summary>
    private int LuaGetTeleportState(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86E120 "LuaSetAbortQuest". Not ported yet.</summary>
    private int LuaSetAbortQuest(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86F9B0 "LuaSetUpdateQuestTimeLimit". Not ported yet.</summary>
    private int LuaSetUpdateQuestTimeLimit(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86FAB0 "LuaLocalTimer". Not ported yet.</summary>
    private int LuaLocalTimer(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86A6D0 "LuaGetQuestID". Not ported yet.</summary>
    private int LuaGetQuestID(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86E4A0 "LuaEventRegister". Not ported yet.</summary>
    private int LuaEventRegister(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86A960 "LuaGetNameQuestID". Not ported yet.</summary>
    private int LuaGetNameQuestID(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86E310 "LuaQuestStart". Not ported yet.</summary>
    private int LuaQuestStart(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86A710 "LuaSetWorldConfig". Not ported yet.</summary>
    private int LuaSetWorldConfig(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86E5F0 "LuaFixEventRegister". Not ported yet.</summary>
    private int LuaFixEventRegister(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86EC70 "LuaQuestTimeSet". Not ported yet.</summary>
    private int LuaQuestTimeSet(LuaArgs args) => NotPorted(args);

    /// <summary>sub_8701A0 "LuaIndeonInitializeData". Not ported yet.</summary>
    private int LuaIndeonInitializeData(LuaArgs args) => NotPorted(args);

    /// <summary>sub_870020 "LuaIndeonAllUserRelease". Not ported yet.</summary>
    private int LuaIndeonAllUserRelease(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86FF60 "LuaFindCharName". Not ported yet.</summary>
    private int LuaFindCharName(LuaArgs args) => NotPorted(args);

    /// <summary>sub_870180 "LuaIndeonRelease". Not ported yet.</summary>
    private int LuaIndeonRelease(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86ED20 "LuaIndeonUpdateInitializeData". Not ported yet.</summary>
    private int LuaIndeonUpdateInitializeData(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86EDA0 "LuaGetQuestStep" (registered as "LuaGetQuestStep", "LuaGetElapsedTime", "LuaGetNextSpawnObjTime", "LuaGetNextEventTime", "LuaGetLastTime"). Not ported yet.</summary>
    private int LuaGetQuestStep(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86EEE0 "LuaSetQuestStep". Not ported yet.</summary>
    private int LuaSetQuestStep(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86EF50 "LuaMobSpawn". Not ported yet.</summary>
    private int LuaMobSpawn(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86EE50 "LuaSetEventNextTime" (registered as "LuaSetEventNextTime", "LuaSetNextSpawnObjTime", "LuaSetLastTime", "LuaSetElapsedTime"). Not ported yet.</summary>
    private int LuaSetEventNextTime(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86F450 "LuaSetOrgUpdateTimeLimit". Not ported yet.</summary>
    private int LuaSetOrgUpdateTimeLimit(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86F500 "LuaForceComplete". Not ported yet.</summary>
    private int LuaForceComplete(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86F680 "LuaCloseInstanceDungeonInQuest". Not ported yet.</summary>
    private int LuaCloseInstanceDungeonInQuest(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86F6C0 "LuaQuestChk". Not ported yet.</summary>
    private int LuaQuestChk(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86EE00 "LuaGetTickCount". Not ported yet.</summary>
    private int LuaGetTickCount(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86A180 "LuaSetAchievementLimit". Not ported yet.</summary>
    private int LuaSetAchievementLimit(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86C430 "LuaQuestInsertNpc". Not ported yet.</summary>
    private int LuaQuestInsertNpc(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86BF20 "LuaSetCollectionItemMissionData". Not ported yet.</summary>
    private int LuaSetCollectionItemMissionData(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86BB80 "LuaSetDialLogMissionData". Not ported yet.</summary>
    private int LuaSetDialLogMissionData(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86AB00 "LuaSetDeliverMissionData". Not ported yet.</summary>
    private int LuaSetDeliverMissionData(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86ACB0 "LuaSetDeliverMissionData_EX". Not ported yet.</summary>
    private int LuaSetDeliverMissionData_EX(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86B090 "LuaInsertMissionNPC". Not ported yet.</summary>
    private int LuaInsertMissionNPC(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86B1B0 "LuaSetLimitTimeStartCondition". Not ported yet.</summary>
    private int LuaSetLimitTimeStartCondition(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86B150 "LuaGetQuestAchievementCount". Not ported yet.</summary>
    private int LuaGetQuestAchievementCount(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86B200 "LuaSetDifferentString". Not ported yet.</summary>
    private int LuaSetDifferentString(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86B260 "LuaSetCollectionItemMissionData_EX". Not ported yet.</summary>
    private int LuaSetCollectionItemMissionData_EX(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86B590 "LuaSetDependencyQuestCount". Not ported yet.</summary>
    private int LuaSetDependencyQuestCount(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86B620 "LuaSetDayOrNight". Not ported yet.</summary>
    private int LuaSetDayOrNight(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86B670 "LuaStartDayLimit". Not ported yet.</summary>
    private int LuaStartDayLimit(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86B6C0 "LuaGetStep". Not ported yet.</summary>
    private int LuaGetStep(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86B710 "LuaSetMissionData_EX". Not ported yet.</summary>
    private int LuaSetMissionData_EX(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86B910 "LuaQuestGiveEventPoint_EXP_Gold". Not ported yet.</summary>
    private int LuaQuestGiveEventPoint_EXP_Gold(LuaArgs args) => NotPorted(args);

    /// <summary>sub_869E00 "LuaSetHwanLevel". Not ported yet.</summary>
    private int LuaSetHwanLevel(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86BC80 "LuaSetKillPlayerMissionData". Not ported yet.</summary>
    private int LuaSetKillPlayerMissionData(LuaArgs args) => NotPorted(args);

    /// <summary>sub_869D70 "LuaSetAchievedPoint". Not ported yet.</summary>
    private int LuaSetAchievedPoint(LuaArgs args) => NotPorted(args);

    /// <summary>sub_869DC0 "LuaSetAchievedSkillPont". Not ported yet.</summary>
    private int LuaSetAchievedSkillPont(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86A400 "LuaInsertDependancyQuestsOneClear". Not ported yet.</summary>
    private int LuaInsertDependancyQuestsOneClear(LuaArgs args) => NotPorted(args);

    /// <summary>sub_869EF0 "LuaSetRaceStartCodition". Not ported yet.</summary>
    private int LuaSetRaceStartCodition(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86DA50 "LuaQuestAddItem_EXT". Not ported yet.</summary>
    private int LuaQuestAddItem_EXT(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86D8F0 "LuaGetCurRegionID". Not ported yet.</summary>
    private int LuaGetCurRegionID(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86D990 "LuaCmpCodeName". Not ported yet.</summary>
    private int LuaCmpCodeName(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86D7C0 "LuaQuestSetStartHandler". Not ported yet.</summary>
    private int LuaQuestSetStartHandler(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86D700 "LuaQuestSetDeleteHandler". Not ported yet.</summary>
    private int LuaQuestSetDeleteHandler(LuaArgs args) => NotPorted(args);

    /// <summary>sub_8704E0 "LuaSetQuestCurPage". Not ported yet.</summary>
    private int LuaSetQuestCurPage(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86CFB0 "LuaQuestShowRewardWindow". Not ported yet.</summary>
    private int LuaQuestShowRewardWindow(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86BA20 "LuaSetTalismanMissionData". Not ported yet.</summary>
    private int LuaSetTalismanMissionData(LuaArgs args) => NotPorted(args);

    /// <summary>sub_86BB20 "LuaSetDivideType". Not ported yet.</summary>
    private int LuaSetDivideType(LuaArgs args) => NotPorted(args);

    /// <summary>sub_870530 "LuaSetDisableQuest". Not ported yet.</summary>
    private int LuaSetDisableQuest(LuaArgs args) => NotPorted(args);
}
