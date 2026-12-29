using System.Globalization;
using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Siege;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Siege;

// The answers of the item forge, object, structure, battle record and stone state queries
// (SiegeFortressCommon.cpp: OnQuerySucceeded sub_6232C0 and OnQueryFailed sub_626180, the
// kinds 12 .. 28; AQ_Siege::InsertCollectForgedItemToInventory sub_61CF10; PrepareQueryStruct,
// SpawnQueryStruct, SiegeQuery_Spawn, SiegeQuery_ForgeKind).
public sealed partial class SiegeFortress
{
    // SiegeQuery_ForgeKind: the second kind for an item of TypeID 3-3-3 whose bits 11 .. 15 are 2.
    private static byte ForgeKind(RefObjCommon? refObj, byte byKind, byte byTypeKind)
    {
        ushort wTypeID = refObj?.TypeID ?? 0;
        if (RefTypeID.Is(wTypeID, 0, 3, 3) && (wTypeID & 0xF800) == 0x1000)
            return byTypeKind;
        return byKind;
    }

    // The players' CharID of the answers (SiegeQuery_CharID), 0 without one.
    private static uint CharIDOf(PlayerCharacter? pc) => pc?.CharID ?? 0;

    /// <summary>
    /// The kinds 12 .. 28 of sub_6232C0 (OnQuerySucceeded); false for another kind.
    /// </summary>
    /// <remarks>
    /// ITEM_FORGE_ADD: the forge joins the list, the guild pays the GP (high DWORD of the value;
    /// SendGatheredSPChange reason 4, a refusal asserts), the player the gold (low DWORD, reason
    /// 0x12) and gets {14 / 18, 1, FortressID, ItemRefID, WORD amount, QWORD seconds to the finish};
    /// fortress log 17. ITEM_FORGE_REMOVE: {15 / 19, 1, FortressID, ItemRefID}, log 18, the forge
    /// goes. ITEM_FORGE_COLLECT: the item goes to the player's inventory
    /// (<see cref="InsertCollectForgedItemToInventory"/>), {16 / 20, 1, FortressID, ItemRefID, WORD
    /// count}, log 19, the amount goes down (none left: the forge goes). OBJECT_ADD: the object of
    /// the request spawns at its place (the new ID is the procedure's return value), log 20.
    /// OBJECT_REMOVE: the object goes, {22, 1} and log 22 (21 without a player). STRUCT_ADD: the
    /// structure spawns at its spot, {10, 1, FortressID, spot}, the world's structure info, log 5.
    /// STRUCT_UPDATE: {21, 1, FortressID, spot, WORD state} for the value 21, {12, 1, FortressID,
    /// spot, DWORD HP} with the repair gold and log 7 for 12; a broken structure (State bit 0): the
    /// last type 2 ends the gate war (+0C 0, world slot 10 kind 4), the heart breaks
    /// (<see cref="OnHeartBroken"/>), log 8. STRUCT_REMOVE: the structure goes, {23, 1, DWORD spot},
    /// the world's structure info, log 8. STRUCT_UPGRADE: the old structure is paid for (the GP
    /// Except_1 of its reference, reason 1, and the gold Except_0, reason 0x29) and goes, the new one
    /// spawns like STRUCT_ADD, {11, 1, FortressID, spot, BYTE value}, log 5 (a type 4 / 5 of level 1)
    /// or 6. 24: the battle record leaves the map. 27: the stone state leaves the list. The other
    /// kinds do nothing.
    /// </remarks>
    private bool OnSubQuerySucceeded(Game game, SiegeQueryJob job)
    {
        ReferenceData refData = game.Services.RefData;
        switch (job.Kind)
        {
            case SiegeQueryJob.KindItemForgeAdd:
            {
                if (job.Subject is not InstanceSiegeFortressItemForge forge)
                {
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no forge");
                    return true;
                }
                _itemForges.Add(forge);
                uint dwGold = unchecked((uint)job.Value);
                int nGP = unchecked((int)(job.Value >> 32));
                if (game.Guilds.SendGatheredSPChange(4, GuildID, job.JID, -nGP) != 1)
                {
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: ITEM_FORGE_ADD GP");
                    return true;
                }
                if (job.GetPlayer() is not { } pc)
                    return true;
                pc.OffsetGold(game.Services.Log, -(long)dwGold, 0x12, 1, 0);
                RefObjCommon? refObj = refData.FindRefObj(forge.ItemRefID);
                byte byKind = ForgeKind(refObj, 14, 18);
                long nSeconds = (long)(ToDateTime(forge.FinishDate) - ToDateTime(forge.StartDate)).TotalSeconds;
                if (pc.AllocClientMsg(MsgSiegeAnswer) is { } msg)
                {
                    msg.WriteByte(byKind);
                    msg.WriteByte(1);
                    msg.WriteUInt32(unchecked((uint)forge.FortressID));
                    msg.WriteUInt32(unchecked((uint)forge.ItemRefID));
                    msg.WriteUInt16(unchecked((ushort)forge.Amount));
                    msg.WriteUInt64(unchecked((ulong)nSeconds));
                    pc.SendClientMsg(msg);
                }
                game.Services.Log.LogSiegeFortress(FortressID, refObj?.CodeName128, 17, pc.CharID, unchecked((ushort)forge.Amount), 0);
                return true;
            }
            case SiegeQueryJob.KindItemForgeRemove:
            {
                if (job.Subject is not InstanceSiegeFortressItemForge forge)
                {
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no forge");
                    return true;
                }
                if (job.GetPlayer() is { } pc)
                {
                    RefObjCommon? refObj = refData.FindRefObj(forge.ItemRefID);
                    if (pc.AllocClientMsg(MsgSiegeAnswer) is { } msg)
                    {
                        msg.WriteByte(ForgeKind(refObj, 15, 19));
                        msg.WriteByte(1);
                        msg.WriteUInt32(unchecked((uint)forge.FortressID));
                        msg.WriteUInt32(unchecked((uint)forge.ItemRefID));
                        pc.SendClientMsg(msg);
                    }
                    game.Services.Log.LogSiegeFortress(FortressID, refObj?.CodeName128, 18, pc.CharID, 0, 0);
                }
                RemoveItemForge(forge);
                return true;
            }
            case SiegeQueryJob.KindItemForgeCollect:
            {
                if (job.Subject is not InstanceSiegeFortressItemForge forge)
                {
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no forge");
                    return true;
                }
                if (!InsertCollectForgedItemToInventory(game, job, forge))
                    return true;
                ushort wCount = job.WValue;
                if (job.GetPlayer() is { } pc && refData.FindRefObj(forge.ItemRefID) is { } refObj)
                {
                    if (pc.AllocClientMsg(MsgSiegeAnswer) is { } msg)
                    {
                        msg.WriteByte(ForgeKind(refObj, 16, 20));
                        msg.WriteByte(1);
                        msg.WriteUInt32(unchecked((uint)forge.FortressID));
                        msg.WriteUInt32(unchecked((uint)forge.ItemRefID));
                        msg.WriteUInt16(wCount);
                        pc.SendClientMsg(msg);
                    }
                    game.Services.Log.LogSiegeFortress(FortressID, refObj.CodeName128, 19, pc.CharID, wCount, 0);
                }
                TakeAmount(forge, wCount);
                if (forge.Amount == 0)
                    RemoveItemForge(forge);
                return true;
            }
            case SiegeQueryJob.KindObjectAdd:
                OnObjectAdded(game, job);
                return true;
            case SiegeQueryJob.KindObjectRemove:
            {
                if (job.Subject is not SiegeObject obj)
                {
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no object");
                    return true;
                }
                uint dwID = obj.SiegeObjectID;
                if (dwID == 0)
                    return true;
                if (_objects.Remove(dwID, out SiegeObject? found))
                    found.SetLifeState(3);
                string name = obj.CodeName.Length != 0 ? obj.CodeName : "unknown";
                if (job.GetPlayer() is { } pc)
                {
                    if (pc.AllocClientMsg(MsgSiegeAnswer) is { } msg)
                    {
                        msg.WriteByte(22);
                        msg.WriteByte(1);
                        pc.SendClientMsg(msg);
                    }
                    game.Services.Log.LogSiegeFortress(FortressID, name, 22, pc.CharID, 0, 0);
                }
                else
                {
                    game.Services.Log.LogSiegeFortress(FortressID, name, 21, 0, 0, 0);
                }
                return true;
            }
            case SiegeQueryJob.KindStructAdd:
            {
                if (job.Subject is not SiegeStructRequest request)
                {
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no structure request");
                    return true;
                }
                if (SpawnQueryStruct(game, request, "invalid Add Siege Struct gen position is designated! [{0}, {1:F6}, {2:F6}, {3:F6}]") is not { } obj)
                    return true;
                uint dwCharID = 0;
                if (job.GetPlayer() is { } pc)
                {
                    if (pc.AllocClientMsg(MsgSiegeAnswer) is { } msg)
                    {
                        msg.WriteByte(10);
                        msg.WriteByte(1);
                        msg.WriteUInt32(request.FortressID);
                        msg.WriteUInt32(request.RefEventStructID);
                        pc.SendClientMsg(msg);
                    }
                    dwCharID = pc.CharID;
                }
                game.Worlds.Sub5F8890(game, WorldID | 1u << 16);
                game.Services.Log.LogSiegeFortress(FortressID, obj.CodeName, 5, dwCharID, 0, 0);
                return true;
            }
            case SiegeQueryJob.KindStructUpdate:
                OnStructUpdated(game, job);
                return true;
            case SiegeQueryJob.KindStructRemove:
            {
                if (job.Subject is not SiegeStructObject obj)
                {
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no structure");
                    return true;
                }
                uint dwValue = 0;
                if (_structs.Remove(obj.RefEventStructID, out SiegeStructObject? old))
                {
                    if (old.IsSiegeStruct)
                        dwValue = old.RefEventStructID;
                    old.SetLifeState(3);
                }
                uint dwCharID = 0;
                if (job.GetPlayer() is { } pc)
                {
                    if (pc.AllocClientMsg(MsgSiegeAnswer) is { } msg)
                    {
                        msg.WriteByte(23);
                        msg.WriteByte(1);
                        msg.WriteUInt32(dwValue);
                        pc.SendClientMsg(msg);
                    }
                    dwCharID = pc.CharID;
                }
                game.Worlds.Sub5F8890(game, WorldID);
                game.Services.Log.LogSiegeFortress(FortressID, obj.CodeName, 8, dwCharID, 0, 0);
                return true;
            }
            case SiegeQueryJob.KindStructUpgrade:
                OnStructUpgraded(game, job);
                return true;
            case SiegeQueryJob.Kind24:
            {
                if (job.Subject is not InstanceSiegeFortressBattleRecord battle)
                {
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no battle record");
                    return true;
                }
                if (!_battleRecords.Remove(unchecked((uint)battle.CharID)))
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: battle record " + battle.CharID);
                Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressBattleRecord, battle);
                return true;
            }
            case SiegeQueryJob.Kind27:
            {
                if (job.Subject is not InstanceSiegeFortressStoneState state)
                {
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no stone state");
                    return true;
                }
                _stoneStates.Remove(state);
                Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressStoneState, state);
                return true;
            }
            case SiegeQueryJob.KindItemForgeUpdate:
            case SiegeQueryJob.KindObjectUpdate:
            case SiegeQueryJob.KindBattleRecordAdd:
            case SiegeQueryJob.KindBattleRecordUpdate:
            case SiegeQueryJob.KindStoneStateAdd:
            case SiegeQueryJob.KindStoneStateUpdate:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// The kinds 12 .. 28 of sub_626180 (OnQueryFailed); false for another kind. 12 the forge
    /// record goes back, {14, 2, WORD 2}; 13 {15, ...}; 14 "SIEGE_FORTRESS_ITEM_FORGE: FAILED TO
    /// UPDATE ITEM FORGE STATE: FortressID: %d"; 15 "AQ_Siege::QUERY_SIEGE_ITEM_FORGE_COLLECT
    /// Failed, ret: %d" and {16 / 20, ...}; 16 nothing (the request is dropped); 17 {22, ...}; 19
    /// "AQ_Siege::QUERY_SIEGE_STRUCT_ADD Failed, ret: %d" and {10, ...}; 20 {21, ...} / {12, ...} by
    /// the value; 21 {23, ...}; 22 {11, ...}; 23 the battle record leaves the map (asserted when
    /// missing) and goes back; 26 the stone state leaves the list and goes back; the others nothing.
    /// </summary>
    private bool OnSubQueryFailed(Game game, SiegeQueryJob job)
    {
        switch (job.Kind)
        {
            case SiegeQueryJob.KindItemForgeAdd:
                if (job.Subject is InstanceSiegeFortressItemForge forgeAdd)
                    Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressItemForge, forgeAdd);
                else
                    Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_ITEM_FORGE_ADD: no forge");
                SendFailure(job, 14);
                return true;
            case SiegeQueryJob.KindItemForgeRemove:
                SendFailure(job, 15);
                return true;
            case SiegeQueryJob.KindItemForgeUpdate:
                Diagnostics.Log(0x2000000, $"SIEGE_FORTRESS_ITEM_FORGE: FAILED TO UPDATE ITEM FORGE STATE: FortressID: {Rec.FortressID}");
                return true;
            case SiegeQueryJob.KindItemForgeCollect:
            {
                byte byKind = 16;
                if (job.Subject is InstanceSiegeFortressItemForge forge)
                {
                    if (game.Services.RefData.FindRefObj(forge.ItemRefID) is { } refObj)
                        byKind = ForgeKind(refObj, 16, 20);
                }
                else
                {
                    Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_ITEM_FORGE_COLLECT: no forge");
                }
                Diagnostics.Log(0x1000000, $"AQ_Siege::QUERY_SIEGE_ITEM_FORGE_COLLECT Failed, ret: {job.Result}");
                SendFailure(job, byKind);
                return true;
            }
            case SiegeQueryJob.KindObjectAdd:
                if (job.Subject is not SiegeObjectRequest)
                    Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_OBJECT_ADD: no request");
                return true;
            case SiegeQueryJob.KindObjectRemove:
                SendFailure(job, 22);
                return true;
            case SiegeQueryJob.KindStructAdd:
                if (job.Subject is not SiegeStructRequest)
                    Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_STRUCT_ADD: no request");
                Diagnostics.Log(0x1000000, $"AQ_Siege::QUERY_SIEGE_STRUCT_ADD Failed, ret: {job.Result}");
                SendFailure(job, 10);
                return true;
            case SiegeQueryJob.KindStructUpdate:
                if (job.Value == 21)
                    SendFailure(job, 21);
                else if (job.Value == 12)
                    SendFailure(job, 12);
                return true;
            case SiegeQueryJob.KindStructRemove:
                SendFailure(job, 23);
                return true;
            case SiegeQueryJob.KindStructUpgrade:
                if (job.Subject is not SiegeStructRequest)
                    Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_STRUCT_UPGRADE: no request");
                SendFailure(job, 11);
                return true;
            case SiegeQueryJob.KindBattleRecordAdd:
                if (job.Subject is InstanceSiegeFortressBattleRecord battle)
                {
                    if (!_battleRecords.Remove(unchecked((uint)battle.CharID)))
                        Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_BATTLE_RECORD_ADD: battle record " + battle.CharID);
                    Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressBattleRecord, battle);
                }
                else
                {
                    Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_BATTLE_RECORD_ADD: no battle record");
                }
                return true;
            case SiegeQueryJob.KindStoneStateAdd:
                if (job.Subject is InstanceSiegeFortressStoneState state)
                {
                    _stoneStates.Remove(state);
                    Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressStoneState, state);
                }
                else
                {
                    Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_STONE_STATE_ADD: no stone state");
                }
                return true;
            case SiegeQueryJob.KindObjectUpdate:
            case SiegeQueryJob.Kind24:
            case SiegeQueryJob.KindBattleRecordUpdate:
            case SiegeQueryJob.Kind27:
            case SiegeQueryJob.KindStoneStateUpdate:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// sub_61CF10 (AQ_Siege::InsertCollectForgedItemToInventory): true without the player; an
    /// unknown item asserts and logs "Failed to InsertCollectForgedItemToInventory, RefItemID : %d,
    /// FortressID : %d" (false). The data is the count for a stackable item (TypeID 3-3; above its
    /// max stack: false), else the item's maximum durability; the item that the procedure created
    /// (its ID64, serial and slot: the outputs 2 .. 4) goes to the inventory, else "CSiegeFortress
    /// succeeded but AsyncQueryCompleted() error occurred [AQ_Siege_Type: %d]" (15) and the player
    /// is disconnected (4; false).
    /// </summary>
    private bool InsertCollectForgedItemToInventory(Game game, SiegeQueryJob job, InstanceSiegeFortressItemForge forge)
    {
        if (job.GetPlayer() is not { } pc)
            return true;
        int nItemRefID = forge.ItemRefID;
        ReferenceData refData = game.Services.RefData;
        if (refData.FindRefObj(nItemRefID) is not RefObjItem refItem)
        {
            Diagnostics.AssertFail("AQ_Siege::InsertCollectForgedItemToInventory: item " + nItemRefID);
            Diagnostics.Log(0x2000001, $"Failed to InsertCollectForgedItemToInventory, RefItemID : {nItemRefID}, FortressID : {job.FortressID}");
            return false;
        }
        int nData;
        ushort wTypeID = refItem.TypeID;
        if ((wTypeID & 2) == 0 && (wTypeID & 0x1C) == 0x0C && (wTypeID & 0x60) == 0x60)
        {
            if (!refItem.IsWithinMaxStack(job.WValue))
                return false;
            nData = job.WValue;
        }
        else
        {
            refItem.GetDurabilityRange(out _, out nData);
        }
        if (!pc.Inventory.InsertItemWithCreatedItemInDataBase(refData, game.ItemTable, job.Out2, job.Out3, nItemRefID, job.Out4, nData))
        {
            Diagnostics.Log(0x2000001, $"CSiegeFortress succeeded but AsyncQueryCompleted() error occurred [AQ_Siege_Type: {15}]");
            game.DisconnectPlayer(pc, 4);
            return false;
        }
        return true;
    }

    // QUERY_SIEGE_OBJECT_ADD: the object of the request (an unknown reference asserts; a place
    // without a cell logs "invalid Add Siege Object gen position is designated! [%d, %f, %f, %f]")
    // gets a record (table 0x26: FortressID, OwnerGuildID, the new ID, RefObjID, HP, OwnerLevel)
    // and spawns in layer 1 of the fortress world (no tactics: those of the reference, the request's
    // direction); a failed spawn asserts and gives the record back. Fortress log 20.
    private void OnObjectAdded(Game game, SiegeQueryJob job)
    {
        if (job.Subject is not SiegeObjectRequest request)
        {
            Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no object request");
            return;
        }
        if (game.Services.RefData.FindRefObj(unchecked((int)request.RefObjID)) is not RefObjChar refChar)
        {
            Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: object reference " + request.RefObjID);
            return;
        }
        NavPlace place = new(new RegionId(request.Region), new Vector3(request.PosX, request.PosY, request.PosZ));
        if (!game.Map.Navigation.ResolveCell(ref place))
        {
            Diagnostics.Log(0x2000000, string.Create(CultureInfo.InvariantCulture,
                $"invalid Add Siege Object gen position is designated! [{place.Region.Value}, {place.Position.X:F6}, {place.Position.Y:F6}, {place.Position.Z:F6}]"));
            return;
        }
        if (Manager.Store.CreateRecord<InstanceSiegeFortressObject>(ShardTableSlot.SiegeFortressObject) is not { } record)
        {
            Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no object record");
            return;
        }
        uint dwID = unchecked((uint)job.Result);
        record.FortressID = unchecked((int)request.FortressID);
        record.OwnerGuildID = unchecked((int)request.OwnerGuildID);
        record.ID = unchecked((int)dwID);
        record.RefObjID = unchecked((int)request.RefObjID);
        record.HP = request.HP;
        record.OwnerLevel = request.OwnerLevel;
        if (game.SpawnSiegeCharacter(place, WorldID, 1, refChar, null, request.Direction, record) is not SiegeObject obj)
        {
            Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: object spawn " + refChar.CodeName128);
            Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressObject, record);
            return;
        }
        _objects.TryAdd(dwID, obj);
        game.Services.Log.LogSiegeFortress(FortressID, obj.CodeName, 20, CharIDOf(job.GetPlayer()), 0, 0);
    }

    // QUERY_SIEGE_STRUCT_UPDATE (the value: 21 a state change, 12 a repair).
    private void OnStructUpdated(Game game, SiegeQueryJob job)
    {
        if (job.Subject is not SiegeStructObject obj)
        {
            Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no structure");
            return;
        }
        if (!obj.IsSiegeStruct)
        {
            Diagnostics.Log(0x2000001, "...Not SiegeStruct Pointer");
            return;
        }
        if (job.GetPlayer() is { } pc && (job.Value == 21 || job.Value == 12))
        {
            Msg? msg = pc.AllocClientMsg(MsgSiegeAnswer);
            if (job.Value == 21)
            {
                msg?.WriteByte(21);
                msg?.WriteByte(1);
                msg?.WriteUInt32(obj.FortressID);
                msg?.WriteUInt32(obj.RefEventStructID);
                msg?.WriteUInt16(obj.State);
            }
            else
            {
                msg?.WriteByte(12);
                msg?.WriteByte(1);
                msg?.WriteUInt32(obj.FortressID);
                msg?.WriteUInt32(obj.RefEventStructID);
                msg?.WriteInt32(obj.CurHP);
                obj.TakePendingGold(game, pc);
                game.Services.Log.LogSiegeFortress(FortressID, obj.CodeName, 7, pc.CharID, 0, 0);
            }
            if (msg != null)
                pc.SendClientMsg(msg);
        }
        if ((obj.State & 1) == 0)
            return;
        if (obj.IsSiegeStructOfType(2))
        {
            if (CountType2StructsStateBit0Clear() == 0)
            {
                Dw0C = 0;
                if (GetWorld(game) is { } world)
                    world.Slot10(game, WorldID, 4);
                else
                    Diagnostics.AssertFail("CGameWorldMgr::Sub5F7400: no world " + WorldID);
            }
        }
        else if (obj.IsSiegeStructOfType(1))
        {
            OnHeartBroken(game);
        }
        game.Services.Log.LogSiegeFortress(FortressID, obj.CodeName, 8, 0, 0, 0);
    }

    // QUERY_SIEGE_STRUCT_UPGRADE: the old structure of the spot is paid for and goes, the upgrade
    // is built like STRUCT_ADD.
    private void OnStructUpgraded(Game game, SiegeQueryJob job)
    {
        if (job.Subject is not SiegeStructRequest request)
        {
            Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no structure request");
            return;
        }
        byte byValue = unchecked((byte)job.Value);
        PlayerCharacter? pc = job.GetPlayer();
        if (_structs.TryGetValue(request.RefEventStructID, out SiegeStructObject? old))
        {
            if (old.Ref is RefObjChar oldRef)
            {
                if (game.Guilds.SendGatheredSPChange(1, GuildID, job.JID, -oldRef.Except[1]) != 1)
                {
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: STRUCT_UPGRADE GP");
                    return;
                }
                pc?.OffsetGold(game.Services.Log, -(long)unchecked((uint)oldRef.Except[0]), 0x29, 1, 0);
            }
            old.SetLifeState(3);
            _structs.Remove(request.RefEventStructID);
        }
        if (SpawnQueryStruct(game, request, "invalid Upgrade Siege Struct gen position is designated! [{0}, {1:F6}, {2:F6}, {3:F6}]") is not { } obj)
            return;
        uint dwCharID = 0;
        if (pc != null)
        {
            if (pc.AllocClientMsg(MsgSiegeAnswer) is { } msg)
            {
                msg.WriteByte(11);
                msg.WriteByte(1);
                msg.WriteUInt32(request.FortressID);
                msg.WriteUInt32(request.RefEventStructID);
                msg.WriteByte(byValue);
                pc.SendClientMsg(msg);
            }
            dwCharID = pc.CharID;
        }
        game.Worlds.Sub5F8890(game, WorldID | 1u << 16);
        byte byOperation = 6;
        if ((obj.IsSiegeStructOfType(5) && obj.Level == 1) || (obj.IsSiegeStructOfType(4) && obj.Level == 1))
            byOperation = 5;
        game.Services.Log.LogSiegeFortress(FortressID, obj.CodeName, byOperation, dwCharID, 0, 0);
    }

    /// <summary>
    /// CSiegeFortress::PrepareQueryStruct + SpawnQueryStruct: the reference and the spot of the
    /// request (missing: asserted, null), the place of the spot's event zone (no cell: the log of
    /// <paramref name="posLog"/>, null), a structure record (table 0x2A: the fortress's FortressID
    /// and the request's columns) and the spawn in layer 1 of the fortress world at the zone's
    /// angle (no tactics: those of the reference); a failed spawn asserts and gives the record back.
    /// The structure joins the map by its spot.
    /// </summary>
    private SiegeStructObject? SpawnQueryStruct(Game game, SiegeStructRequest request, string posLog)
    {
        ReferenceData refData = game.Services.RefData;
        RefObjChar? refChar = refData.FindRefObj(unchecked((int)request.RefObjID)) as RefObjChar;
        RefEventZone? spot = refChar != null ? refData.EventZones.GetValueOrDefault(request.RefEventStructID) : null;
        if (refChar == null || spot == null
            || !EventZoneObject.GetPlace(game.Map.EventZoneObjects.GetValueOrDefault(spot.ID), out NavPlace place, out float fAngle))
        {
            Diagnostics.AssertFail("CSiegeFortress::PrepareQueryStruct: reference / spot " + request.RefEventStructID);
            return null;
        }
        if (!game.Map.Navigation.ResolveCell(ref place))
        {
            Diagnostics.Log(0x2000000, string.Format(CultureInfo.InvariantCulture, posLog,
                place.Region.Value, place.Position.X, place.Position.Y, place.Position.Z));
            return null;
        }
        if (Manager.Store.CreateRecord<InstanceSiegeFortressStruct>(ShardTableSlot.SiegeFortressStruct) is not { } record)
        {
            Diagnostics.AssertFail("CSiegeFortress::PrepareQueryStruct: no record");
            return null;
        }
        record.FortressID = Rec.FortressID;
        record.OwnerGuildID = unchecked((int)request.OwnerGuildID);
        record.RefEventStructID = unchecked((int)request.RefEventStructID);
        record.RefObjID = unchecked((int)request.RefObjID);
        record.HP = request.HP;
        record.State = unchecked((short)request.State);
        record.MakeDate = request.MakeDate;
        if (game.SpawnSiegeCharacter(place, WorldID, 1, refChar, null, fAngle, record) is not SiegeStructObject obj)
        {
            Diagnostics.AssertFail("CSiegeFortress::SpawnQueryStruct: spawn " + refChar.CodeName128);
            Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressStruct, record);
            return null;
        }
        _structs.TryAdd(request.RefEventStructID, obj);
        return obj;
    }
}
