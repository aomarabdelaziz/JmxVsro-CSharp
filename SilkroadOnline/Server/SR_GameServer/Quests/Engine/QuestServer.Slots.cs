using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Scripting;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.BSNet;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Engine;

// The slots of Quest::CGameServer that act on the world, the objects and the items
// (QuestGameServer.cpp: 5, 7, 8, 18, 20, 26, 27, 29 .. 32, 34, 42 .. 50).
public sealed partial class QuestServer
{
    /// <summary>The opcode of SendNoticeToShard (CGame::SendNoticeToShard, Game.cpp): 0x7808 {0x300C, 0x0C07, BYTE, text}.</summary>
    public const ushort NoticeSubOpcode = 0x300C;
    /// <summary>The type WORD of SendNoticeToShard.</summary>
    public const ushort NoticeType = 0x0C07;

    /// <summary>
    /// Slot 5 (Quest::CGameServer::SpawnMonster): the reference object of <paramref name="nRefObjID"/>
    /// must be 1-1-2-2 by the TypeID masks for kind 0, TypeID_Is1_2_1 for kind 1 and a summonable
    /// COS (1-1-2-3) with an owner for kind 2 (other kinds are not checked); the world of the low
    /// WORD of <paramref name="dwWorldInstance"/> must exist and the region of the place be loaded
    /// and enterable; a place without a cell is resolved (none: null). The angle is in degrees
    /// (its WORD); the tactics of <paramref name="dwTacticsID"/>; a kind 2 spawn has the owner (not a
    /// player: asserted, null). CGameWorldMgr::SpawnMonster with the flags' low nibble as the kind
    /// and the unique notice on.
    /// </summary>
    /// <remarks>
    /// The original returns the object as an int; null here for its 0. A world ID without a world
    /// spawns nothing (the original reads through NULL).
    /// </remarks>
    public NpcObject? SpawnMonster(uint dwWorldInstance, byte byKind, int nRefObjID, uint dwTacticsID, NavPlace place,
                                   uint dwAngle, float fRadius, GameObject? owner, byte byFlags)
    {
        if (_game.RefData.FindRefObj(nRefObjID) is not RefObjChar refChar)
            return null;
        ushort wTypeID = refChar.TypeID;
        if (byKind == 0)
        {
            if ((wTypeID & 0x02) == 0 || (wTypeID & 0x1C) != 0x04 || (wTypeID & 0x60) != 0x40 || (wTypeID & 0x780) != 0x100)
                return null;
        }
        else if (byKind == 1)
        {
            // TypeID_Is1_2_1 (sub_489410, bit 1 set).
            if (!RefTypeID.Is(wTypeID, 1, 1, 2, 1))
                return null;
        }
        else if (byKind == 2)
        {
            if (!RefTypeID.Is(wTypeID, 1, 1, 2, 3) || owner == null)
                return null;
        }

        GameWorld? world = _game.Worlds.FindWorld(unchecked((ushort)dwWorldInstance));
        if (world == null)
            return null;
        if (world.WorldMap?.FindRegion(place.Region.Value) is not { CanEnterFlag: true })
            return null;
        if (place.Cell == null)
        {
            _game.Map.Navigation.ResolveCell(ref place);
            if (place.Cell == null)
                return null;
        }
        RefTactics? tactics = _game.Services.RefData.Tactics.GetValueOrDefault(dwTacticsID);
        float fAngle = (float)((ushort)dwAngle * RadiansPerDegree);
        PlayerCharacter? spawnOwner = null;
        if (byKind == 2)
        {
            if (owner is not PlayerCharacter pc)
            {
                Diagnostics.AssertFail("Quest::CGameServer::SpawnMonster: the owner is not a player");
                return null;
            }
            spawnOwner = pc;
        }
        return _game.SpawnMonster(place, unchecked((ushort)dwWorldInstance), (ushort)(dwWorldInstance >> 16), refChar, null, tactics,
                                  fAngle, fRadius, (byte)(byFlags & 0x0F), out _, true, spawnOwner);
    }

    private const double RadiansPerDegree = (double)(float)(Math.PI / 180.0);

    /// <summary>
    /// IsNPCOfCodeName: an NPC (1-1-2-2) whose code name equals the name (CompareStringA, ignoring
    /// the case and the kana type).
    /// </summary>
    private static bool IsNpcOfCodeName(GameObject obj, string codeName) =>
        obj is CharacterObject && obj.IsNpcNpc &&
        string.Compare(obj.QuestCodeName, codeName, System.Globalization.CultureInfo.CurrentCulture,
                       System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreKanaType) == 0;

    /// <summary>
    /// Slot 7 (FindNPCByCodeName): the first NPC of the code name among the characters of the game.
    /// </summary>
    /// <remarks>
    /// The original walks its list of characters (CClassLink&lt;CGObjChar&gt;); the port walks the
    /// objects of the game, so with several NPCs of the name the first one may differ.
    /// </remarks>
    public CharacterObject? FindNPCByCodeName(string? codeName)
    {
        if (codeName == null)
            return null;
        foreach (GameObject obj in _game.QuestObjects)
        {
            if (IsNpcOfCodeName(obj, codeName))
                return (CharacterObject)obj;
        }
        return null;
    }

    /// <summary>Slot 8 (FindNPCsByCodeName): the list emptied, then every NPC of the code name; their count.</summary>
    public int FindNPCsByCodeName(string codeName, List<CharacterObject> npcs)
    {
        npcs.Clear();
        foreach (GameObject obj in _game.QuestObjects)
        {
            if (IsNpcOfCodeName(obj, codeName))
                npcs.Add((CharacterObject)obj);
        }
        return npcs.Count;
    }

    // InquireItem / DelItem of QuestGameServer.cpp: slot 137 (InquireSameItem kind 0 with the DB
    // flag) and slot 140 (DelItem_EXT kind 0, no answer) of a player; a WORD 1 is the success.

    private int InquireItem(PlayerCharacter pc, string codeName, int nKind, int nSlot) =>
        pc.InquireSameItem(_game, 0, codeName, nKind, nSlot, true);

    private bool DelItem(PlayerCharacter pc, int nSlot, int nCount, int nCheck)
    {
        pc.DelItemExt(_game, 0, unchecked((byte)nSlot), nCount, out ushort wResult, 0, (uint)nCheck);
        return wResult == 1;
    }

    /// <summary>
    /// Slot 18 (DelItems): mode 0 .. 3 to slots 47 .. 50; 0 for another mode. The counts out are
    /// what each mode gives back.
    /// </summary>
    public int DelItems(PlayerCharacter pc, IReadOnlyList<string> items, ref int nCount, int nMode, out int nOut1, out int nOut2, bool bCheckOnly)
    {
        switch (nMode)
        {
            case 0: return DelItemsMode0(pc, items, ref nCount, out nOut1, out nOut2, bCheckOnly);
            case 1: return DelItemsMode1(pc, items, out nOut1, out nOut2, bCheckOnly);
            case 2: return DelItemsMode2(pc, items, out nOut1, out nOut2, bCheckOnly);
            case 3: return DelItemsMode3(pc, items, ref nCount, out nOut1, out nOut2, bCheckOnly);
            default:
                nOut1 = 0;
                nOut2 = 0;
                return 0;
        }
    }

    /// <summary>One pass of slot 47: the count from the stacks of the item in turn.</summary>
    private bool DelItemsMode0Pass(PlayerCharacter pc, string item, int nCount, int nCheck)
    {
        while (nCount > 0)
        {
            int nStack = InquireItem(pc, item, 1, -1);
            if (nStack == 0)
                return false;
            int nSlot = InquireItem(pc, item, 0, -1);
            if (nStack >= nCount)
                return DelItem(pc, nSlot, nCount, nCheck);
            if (!DelItem(pc, nSlot, nStack, nCheck))
                return false;
            nCount -= nStack;
        }
        return true;
    }

    /// <summary>
    /// Slot 47 (DelItemsMode0): one item only (another count asserts, then the first is used): the
    /// count checked, then (unless only checked) removed; out 1 is the count.
    /// </summary>
    public int DelItemsMode0(PlayerCharacter pc, IReadOnlyList<string> items, ref int nCount, out int nOut1, out int nOut2, bool bCheckOnly)
    {
        nOut1 = 0;
        nOut2 = 0;
        if (items.Count == 0)
            return 1;
        if (items.Count != 1)
            Diagnostics.AssertFail("Quest::CGameServer::DelItemsMode0: more than one item");
        if (!DelItemsMode0Pass(pc, items[0], nCount, 1))
            return 0;
        if (bCheckOnly)
            return 1;
        if (!DelItemsMode0Pass(pc, items[0], nCount, 0))
            return 0;
        nOut1 = nCount;
        return 1;
    }

    /// <summary>
    /// Slot 48 (DelItemsMode1): every stack of every item checked, then (unless only checked)
    /// removed; out 1 is the count removed.
    /// </summary>
    public int DelItemsMode1(PlayerCharacter pc, IReadOnlyList<string> items, out int nOut1, out int nOut2, bool bCheckOnly)
    {
        nOut1 = 0;
        nOut2 = 0;
        if (items.Count == 0)
            return 1;
        for (int i = 0; i < items.Count; ++i)
        {
            int nHave = InquireItem(pc, items[i], 2, -1);
            while (nHave > 0)
            {
                int nStack = InquireItem(pc, items[i], 1, -1);
                if (nStack == 0)
                    break;
                int nSlot = InquireItem(pc, items[i], 0, -1);
                if (!DelItem(pc, nSlot, nStack, 1))
                    return 0;
                nHave -= nStack;
            }
        }
        if (bCheckOnly)
            return 1;
        for (int i = 0; i < items.Count; ++i)
        {
            for (;;)
            {
                int nStack = InquireItem(pc, items[i], 1, -1);
                if (nStack == 0)
                    break;
                int nSlot = InquireItem(pc, items[i], 0, -1);
                if (!DelItem(pc, nSlot, nStack, 0))
                    return 0;
                nOut1 += nStack;
            }
        }
        return 1;
    }

    /// <summary>
    /// Slot 49 (DelItemsMode2): at most 10 items (more: 0); every stack checked (the smallest count
    /// of an item kept, from 1000), then removed; out 2 is that smallest count (at most 1), out 1
    /// the sum of what each item had over it.
    /// </summary>
    public int DelItemsMode2(PlayerCharacter pc, IReadOnlyList<string> items, out int nOut1, out int nOut2, bool bCheckOnly)
    {
        nOut1 = 0;
        nOut2 = 0;
        if (items.Count == 0)
            return 1;
        if (items.Count > 10)
            return 0;
        int nMin = 1000;
        Span<int> anRemoved = stackalloc int[10];
        for (int i = 0; i < items.Count; ++i)
        {
            int nHave = InquireItem(pc, items[i], 2, -1);
            int nRemoved = 0;
            while (nHave > 0)
            {
                int nStack = InquireItem(pc, items[i], 1, -1);
                if (nStack == 0)
                    break;
                int nSlot = InquireItem(pc, items[i], 0, -1);
                if (!DelItem(pc, nSlot, nStack, 1))
                    return 0;
                anRemoved[i] += nStack;
                nRemoved += nStack;
                nHave -= nStack;
            }
            if (nRemoved < nMin)
                nMin = nRemoved;
        }
        if (bCheckOnly)
            return 1;
        for (int i = 0; i < items.Count; ++i)
        {
            for (;;)
            {
                int nStack = InquireItem(pc, items[i], 1, -1);
                if (nStack == 0)
                    break;
                int nSlot = InquireItem(pc, items[i], 0, -1);
                if (!DelItem(pc, nSlot, nStack, 0))
                    return 0;
            }
        }
        if (nMin > 1)
            nMin = 1;
        nOut2 = nMin;
        for (int i = 0; i < items.Count; ++i)
        {
            if (anRemoved[i] > nMin)
                nOut1 += anRemoved[i] - nMin;
        }
        return 1;
    }

    /// <summary>One pass of slot 50: the count from the items in turn, each up to what it has, slot by slot.</summary>
    private bool DelItemsMode3Pass(PlayerCharacter pc, IReadOnlyList<string> items, int nCount, int nCheck)
    {
        for (int i = 0; i < items.Count; ++i)
        {
            if (nCount <= 0)
                break;
            string item = items[i];
            int nHave = InquireItem(pc, item, 2, -1);
            if (nHave == 0)
                continue;
            int nTake = nCount >= nHave ? nHave : nCount;
            int nSlot = 0;
            while (nTake > 0)
            {
                int nStack = InquireItem(pc, item, 1, nSlot);
                if (nStack == 0)
                    break;
                nSlot = InquireItem(pc, item, 0, nSlot);
                if (nTake > nStack)
                {
                    if (!DelItem(pc, nSlot, nStack, nCheck))
                        return false;
                    nTake -= nStack;
                }
                else
                {
                    if (!DelItem(pc, nSlot, nTake, nCheck))
                        return false;
                    nTake = 0;
                }
            }
            nCount = nCount > nHave ? nCount - nHave : 0;
        }
        return true;
    }

    /// <summary>Slot 50 (DelItemsMode3): the count over the items in turn, checked, then (unless only checked) removed.</summary>
    public int DelItemsMode3(PlayerCharacter pc, IReadOnlyList<string> items, ref int nCount, out int nOut1, out int nOut2, bool bCheckOnly)
    {
        nOut1 = 0;
        nOut2 = 0;
        if (items.Count == 0)
            return 1;
        if (!DelItemsMode3Pass(pc, items, nCount, 1))
            return 0;
        if (!bCheckOnly && !DelItemsMode3Pass(pc, items, nCount, 0))
            return 0;
        return 1;
    }

    /// <summary>
    /// Slot 20 (IsInRange): RegionID::GetOffset between the places; true when the distance is not
    /// above <paramref name="dwDistance"/>.
    /// </summary>
    public static bool IsInRange(in NavPlace place1, in NavPlace place2, uint dwDistance)
    {
        System.Numerics.Vector3 offset = RegionId.Offset(place1.Position, place1.Region, place2.Position, place2.Region);
        float fLengthSq = offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
        return dwDistance >= Math.Sqrt(fLengthSq);
    }

    /// <summary>
    /// Slot 26 (RemoveAllItems): every stack of the item removed from the player of the JID (0
    /// without him); 1 when he had none or all are gone, 0 when a removal fails.
    /// </summary>
    public int RemoveAllItems(uint dwJID, string item)
    {
        if (_game.FindPlayerByJID(dwJID) is not { } pc)
            return 0;
        int nCount = InquireItem(pc, item, 2, -1);
        if (nCount <= 0)
            return 1;
        for (;;)
        {
            int nStack = InquireItem(pc, item, 1, -1);
            int nSlot = InquireItem(pc, item, 0, -1);
            if (!DelItem(pc, nSlot, nStack, 0))
                return 0;
            nCount -= nStack;
            if (nCount <= 0)
                return 1;
        }
    }

    /// <summary>Slot 27 (GetPlaceByJID): the place of the player of the JID; false without him.</summary>
    public bool GetPlaceByJID(uint dwJID, out NavPlace place)
    {
        if (_game.FindPlayerByJID(dwJID) is not { } pc)
        {
            place = default;
            return false;
        }
        place = pc.Place;
        return true;
    }

    /// <summary>
    /// Slot 29 (CreateInstanceWorld): the player of the request's JID (the first DWORD of the
    /// parameters; asserted without him: false) asks CGameWorldMgr::CreateInstanceWorld for the
    /// world / layer of the request; true when it answers 1.
    /// </summary>
    public bool CreateInstanceWorld(QuestWorldRequest request)
    {
        if (_game.FindPlayerByJID(request.Param.Dw0) is not { } pc)
        {
            Diagnostics.AssertFail("Quest::CGameServer::CreateInstanceWorld: no player");
            return false;
        }
        return _game.Worlds.CreateInstanceWorld(_game, pc, GameWorldManager.MakeKey(request.WorldID, request.Layer), request.Param) == 1;
    }

    /// <summary>Slot 30 (GameWorldMgrSub5F75F0): CGameWorldMgr::Sub5F75F0 of the world / layer key.</summary>
    public byte GameWorldMgrSub5F75F0(uint dwKey) => _game.Worlds.RequestLayerJob(_game, dwKey);

    /// <summary>
    /// Slot 31 (LeaveWorld): every object of the list leaves its world (CGameWorldMgr::LeaveWorld);
    /// a missing one or one that is not a player is asserted.
    /// </summary>
    /// <remarks>CGameWorldMgr::LeaveWorld takes players only; another object asserts and is skipped.</remarks>
    public void LeaveWorld(IReadOnlyList<CharacterObject?> objects)
    {
        foreach (CharacterObject? obj in objects)
        {
            if (obj == null)
            {
                Diagnostics.AssertFail("Quest::CGameServer::LeaveWorld: no object");
                continue;
            }
            if (obj is not PlayerCharacter pc)
            {
                Diagnostics.AssertFail("Quest::CGameServer::LeaveWorld: not a player");
                continue;
            }
            _game.Worlds.LeaveWorld(pc);
        }
    }

    /// <summary>
    /// Slot 34 (LogChar): CLogBuilder::LogChar of the object when it is a player of the game; else
    /// "To save quest log, target entity is not PC!!" (0x2000000).
    /// </summary>
    public void LogChar(GameObject? obj, byte byOperation, uint dw10, uint dw14, string? desc = null)
    {
        if (obj == null || _game.FindObject(obj.GameID) is not PlayerCharacter pc)
        {
            Log(0x2000000, "To save quest log, target entity is not PC!!");
            return;
        }
        _game.Services.Log.LogChar(desc, pc, byOperation, dw10, dw14);
    }

    /// <summary>
    /// Slot 42 (SendNoticeToShard, CGame::SendNoticeToShard): 0x7808 {0x300C, 0x0C07, BYTE, text} to
    /// the shard manager.
    /// </summary>
    public bool SendNoticeToShard(string text, byte byValue)
    {
        Msg msg = new(Game.MsgShardNotice);
        msg.WriteUInt16(NoticeSubOpcode).WriteUInt16(NoticeType).WriteByte(byValue).WriteString(text);
        return _game.ShardManagerSender(msg);
    }

    /// <summary>
    /// Slot 43 (GetAIOfCodeName): the tactics ID of CGameAI::FindForRef for the reference object of
    /// the code name (<paramref name="byArg"/> the flag); without one asserted, 0.
    /// </summary>
    public uint GetAIOfCodeName(string codeName, byte byArg)
    {
        if (_game.RefData.FindRefObjByCodeName(codeName) is { } refObj &&
            _game.AI.FindForRef(refObj, byArg != 0) is { } tactics)
            return tactics.TacticsID;
        Diagnostics.AssertFail("Quest::CGameServer::GetAIOfCodeName: " + codeName);
        return 0;
    }

    /// <summary>
    /// Slot 32 (CreateNPCByCodeName, QuestGameServer.cpp:527): a record of table 27 (_STRUCT)
    /// with the ID of the reference object of the code name made into an object by
    /// CGObjFactory::CreateNPC (flag 1) in the world / layer <paramref name="dwPlace"/>; it is not
    /// in the world yet (the callers enter it, <see cref="Game.EnterQuestStruct"/>). Null without
    /// the reference object or when the factory fails.
    /// </summary>
    /// <remarks>
    /// The test of the shard DB table 27 has no counterpart (the record is made directly, as
    /// <see cref="Game.CreatePortal"/>). The factory of the C# game makes the structures (TypeID
    /// 4-1 / 4-2) of a _STRUCT record; another TypeID is asserted and null. The original returns
    /// the structure as a CGObjChar.
    /// </remarks>
    public StructObject? CreateNPCByCodeName(string codeName, uint dwPlace)
    {
        if (_game.RefData.FindRefObjByCodeName(codeName) is not { } refObj)
            return null;
        if (refObj.ID == 0)
            Diagnostics.AssertFail("Quest::CGameServer::CreateNPCByCodeName: RefObjID 0");
        return _game.CreateQuestStruct(refObj, dwPlace);
    }

    /// <summary>
    /// Slot 44 (GetRandomRow9C0, QuestGameServer.cpp:641): the ID of
    /// <see cref="ReferenceData.PickTrapMonster"/> of the key with this server's rand(), 0 without
    /// one.
    /// </summary>
    public uint GetRandomRow9C0(string key) =>
        _game.RefData.PickTrapMonster(key, Rand) is { } row ? unchecked((uint)row.ID) : 0;

    /// <summary>
    /// Slot 45 (GetRandomRowByKind, QuestGameServer.cpp:650): the ID of
    /// <see cref="ReferenceData.PickEventItem"/> with this server's rand(), 0 without one.
    /// </summary>
    public uint GetRandomRowByKind(int nKey, byte byKind) =>
        _game.RefData.PickEventItem(nKey, byKind, Rand) is { } row ? unchecked((uint)row.ID) : 0;

    /// <summary>
    /// Slot 46 (GetRandomRowNameByKind, QuestGameServer.cpp:659): the code name (CodeName128) of
    /// <see cref="ReferenceData.PickEventItem"/> with this server's rand(), "" without one.
    /// </summary>
    public string GetRandomRowNameByKind(int nKey, byte byKind) =>
        _game.RefData.PickEventItem(nKey, byKind, Rand) is { } row ? row.CodeName128 : string.Empty;
}
