using JmxVsro.Lua;

namespace JmxVsro.GameServer.Quests.Scripting;

// The quest script functions that fill the script block (QuestBase.cpp, C124): the start
// conditions, the missions, the menus and the name lists a quest's set-up reads back.
internal sealed partial class QuestScriptFunctions
{
    /// <summary>sub_869D70 "LuaSetAchievedPoint" (point, text).</summary>
    private int LuaSetAchievedPoint(LuaArgs args)
    {
        int nPoint = ArgInt(args, 1);
        string? text = ArgStr(args, 2);
        Block.AchievedPoint = nPoint;
        Block.AchievedPointText = text;
        return 0;
    }

    /// <summary>sub_869DC0 "LuaSetAchievedSkillPont".</summary>
    private int LuaSetAchievedSkillPont(LuaArgs args)
    {
        Block.SkillPoint = ArgInt(args, 1);
        return 0;
    }

    /// <summary>sub_869E00 "LuaSetHwanLevel".</summary>
    private int LuaSetHwanLevel(LuaArgs args)
    {
        Block.HwanLevel = ArgInt(args, 1);
        return 0;
    }

    /// <summary>sub_869E40 "LuaSetJobTypeStartCondition" (registered twice); the first argument is read only.</summary>
    private int LuaSetJobTypeStartCondition(LuaArgs args)
    {
        ArgNum(args, 1);
        byte byJob = (byte)ArgInt(args, 2);
        double dEqual = ArgNum(args, 3);
        Block.Job = byJob;
        Block.JobEqual = (byte)(int)dEqual;
        return 0;
    }

    /// <summary>sub_869EF0 "LuaSetRaceStartCodition" (flags, country).</summary>
    private int LuaSetRaceStartCodition(LuaArgs args)
    {
        uint dwFlags = ArgI64(args, 1);
        double dCountry = ArgNum(args, 2);
        Block.Flags |= dwFlags;
        Block.Country = (byte)(int)dCountry;
        return 0;
    }

    /// <summary>
    /// sub_869F90 "LuaSetStartCodition" (flag count, flags..., party level, minimum level): the
    /// start of a quest's set-up; the block is zeroed (<see cref="QuestScriptBlock.Clear"/>). The
    /// first two arguments are read once for nothing.
    /// </summary>
    private int LuaSetStartCodition(LuaArgs args)
    {
        ArgNum(args, 1);
        ArgNum(args, 2);
        Block.Clear();
        int nEnd = ArgInt(args, 1) + 2;
        for (int i = 2; i < nEnd; ++i)
            Block.Flags |= ArgI64(args, i);
        int nPartyLevel = ArgInt(args, nEnd);
        double dMinLevel = ArgNum(args, nEnd + 1);
        Block.PartyLevel = unchecked((uint)nPartyLevel);
        Block.MinLevel = (int)dMinLevel;
        return 0;
    }

    /// <summary>sub_86A100 "LuaSetOtherStartCondition" (value, country).</summary>
    private int LuaSetOtherStartCondition(LuaArgs args)
    {
        byte byOther = (byte)ArgInt(args, 1);
        double dCountry = ArgNum(args, 2);
        Block.OtherStart = byOther;
        Block.Country = (byte)(int)dCountry;
        return 0;
    }

    /// <summary>sub_86A180 "LuaSetAchievementLimit".</summary>
    private int LuaSetAchievementLimit(LuaArgs args)
    {
        Block.AchievementLimit = (byte)ArgInt(args, 1);
        return 0;
    }

    /// <summary>
    /// sub_86A1C0 "LuaSetStartMethod" (method, NPC count, NPC code names...); argument 3 is read
    /// once before the loop reads it again.
    /// </summary>
    private int LuaSetStartMethod(LuaArgs args)
    {
        uint dwMethod = ArgI64(args, 1);
        int nCount = ArgInt(args, 2);
        ArgStr(args, 3);
        Block.StartMethod = dwMethod;
        Block.NpcHandlerCount = nCount;
        for (int i = 0; i < nCount; ++i)
            Block.StartNpcs[i] = ArgStr(args, i + 3);
        return 0;
    }

    /// <summary>sub_86A280 "LuaInsertMissionOrCompleteNpc".</summary>
    private int LuaInsertMissionOrCompleteNpc(LuaArgs args)
    {
        PushName(Block.MissionOrCompleteNpcNames, ArgStr(args, 1));
        return 0;
    }

    /// <summary>sub_86A340 "LuaInsertQuestNeedItem".</summary>
    private int LuaInsertQuestNeedItem(LuaArgs args)
    {
        PushName(Block.NeedItemNames, ArgStr(args, 1));
        return 0;
    }

    /// <summary>sub_86A400 "LuaInsertDependancyQuestsOneClear" (count, quest code names...).</summary>
    private int LuaInsertDependancyQuestsOneClear(LuaArgs args)
    {
        int nCount = ArgInt(args, 1);
        for (int i = 0; i < nCount; ++i)
            PushName(Block.DependencyOneClearNames, ArgStr(args, i + 2));
        return 0;
    }

    /// <summary>sub_86A500 "LuaInsertDependancyQuests" (count, quest code names...).</summary>
    private int LuaInsertDependancyQuests(LuaArgs args)
    {
        int nCount = ArgInt(args, 1);
        for (int i = 0; i < nCount; ++i)
            PushName(Block.DependencyQuestNames, ArgStr(args, i + 2));
        return 0;
    }

    /// <summary>
    /// sub_86A600 "LuaSetMissionDataSize" (quest ID, mission count): the count goes into the quest
    /// (Set484, <see cref="Basic.BasicQuest.RewardChoices"/>) and the block; nothing without the quest.
    /// </summary>
    private int LuaSetMissionDataSize(LuaArgs args)
    {
        uint dwQuestID = ArgI64(args, 1);
        int nCount = (int)ArgNum(args, 2);
        if (FindQuestByID(dwQuestID) is not { } quest)
            return 0;
        quest.RewardChoices = unchecked((uint)nCount);
        Block.MissionCount = nCount;
        return 0;
    }

    /// <summary>
    /// sub_86AA20 "LuaSetMissionDifferentQuestData" (-, mission, kind, contents, quest ID, quest
    /// code name): mission kind 9.
    /// </summary>
    private int LuaSetMissionDifferentQuestData(LuaArgs args)
    {
        ArgNum(args, 1);
        int m = ArgInt(args, 2);
        int nKind = ArgInt(args, 3);
        string? contents = ArgStr(args, 4);
        int nQuest = ArgInt(args, 5);
        string? quest = ArgStr(args, 6);
        QuestScriptBlock block = Block;
        block.MissionIndex[m] = (byte)m;
        block.MissionKind[m] = nKind;
        block.DifferentQuest[m] = nQuest;
        block.DifferentQuestName[m] = quest;
        block.Contents[m] = contents;
        return 0;
    }

    /// <summary>
    /// sub_86AB00 "LuaSetDeliverMissionData" (-, mission, kind, contents, NPC, item count,
    /// (count, item)..., talk count, talks...): mission kind 3.
    /// </summary>
    private int LuaSetDeliverMissionData(LuaArgs args)
    {
        ArgNum(args, 1);
        int m = ArgInt(args, 2);
        int nKind = ArgInt(args, 3);
        string? contents = ArgStr(args, 4);
        string? npc = ArgStr(args, 5);
        int nItems = (int)ArgNum(args, 6);
        QuestScriptBlock block = Block;
        int nArg = 7;
        for (int i = 0; i < nItems; ++i)
        {
            block.DeliverItemCount[m, i] = ArgInt(args, nArg);
            ++nArg;
            block.DeliverItem[m, i] = ArgStr(args, nArg);
            ++nArg;
        }
        int nTalks = ArgInt(args, nArg);
        ++nArg;
        for (int i = 0; i < nTalks; ++i)
            block.Talk[m, i] = ArgStr(args, i + nArg);
        block.MissionIndex[m] = (byte)m;
        block.MissionKind[m] = nKind;
        block.DeliverNpc[m] = npc;
        block.Contents[m] = contents;
        block.DeliverCount[m] = nItems;
        return 0;
    }

    /// <summary>
    /// sub_86ACB0 "LuaSetDeliverMissionData_EX": LuaSetDeliverMissionData's values, then the second
    /// item list (at most 10, asserted), the deliver talks (at most 8, asserted) and the pay values;
    /// the mission is marked extended.
    /// </summary>
    private int LuaSetDeliverMissionData_EX(LuaArgs args)
    {
        QuestScriptBlock block = Block;
        ArgNum(args, 1);
        int m = ArgInt(args, 2);
        block.MissionIndex[m] = (byte)m;
        block.MissionKind[m] = ArgInt(args, 3);
        block.Contents[m] = ArgStr(args, 4);
        block.DeliverNpc[m] = ArgStr(args, 5);
        block.DeliverCount[m] = ArgInt(args, 6);
        int nArg = 7;
        for (int i = 0; block.DeliverCount[m] > i; ++i)
        {
            block.DeliverItemCount[m, i] = ArgInt(args, nArg);
            ++nArg;
            block.DeliverItem[m, i] = ArgStr(args, nArg);
            ++nArg;
        }
        block.TalkCount[m] = ArgInt(args, nArg);
        ++nArg;
        for (int i = 0; block.TalkCount[m] > i; ++i)
        {
            block.Talk[m, i] = ArgStr(args, nArg);
            ++nArg;
        }
        byte byCount = (byte)(int)ArgNum(args, nArg);
        ++nArg;
        block.Deliver2Count[m] = byCount;
        if (byCount > 10)
        {
            Util.Diagnostics.AssertFail("LuaSetDeliverMissionData_EX: more than 10 items");
            block.Deliver2Count[m] = 10;
        }
        for (int i = 0; byCount > i; ++i)
        {
            int nItemCount = ArgInt(args, nArg);
            ++nArg;
            string? item = ArgStr(args, nArg);
            ++nArg;
            if (i < 10)
            {
                block.Deliver2ItemCount[m, i] = nItemCount;
                block.Deliver2Item[m, i] = item;
            }
        }
        byCount = (byte)(int)ArgNum(args, nArg);
        ++nArg;
        block.DeliverTalkCount[m] = byCount;
        if (byCount > 8)
        {
            Util.Diagnostics.AssertFail("LuaSetDeliverMissionData_EX: more than 8 talks");
            block.DeliverTalkCount[m] = 8;
        }
        for (int i = 0; byCount > i; ++i)
        {
            string? talk = ArgStr(args, nArg++);
            if (i < 8)
                block.DeliverTalk[m, i] = talk;
        }
        block.Mission1CB4[m] = ArgStr(args, nArg);
        ++nArg;
        block.Mission1CD4[m] = ArgInt(args, nArg++);
        block.Mission1CF4[m] = (byte)(int)ArgNum(args, nArg++);
        block.Mission1CFC[m] = ArgInt(args, nArg++);
        block.GoldPerItem[m] = ArgInt(args, nArg++);
        block.ExpPerItem[m] = ArgInt(args, nArg);
        block.SPExpPerItem[m] = ArgInt(args, nArg + 1);
        block.Extended[m] = 1;
        return 0;
    }

    /// <summary>sub_86B090 "LuaInsertMissionNPC".</summary>
    private int LuaInsertMissionNPC(LuaArgs args)
    {
        PushName(Block.MissionNpcNames, ArgStr(args, 1));
        return 0;
    }

    /// <summary>sub_86B1B0 "LuaSetLimitTimeStartCondition": flag 0x8 and the time limit.</summary>
    private int LuaSetLimitTimeStartCondition(LuaArgs args)
    {
        Block.Flags |= 0x8;
        Block.TimeLimit = ArgInt(args, 1);
        return 0;
    }

    /// <summary>sub_86B200 "LuaSetDifferentString".</summary>
    private int LuaSetDifferentString(LuaArgs args)
    {
        Block.DifferentString = (byte)ArgInt(args, 1);
        return 0;
    }

    /// <summary>
    /// sub_86B260 "LuaSetCollectionItemMissionData_EX" (-, mission, kind, contents, monster count,
    /// NPC, value, item need, item, (monster, drop ratio)..., pay kind, values..., counts...):
    /// mission kind 1, extended.
    /// </summary>
    private int LuaSetCollectionItemMissionData_EX(LuaArgs args)
    {
        QuestScriptBlock block = Block;
        ArgNum(args, 1);
        byte m = (byte)(int)ArgNum(args, 2);
        block.MissionIndex[m] = m;
        block.MissionKind[m] = ArgInt(args, 3);
        block.Contents[m] = ArgStr(args, 4);
        block.MonsterCount[m] = ArgInt(args, 5);
        block.MissionNpc[m] = ArgStr(args, 6);
        block.Mission1EE4[m] = ArgInt(args, 7);
        block.ItemNeed[m] = ArgInt(args, 8);
        block.ItemCodeName[m] = ArgStr(args, 9);
        int nArg = 10;
        for (int i = 0; i < block.MonsterCount[m]; ++i)
        {
            block.DropMonster[m, i] = ArgStr(args, nArg);
            ++nArg;
            block.DropRatio[m, i] = (float)ArgNum(args, nArg);
            ++nArg;
        }
        double d = ArgNum(args, nArg);
        ++nArg;
        block.Mission1CD4[m] = (byte)(int)d;
        block.PayKind[m] = ArgInt(args, nArg++);
        d = ArgNum(args, nArg++);
        block.Mission1780[m] = (byte)(int)d;
        block.Monster880Count[m] = ArgInt(args, nArg);
        ++nArg;
        for (int i = 0; block.Monster880Count[m] > i; ++i)
            block.Monster880[m, i] = ArgInt(args, nArg++);
        block.GoldPerItem[m] = ArgInt(args, nArg);
        ++nArg;
        block.ExpPerItem[m] = ArgInt(args, nArg);
        block.SPExpPerItem[m] = ArgInt(args, nArg + 1);
        block.Extended[m] = 1;
        return 0;
    }

    /// <summary>sub_86B590 "LuaSetDependencyQuestCount" (count, counts...): at most 17 (asserted, cut to 17).</summary>
    private int LuaSetDependencyQuestCount(LuaArgs args)
    {
        QuestScriptBlock block = Block;
        int nCount = ArgInt(args, 1);
        block.DependencyCount = nCount;
        if (nCount > 17)
        {
            Util.Diagnostics.AssertFail("LuaSetDependencyQuestCount: more than 17");
            block.DependencyCount = 17;
        }
        for (int i = 0; i < block.DependencyCount; ++i)
            block.Dependencies[i] = ArgInt(args, i + 2);
        return 0;
    }

    /// <summary>sub_86B620 "LuaSetDayOrNight": flag 0x20000 and the time kind.</summary>
    private int LuaSetDayOrNight(LuaArgs args)
    {
        Block.Flags |= 0x20000;
        Block.TimeKind = ArgInt(args, 1);
        return 0;
    }

    /// <summary>sub_86B670 "LuaStartDayLimit": flag 0x20000 (the day / night one, as the original) and the repeat count.</summary>
    private int LuaStartDayLimit(LuaArgs args)
    {
        Block.Flags |= 0x20000;
        Block.RepeatMax = ArgInt(args, 1);
        return 0;
    }

    /// <summary>
    /// sub_86B710 "LuaSetMissionData_EX" (-, mission, kind, contents, monster count, monsters...,
    /// count, values..., three values): kind 2, extended.
    /// </summary>
    private int LuaSetMissionData_EX(LuaArgs args)
    {
        QuestScriptBlock block = Block;
        ArgNum(args, 1);
        byte m = (byte)(int)ArgNum(args, 2);
        block.MissionIndex[m] = m;
        block.Mission17C0[m] = m;
        block.MissionKind[m] = ArgInt(args, 3);
        block.Contents[m] = ArgStr(args, 4);
        int nCount = ArgInt(args, 5);
        block.MonsterCount[m] = nCount;
        int nArg = 6;
        if (nCount > 0)
        {
            do
            {
                block.Monster[m, nArg - 6] = ArgStr(args, nArg);
                ++nArg;
            }
            while (block.MonsterCount[m] > nArg - 6);
        }
        block.Monster880Count[m] = ArgInt(args, nArg);
        ++nArg;
        for (int i = 0; block.Monster880Count[m] > i; ++i)
            block.Monster880[m, i] = ArgInt(args, nArg++);
        block.Mission17A0[m] = ArgInt(args, nArg);
        ++nArg;
        block.Mission1780[m] = ArgInt(args, nArg);
        block.Mission1F90[m] = ArgInt(args, nArg + 1);
        block.Extended[m] = 1;
        return 0;
    }

    /// <summary>sub_86BA20 "LuaSetTalismanMissionData" (-, mission, kind, contents, NPC, theme, value): kind 13.</summary>
    private int LuaSetTalismanMissionData(LuaArgs args)
    {
        QuestScriptBlock block = Block;
        ArgNum(args, 1);
        byte m = (byte)(int)ArgNum(args, 2);
        block.MissionIndex[m] = m;
        block.MissionKind[m] = ArgInt(args, 3);
        block.Contents[m] = ArgStr(args, 4);
        block.MissionNpc[m] = ArgStr(args, 5);
        block.TalismanTheme[m] = ArgStr(args, 6);
        block.Mission1CD4[m] = ArgInt(args, 7);
        return 0;
    }

    /// <summary>sub_86BB20 "LuaSetDivideType".</summary>
    private int LuaSetDivideType(LuaArgs args)
    {
        Block.DivideType = (byte)ArgInt(args, 1);
        return 0;
    }

    /// <summary>sub_86BB80 "LuaSetDialLogMissionData" (-, mission, kind, contents, talk count, talks...): kind 6.</summary>
    private int LuaSetDialLogMissionData(LuaArgs args)
    {
        ArgNum(args, 1);
        int m = ArgInt(args, 2);
        int nKind = ArgInt(args, 3);
        string? contents = ArgStr(args, 4);
        int nTalks = ArgInt(args, 5);
        QuestScriptBlock block = Block;
        for (int i = 0; i < nTalks; ++i)
            block.Talk[m, i] = ArgStr(args, i + 6);
        block.MissionIndex[m] = (byte)m;
        block.MissionKind[m] = nKind;
        block.Contents[m] = contents;
        return 0;
    }

    /// <summary>
    /// sub_86BC80 "LuaSetKillPlayerMissionData" (-, mission, kind, contents, -, NPC, value, flag
    /// count, flags..., set value, value, count, BYTEs...): kind 12.
    /// </summary>
    private int LuaSetKillPlayerMissionData(LuaArgs args)
    {
        ArgNum(args, 1);
        byte m = (byte)(int)ArgNum(args, 2);
        int nKind = ArgInt(args, 3);
        string? contents = ArgStr(args, 4);
        ArgNum(args, 5);
        string? npc = ArgStr(args, 6);
        int nValue = ArgInt(args, 7);
        int nFlags = ArgInt(args, 8);
        uint dwFlags = 0;
        for (int i = 0; i < nFlags; ++i)
            dwFlags |= ArgI64(args, i + 9);
        QuestScriptBlock block = Block;
        block.KillPlayerFlags[m] = dwFlags;
        ushort wSet = (ushort)ArgInt(args, nFlags + 9);
        int n820 = ArgInt(args, nFlags + 10);
        int nCount = ArgInt(args, nFlags + 11);
        for (int i = 0; i < nCount; ++i)
        {
            double d = ArgNum(args, i + nFlags + 12);
            block.KillPlayer[m, i] = (byte)(int)d;
        }
        block.KillPlayerCount[m] = nCount;
        block.MissionIndex[m] = m;
        block.MissionKind[m] = nKind;
        block.MissionNpc[m] = npc;
        block.Contents[m] = contents;
        block.Mission17A0[m] = nValue;
        block.KillPlayer820[m] = n820;
        block.KillPlayerSet = wSet;
        return 0;
    }

    /// <summary>
    /// sub_86BF20 "LuaSetCollectionItemMissionData" (-, mission, kind, contents, monster count,
    /// NPC, -, item need, item, (monster, drop ratio)...): kind 1.
    /// </summary>
    private int LuaSetCollectionItemMissionData(LuaArgs args)
    {
        ArgNum(args, 1);
        byte m = (byte)(int)ArgNum(args, 2);
        int nKind = ArgInt(args, 3);
        string? contents = ArgStr(args, 4);
        int nCount = ArgInt(args, 5);
        string? npc = ArgStr(args, 6);
        ArgNum(args, 7);
        int nNeed = ArgInt(args, 8);
        string? item = ArgStr(args, 9);
        QuestScriptBlock block = Block;
        for (int i = 0, nArg = 11; i < nCount; ++i, nArg += 2)
        {
            block.DropMonster[m, i] = ArgStr(args, nArg - 1);
            double d = ArgNum(args, nArg);
            block.DropRatio[m, i] = (float)d;
        }
        block.MissionIndex[m] = m;
        block.MissionKind[m] = nKind;
        block.MissionNpc[m] = npc;
        block.Contents[m] = contents;
        block.ItemNeed[m] = nNeed;
        block.MonsterCount[m] = nCount;
        block.ItemCodeName[m] = item;
        return 0;
    }

    /// <summary>
    /// sub_86C0F0 "LuaSetMissionData" (-, mission, kind, contents, count, monster, four values):
    /// kind 2 with one monster.
    /// </summary>
    private int LuaSetMissionData(LuaArgs args)
    {
        ArgNum(args, 1);
        byte m = (byte)(int)ArgNum(args, 2);
        int nKind = ArgInt(args, 3);
        string? contents = ArgStr(args, 4);
        int nCount = ArgInt(args, 5);
        string? monster = ArgStr(args, 6);
        int n1780 = ArgInt(args, 7);
        int n880 = ArgInt(args, 8);
        int n17A0 = ArgInt(args, 9);
        double d17C0 = ArgNum(args, 10);
        QuestScriptBlock block = Block;
        block.MissionIndex[m] = m;
        block.MonsterCount[m] = nCount;
        block.MissionKind[m] = nKind;
        block.Contents[m] = contents;
        block.Monster[m, 0] = monster;
        block.Mission1780[m] = n1780;
        block.Monster880[m, 0] = n880;
        block.Mission17A0[m] = n17A0;
        block.Mission17C0[m] = (int)d17C0;
        return 0;
    }

    /// <summary>sub_86C2A0 "LuaSetMissionCompleteNum".</summary>
    private int LuaSetMissionCompleteNum(LuaArgs args)
    {
        Block.RewardIndexCount = ArgInt(args, 1);
        return 0;
    }

    /// <summary>
    /// sub_86C2E0 "LuaSetAchievedItem" (count, value, value, value, (value, item, value)...): the
    /// argument index of the entries is kept as the original computes it (i + n, n stepping).
    /// </summary>
    private int LuaSetAchievedItem(LuaArgs args)
    {
        int nCount = ArgInt(args, 1);
        int n11C = ArgInt(args, 2);
        int n120 = ArgInt(args, 3);
        double d118 = ArgNum(args, 4);
        QuestScriptBlock block = Block;
        block.AchievedItem11C = n11C;
        block.AchievedItem120 = n120;
        block.AchievedItemCount = nCount;
        block.AchievedItem118 = (int)d118;
        int nArg = 5;
        for (int i = 0; i < nCount; ++i)
        {
            int nA = ArgInt(args, i + nArg);
            ++nArg;
            string? item = ArgStr(args, i + nArg);
            ++nArg;
            double dB = ArgNum(args, i + nArg);
            block.AchievedItemsA[i] = nA;
            block.AchievedItems[i].CodeName = item;
            block.AchievedItemsB[i] = (int)dB;
        }
        return 0;
    }

    /// <summary>sub_86C430 "LuaQuestInsertNpc" (count, NPC code names...): the menu NPC index starts again.</summary>
    private int LuaQuestInsertNpc(LuaArgs args)
    {
        int nCount = ArgInt(args, 1);
        QuestScriptBlock block = Block;
        block.NpcCount = nCount;
        block.MenuNpc = 0;
        for (int i = 0; i < nCount; ++i)
            block.Npcs[i] = ArgStr(args, i + 2);
        return 0;
    }

    // The BASIC_MENUSTRING_* keys of InsertQuestMenuStringList and their menu slots.
    private static readonly (string Name, int Slot)[] s_aMenuKey =
    [
        ("BASIC_MENUSTRING_GREETING", 8),
        ("BASIC_MENUSTRING_REQUEST_ACCEPT_QUEST", 0),
        ("BASIC_MENUSTRING_AT_ACCEPT", 1),
        ("BASIC_MENUSTRING_AT_DENY", 2),
        ("BASIC_MENUSTRING_NOT_ACHIEVED", 3),
        ("BASIC_MENUSTRING_INVENTORY_FULL", 6),
        ("BASIC_MENUSTRING_ACHIEVED", 4),
        ("BASIC_MENUSTRING_ACHIEVED_NOW", 9),
        ("BASIC_MENUSTRING_NOT_ACHIEVED2", 5),
        ("BASIC_MENUSTRING_CONTENT_STRING", 7),
        ("BASIC_MENUSTRING_ABORT_BY_LEVELUP", 10),
        ("BASIC_MENUSTRING_COUNT_LIMIT", 11),
        ("BASIC_MENUSTRING_TIME_LIMIT_AUTO_ABORT", 12),
        ("BASIC_MENUSTRING_MIDDLE_ACHIEVED", 13),
        ("BASIC_MENUSTRING_ACCEPT_AFTER_ONE_CLEAR", 14),
        ("BASIC_MENUSTRING_NOT_PARTY", 15),
    ];

    /// <summary>
    /// sub_86C4B0 "InsertQuestMenuStringList" (-, count, (key, text)...): the texts of the next
    /// quest NPC by their BASIC_MENUSTRING_* keys; a matched key reads its text argument again.
    /// Past the fifth NPC the texts are not stored.
    /// </summary>
    private int InsertQuestMenuStringList(LuaArgs args)
    {
        int nNpc = Block.MenuNpc;
        ArgStr(args, 1);
        int nCount = ArgInt(args, 2);
        int nArg = 3;
        for (int i = 0; i < nCount; ++i)
        {
            string? key = ArgStr(args, i + nArg);
            ++nArg;
            foreach ((string name, int nSlot) in s_aMenuKey)
            {
                if (nNpc < 5 && IsKey(name, key))
                    Block.Menu[nNpc, nSlot] = ArgStr(args, i + nArg);
            }
        }
        ++Block.MenuNpc;
        return 0;
    }

    // The keys of LuaInsertQuestFunctionStringList: their index is the slot of the function name.
    private static readonly string[] s_aFunctionKey =
        ["CONVERSATION_SINGLE", "ABORTQUEST", "ENDQUEST", "RESTARTQUEST", "STARTQUEST", "UNIQUE_DEAD"];

    /// <summary>sub_86D090 "LuaInsertQuestFunctionStringList" (count, (key, function name)...).</summary>
    private int LuaInsertQuestFunctionStringList(LuaArgs args)
    {
        int nCount = ArgInt(args, 1);
        Block.ScriptFunctionCount = nCount;
        int nArg = 2;
        for (int i = 0; i < nCount; ++i)
        {
            string? key = ArgStr(args, i + nArg);
            ++nArg;
            for (int k = 0; k < s_aFunctionKey.Length; ++k)
            {
                if (IsKey(s_aFunctionKey[k], key))
                    Block.ScriptFunctions[k] = ArgStr(args, i + nArg);
            }
        }
        return 0;
    }

    /// <summary>sub_86A6D0 "LuaGetQuestID": the block's quest ID (unsigned). 1 result.</summary>
    private int LuaGetQuestID(LuaArgs args)
    {
        args.Push((double)Block.QuestID);
        return 1;
    }

    /// <summary>
    /// sub_86A710 "LuaSetWorldConfig" (quest ID, value, world code name): Set56C of the quest; with
    /// the world of the code name its ID goes into Set570 and is pushed (0 results reported, as the
    /// original); else 0 is pushed and 1 returned.
    /// </summary>
    private int LuaSetWorldConfig(LuaArgs args)
    {
        uint dwQuestID = ArgI64(args, 1);
        int nValue = (int)ArgNum(args, 2);
        string? world = ArgStr(args, 3);
        if (FindQuestByID(dwQuestID) is not { } quest)
        {
            args.Push(0.0);
            return 1;
        }
        quest.By56C = (byte)nValue;
        if (Game.RefData.GameWorldsByCodeName.GetValueOrDefault(world ?? string.Empty) is not { } refWorld)
        {
            args.Push(0.0);
            return 1;
        }
        quest.Value570 = (ushort)refWorld.ID;
        args.Push((double)unchecked((uint)refWorld.ID));
        return 0;
    }

    /// <summary>
    /// sub_86A960 "LuaGetNameQuestID" (code name): the quest ID of the code name from the quest
    /// game server (slot 12; the search of g_vecBasicQuest the original runs before is not used,
    /// so it is not done here). 1 result.
    /// </summary>
    private int LuaGetNameQuestID(LuaArgs args)
    {
        string? codeName = ArgStr(args, 1);
        uint dwID = _manager.Server.GetQuestIDByCodeName(codeName ?? string.Empty);
        args.Push((double)dwID);
        return 1;
    }

    /// <summary>
    /// sub_8703A0 "LuaSetupCompleteProviso" (quest ID, exp): a new reward block with the exp is
    /// added to the quest (sub_9286E0: the reward key set, the reward added under it).
    /// </summary>
    private int LuaSetupCompleteProviso(LuaArgs args)
    {
        uint dwQuestID = ArgI64(args, 1);
        double dExp = ArgNum(args, 2);
        if (FindQuestByID(dwQuestID) is not { } quest)
            return 0;
        Basic.QuestReward reward = new() { Exp = (int)dExp };
        quest.SetRewardKey(reward);
        quest.Rewards.TryAdd(quest.RewardKey, reward);
        return 0;
    }

    /// <summary>sub_870530 "LuaSetDisableQuest" (value): the block's +0xBC (the quest's +0x304).</summary>
    private int LuaSetDisableQuest(LuaArgs args)
    {
        Block.DisableQuest = ArgI64(args, 1);
        return 0;
    }
}
