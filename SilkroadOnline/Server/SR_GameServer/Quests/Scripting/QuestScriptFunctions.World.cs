using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.Lua;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Scripting;

// The quest script functions of the instance scripts (QuestBase.cpp, C126 / C129 / C136): the
// world layer values, the spawns, the instance users and the event handlers.
internal sealed partial class QuestScriptFunctions
{
    /// <summary>
    /// sub_86DC30 "LuaGoInstanceDungeonInQuest" (quest ID): the world request of the script data
    /// (LuaSetInstanceWorldConfig) sent (Quest::CGameServer::CreateInstanceWorld; the quest search
    /// has no use). 0 results.
    /// </summary>
    private int LuaGoInstanceDungeonInQuest(LuaArgs args)
    {
        double dID = ArgNum(args, 1);
        FindQuestByID(unchecked((uint)(long)dID));
        _manager.Server.CreateInstanceWorld(Data.WorldRequest);
        return 0;
    }

    /// <summary>sub_86E4A0 "LuaEventRegister": a COnSetupQuest added to event 17 of the global handlers (no list). 0 results.</summary>
    private int LuaEventRegister(LuaArgs args)
    {
        Game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new COnSetupQuest(_manager));
        return 0;
    }

    /// <summary>
    /// sub_86E5F0 "LuaFixEventRegister" (quest ID, kind; C136): the quest data of the ID is asked
    /// (not read), then by the kind a new handler added to the player's handlers (slot 181; COnUpdate:
    /// the world layer handlers, slot 182) without a list: 1 COnEnterWorld (kind 0, event 3), 2
    /// COnInstanceInvitaionAnswered (1, 24), 3 COnUpdate (0, 19), 4 COnLeaveWorld (0, 4), 5
    /// COnEventZoneEntered (1, 25); another kind adds nothing. 0 results.
    /// </summary>
    /// <remarks>Outside a layer the world layer handlers are missing (the original crashes): nothing is added.</remarks>
    private int LuaFixEventRegister(LuaArgs args)
    {
        uint dwQuestID = ArgI64(args, 1);
        int nKind = ArgInt(args, 2);
        PlayerCharacter pc = Pc(args);
        pc.GetQuestData(dwQuestID);
        switch (nKind)
        {
            case 1:
                pc.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.EnterWorld, new COnEnterWorld(_manager));
                break;
            case 2:
                pc.EventHandlers.AddHandler(GameEvents.KindNotify, GameEvents.BoxOffice, new COnInstanceInvitaionAnswered(_manager));
                break;
            case 3:
                pc.WorldLayerEventHandlers?.AddHandler(GameEvents.KindBefore, GameEvents.LayerUpdate, new COnUpdate(_manager));
                break;
            case 4:
                pc.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.LeaveWorld, new COnLeaveWorld(_manager));
                break;
            case 5:
                pc.EventHandlers.AddHandler(GameEvents.KindNotify, GameEvents.UseTeleport, new COnEventZoneEntered(_manager));
                break;
        }
        return 0;
    }

    /// <summary>sub_86ED20 "LuaIndeonUpdateInitializeData": the seven arguments are read, nothing else. 0 results.</summary>
    private int LuaIndeonUpdateInitializeData(LuaArgs args)
    {
        ArgNum(args, 1);
        for (int i = 2; i <= 7; ++i)
            ArgStr(args, i);
        return 0;
    }

    /// <summary>
    /// sub_86EDA0 "LuaGetQuestStep" / "LuaGetElapsedTime" / "LuaGetNextSpawnObjTime" /
    /// "LuaGetNextEventTime" / "LuaGetLastTime" (name): the low DWORD of the player's world layer
    /// value (unsigned). 1 result.
    /// </summary>
    private int LuaGetQuestStep(LuaArgs args)
    {
        string? name = ArgStr(args, 1);
        args.Push((double)Pc(args).GetWorldLayerDataLow(name ?? string.Empty));
        return 1;
    }

    /// <summary>sub_86EE00 "LuaGetTickCount": Quest::CGameServer slot 10 (unsigned). 1 result.</summary>
    private int LuaGetTickCount(LuaArgs args)
    {
        args.Push((double)_manager.Server.GetTick());
        return 1;
    }

    /// <summary>
    /// sub_86EE50 "LuaSetEventNextTime" / "LuaSetNextSpawnObjTime" / "LuaSetLastTime" /
    /// "LuaSetElapsedTime" (value, name): the low DWORD of the world layer value of the name set
    /// (the high DWORD is kept), then slot 151 with it. 0 results.
    /// </summary>
    private int LuaSetEventNextTime(LuaArgs args)
    {
        uint dwValue = ArgI64(args, 1);
        string? name = ArgStr(args, 2);
        Pc(args).SetWorldLayerDataLow(name ?? string.Empty, dwValue);
        return 0;
    }

    /// <summary>sub_86EEE0 "LuaSetQuestStep" (value, name): as LuaSetEventNextTime with the value truncated to an int. 0 results.</summary>
    private int LuaSetQuestStep(LuaArgs args)
    {
        int nValue = ArgInt(args, 1);
        string? name = ArgStr(args, 2);
        Pc(args).SetWorldLayerDataLow(name ?? string.Empty, unchecked((uint)nValue));
        return 0;
    }

    /// <summary>
    /// sub_86EF50 "LuaMobSpawn" (code name, layer value name, kind, region, x, y, z): a monster of
    /// the code name (Quest::CGameServer slot 5: the player's game world, kind 1, the AI of slot 43
    /// with the kind, the place {region, position}, a random angle of 0 .. 2 pi as a WORD, a random
    /// radius of 90 .. 100, no owner, the kind as the flags). A spawned monster gets a COnDead (kind
    /// 0, event 2), slot 125, and is stored in the low DWORD of the player's world layer value of the
    /// name (slot 151 after it; the high DWORD is kept). Pushes 1 when spawned, else 0. 1 result.
    /// </summary>
    /// <remarks>
    /// Deviation: the layer value keeps the monster's game ID, not its address (the scripts only
    /// pass it back to LuaQuestChk, which looks the object up by it).
    /// </remarks>
    private int LuaMobSpawn(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        string codeName = ArgStr(args, 1) ?? string.Empty;
        string name = ArgStr(args, 2) ?? string.Empty;
        byte byKind = (byte)ArgInt(args, 3);
        ushort wRegionID = (ushort)ArgInt(args, 4);
        System.Numerics.Vector3 pos = new((float)ArgNum(args, 5), (float)ArgNum(args, 6), (float)ArgNum(args, 7));
        float fUnit = (float)(_manager.Server.Rand() / 32767.0);
        float fAngle = (float)(fUnit * (2.0 * Math.PI) + 0.0);
        fUnit = (float)(_manager.Server.Rand() / 32767.0);
        float fRadius = (float)(fUnit * 10.0 + 90.0);
        if (Game.RefData.FindRefObjByCodeName(codeName) is not { } refObj)
        {
            args.Push(0.0);
            return 1;
        }
        long nValue = pc.GetWorldLayerData(name);
        uint dwAI = _manager.Server.GetAIOfCodeName(codeName, byKind);
        NavPlace place = new((RegionId)wRegionID, pos);
        uint dwAngle = (ushort)(int)fAngle;
        uint dwWorld = World.GameWorldManager.MakeKey(pc.WorldID, pc.LayerID);
        NpcObject? mob = _manager.Server.SpawnMonster(dwWorld, 1, refObj.ID, dwAI, place, dwAngle, fRadius, null, byKind);
        int nResult = 0;
        if (mob != null)
        {
            mob.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, new COnDead(_manager));
            mob.SetChangeObjActiveState();
            pc.SetWorldLayerData(name, unchecked((long)(((ulong)nValue & 0xFFFFFFFF00000000UL) | mob.GameID)));
            nResult = 1;
        }
        args.Push((double)nResult);
        return 1;
    }

    /// <summary>
    /// sub_86F500 "LuaForceComplete" (quest ID, status, kill mask, pay step): every user of the
    /// player's instance world with quest data gets the reward key 1, the status, the WORD +6 and
    /// the pay step, and is saved. The status is passed as a BYTE.
    /// </summary>
    private int LuaForceComplete(LuaArgs args)
    {
        uint dwQuestID = ArgI64(args, 1);
        byte byStatus = (byte)ArgInt(args, 2);
        int nMask = ArgInt(args, 3);
        int nPayStep = ArgInt(args, 4);
        foreach (PlayerObject user in UsersOf(Pc(args)))
        {
            if (user is not PlayerCharacter pc || pc.GetQuestData(dwQuestID) is not { } entry)
                continue;
            new BasicQuestData(entry.Data).RewardKey = 1;
            pc.UpdateQuestStatus(Game, dwQuestID, byStatus, true, true);
            BasicQuestData data = new(entry.Data);
            data.W06 = (ushort)nMask;
            data.PayStep = (byte)nPayStep;
            pc.SaveQuestNow(Game, dwQuestID);
        }
        return 0;
    }

    /// <summary>
    /// The users of the object's instance world (GetInstanceWorldUsers), copied before the walk:
    /// the calls of the walk may change the layer's users (the original walks the map itself).
    /// </summary>
    private static PlayerObject[] UsersOf(GameObject obj)
    {
        IReadOnlyDictionary<uint, PlayerObject> users = obj.GetInstanceWorldUsers();
        PlayerObject[] copy = new PlayerObject[users.Count];
        int n = 0;
        foreach (PlayerObject user in users.Values)
            copy[n++] = user;
        return copy;
    }

    /// <summary>
    /// sub_86F680 "LuaCloseInstanceDungeonInQuest": the world / layer of the script's player to
    /// slot 30 of the quest game server (GameWorldMgrSub5F75F0, the result ignored). 0 results.
    /// </summary>
    private int LuaCloseInstanceDungeonInQuest(LuaArgs args)
    {
        _manager.Server.GameWorldMgrSub5F75F0(World.GameWorldManager.MakeKey(Pc(args).WorldID, Pc(args).LayerID));
        return 0;
    }

    /// <summary>
    /// sub_86F6C0 "LuaQuestChk" (quest ID, boss name, text, -, value, value name, state name): the
    /// users of the player's instance world: one without an achievement whose status is not 6 / 4
    /// ends the check with 1; one with no achievement and status 6 / 4 leaves the world
    /// (LeaveWorldReq). When every user is dead (life state 2 / 3), the boss object of the world
    /// layer value of the boss name is killed (SetLifeState 3) unless it is dead already or the
    /// state value is 3 or more; then the value and the state 4 are stored and the text is sent.
    /// 1 result (0 / 1). Argument 4 is read and not used.
    /// </summary>
    /// <remarks>
    /// The layer value of the boss is its game ID (see <see cref="LuaMobSpawn"/>). The original's
    /// SetLifeState (3, 255, 0.0) is the port's SetLifeState (3).
    /// </remarks>
    private int LuaQuestChk(LuaArgs args)
    {
        uint dwQuestID = ArgI64(args, 1);
        string boss = ArgStr(args, 2) ?? string.Empty;
        string? text = ArgStr(args, 3);
        ArgNum(args, 4);
        uint dwValue = ArgI64(args, 5);
        string valueName = ArgStr(args, 6) ?? string.Empty;
        string stateName = ArgStr(args, 7) ?? string.Empty;
        PlayerCharacter pc = Pc(args);
        bool bAllDead = true;
        byte byResult = 0;
        foreach (PlayerObject user in UsersOf(pc))
        {
            if (user is not PlayerCharacter userPc)
                continue;
            byte byStatus = userPc.GetQuestStatus(dwQuestID);
            ushort wCount = userPc.GetQuestAchievementCount(dwQuestID);
            if (userPc.LifeState != 2 && userPc.LifeState != 3)
                bAllDead = false;
            if (wCount != 0)
                continue;
            if (byStatus != 6 && byStatus != 4)
            {
                byResult = 1;
                break;
            }
            userPc.LeaveWorldReq(Game);
        }
        if (bAllDead)
        {
            if (Game.FindObject(pc.GetWorldLayerDataLow(boss)) is CharacterObject bossObj && bossObj.LifeState != 3 &&
                pc.GetWorldLayerDataLow(stateName) < 3)
            {
                bossObj.SetLifeState(3);
                pc.SetWorldLayerDataLow(valueName, dwValue);
                pc.SetWorldLayerDataLow(stateName, 4);
                pc.SendQuestEventMessage(text);
            }
        }
        args.Push((double)byResult);
        return 1;
    }

    /// <summary>
    /// sub_86FF60 "LuaFindCharName" (count, names ...): 1 when the code name of the event's object
    /// is one of the names (Quest::CGameServer::CompareText). 1 result. Deviation: without the
    /// event object (the original calls through NULL) the code name is "".
    /// </summary>
    private int LuaFindCharName(LuaArgs args)
    {
        string codeName = Block.Object?.QuestCodeName ?? string.Empty;
        int nResult = 0;
        int nEnd = ArgInt(args, 1) + 2;
        for (int nArg = 2; nArg < nEnd; ++nArg)
        {
            if (QuestServer.CompareText(codeName, ArgStr(args, nArg) ?? string.Empty) == 0)
            {
                nResult = 1;
                break;
            }
        }
        args.Push((double)nResult);
        return 1;
    }

    /// <summary>
    /// sub_870020 "LuaIndeonAllUserRelease" (quest ID, source, target, state name): the world layer
    /// value of the target gets the one of the source (low DWORDs), the state 3; every user of the
    /// object's instance world with the quest in progress (1 / 7) gets the time limit 0.
    /// Deviation: without the event object (the original calls through NULL) nothing.
    /// </summary>
    private int LuaIndeonAllUserRelease(LuaArgs args)
    {
        uint dwQuestID = ArgI64(args, 1);
        string source = ArgStr(args, 2) ?? string.Empty;
        string target = ArgStr(args, 3) ?? string.Empty;
        string state = ArgStr(args, 4) ?? string.Empty;
        if (Block.Object is not { } obj)
            return 0;
        obj.SetWorldLayerDataLow(state, 3);
        obj.SetWorldLayerDataLow(target, obj.GetWorldLayerDataLow(source));
        foreach (PlayerObject user in UsersOf(obj))
        {
            if (user is PlayerCharacter pc && (pc.GetQuestStatus(dwQuestID) == 1 || pc.GetQuestStatus(dwQuestID) == 7))
                pc.UpdateQuestTimeLimit(Game, dwQuestID, 0, 0, 0);
        }
        return 0;
    }

    /// <summary>0x870180 "LuaIndeonRelease": the player's event handlers cleared (CEventHandlers::Clear).</summary>
    private int LuaIndeonRelease(LuaArgs args)
    {
        Pc(args).EventHandlers.Clear();
        return 0;
    }

    /// <summary>
    /// sub_8701A0 "LuaIndeonInitializeData" (-, flag name, six value names): when the world layer
    /// value of the flag name is 0, the six values are set (0, 0, the tick, 0, 0, 0) and the low
    /// DWORD of the flag becomes 1. Argument 1 is read and not used. The original writes only the
    /// low DWORDs of its 8-byte locals (the high DWORDs are stack values); 0 here.
    /// </summary>
    private int LuaIndeonInitializeData(LuaArgs args)
    {
        PlayerCharacter pc = Pc(args);
        ArgNum(args, 1);
        string flag = ArgStr(args, 2) ?? string.Empty;
        string[] names = new string[6];
        for (int i = 0; i < 6; ++i)
            names[i] = ArgStr(args, 3 + i) ?? string.Empty;
        if (pc.GetWorldLayerDataLow(flag) != 0)
            return 0;
        for (int i = 0; i < 6; ++i)
            pc.SetWorldLayerData(names[i], i == 2 ? _manager.Server.GetTick() : 0L);
        pc.SetWorldLayerDataLow(flag, 1);
        return 0;
    }
}
