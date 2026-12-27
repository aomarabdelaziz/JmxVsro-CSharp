using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Ai.Tactics;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Cos;

/// <summary>
/// A COS of a player (CGObjCOS, GObjCOS.cpp; TypeID 1-2-3): a vehicle, cart, pet, mercenary or a
/// monster that follows a player. The base of every COS class; its owner is a player (+0x1CD8).
/// </summary>
/// <remarks>
/// The vehicles (1-2-3-1) and the COS of a TypeID4 without a class of its own are this class; the
/// cart is <see cref="CartObject"/>; the mercenaries and the captured / following / assaulting
/// monsters are the <see cref="SummonedCosObject"/> classes. The pets come with their port.
/// </remarks>
public partial class CosObject : NpcObject
{
    // The source file the CLAMP line of the inventory size names (s_szGObjCOSFile).
    private const string GObjCosFile = "D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\GObjCOS.cpp";

    /// <summary>The TypeID of the trade goods (COS_TID_TRADE_GOODS, slot 186).</summary>
    public const ushort TradeGoodsTypeID = 0x46C;
    /// <summary>The TypeID of the inventory test of slot 188 (COS_TID_188).</summary>
    public const ushort TypeID188 = 0x146C;

    /// <summary>The answer of the owner's commands (0xB0C5).</summary>
    public const ushort MsgCommandAck = 0xB0C5;
    /// <summary>The COS notice to its owner (0x30C9 {game ID, kind, ...}).</summary>
    public const ushort MsgCosNotice = 0x30C9;
    /// <summary>The owner state of a cart or gold pet to the region (0x30CA).</summary>
    public const ushort MsgOwnerState = 0x30CA;

    /// <summary>A COS of its record (CGObjCOS::ctor; the inventory is a COS inventory, type 2).</summary>
    public CosObject(InstanceCOS record) : base(record)
    {
        Inventory = new ItemStorage(StorageType.CosInventory);
    }

    /// <summary>+1CD8 m_pOwner: the owner, null once the COS left it.</summary>
    public PlayerCharacter? Owner { get; private set; }

    /// <summary>
    /// CGObjCOS::GetID64 (sub_4DDCC0): the ID of the record, unsigned (the COS ID of the database).
    /// </summary>
    public long ID64 => unchecked((uint)Record.ID);

    /// <summary>CGObjCOS::SetID64 (0x4D1820): the ID of the record (group 0: no dirty bit).</summary>
    public void SetID64(long nID64) => Record.ID = unchecked((int)nID64);

    /// <summary>
    /// CGObjCOS::Initialize (vf212, 0x4D9520): the NPC's initialisation, the inventory of the data
    /// (slot 349, in CGObjChar::Initialize), then the owner of the data's owner ID (+0x4C, asserted
    /// without one) must be a player (else asserted and false); then the parameters of the
    /// reference (slot 346 with 1) and the post initialisation.
    /// </summary>
    public virtual bool Initialize(Game game, GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID, CosData data)
    {
        if (!Initialize(map, dwGameID, wWorldID, wLayerID))
            return false;
        if (!CreateInventory(game, data))
            return false;
        if (data.OwnerGameID == 0)
        {
            Diagnostics.AssertFail("CGObjCOS::Initialize: no owner ID");
            return false;
        }
        Owner = game.FindObject(data.OwnerGameID) as PlayerCharacter;
        if (Owner == null)
        {
            Diagnostics.AssertFail("CGObjCOS::Initialize: the owner is no player");
            return false;
        }
        LoadRefParams(1);
        PostInitialize();
        return true;
    }

    /// <summary>
    /// CGObjCOS::CreateInventory (slot 349, 0x4D1BD0): nothing for a reference without an inventory;
    /// false without the owner of the data; the usable size for the owner's level
    /// (<see cref="CalcInventorySize"/>, the slots of the data when they are more: asserted) with the
    /// reference's size as the capacity, the items of the data in their slots.
    /// </summary>
    protected virtual bool CreateInventory(Game game, CosData data)
    {
        RefObjChar? refChar = RefChar;
        int nCapacity = refChar?.InventorySize ?? 0;
        if (nCapacity == 0)
            return true;
        if (game.FindObject(data.OwnerGameID) is not CharacterObject owner)
            return false;
        int nSize = CalcInventorySize(game.Services.RefData, owner.GetMaxLevel());
        if (data.InventorySlots.Count > nSize)
        {
            Diagnostics.AssertFail("CGObjCOS::CreateInventory: more slots than the size");
            nSize = data.InventorySlots.Count;
        }
        return Inventory.Load(nSize, nCapacity, data.Items, data.InventorySlots, data.BindingOptions, data.RentItemInfos,
                              game.Services.RefData, new StorageOwner(Record.GetName(), ID64, false, TypeID));
    }

    /// <summary>
    /// CGObjCOS::CalcInventorySize (sub_4D1A50): 0 without an inventory; otherwise ten times the
    /// drop gold minimum of the owner's level, an eighth of it, scaled by the size factor of the
    /// rarity (<see cref="GetRarityFactor"/>; the reference's Speed2 when it gives 0), a TypeID
    /// 1-2-3 with the cash bit by 1.4 more; clamped to 1 .. the reference's inventory size
    /// (GObjCOS.cpp line 166).
    /// </summary>
    public int CalcInventorySize(ReferenceData refData, byte byOwnerLevel)
    {
        RefObjChar? refChar = RefChar;
        int nMax = refChar?.InventorySize ?? 0;
        if (nMax == 0)
            return 0;
        int nValue = 10 * refData.MagicOpt.GetDropGoldMin(byOwnerLevel);
        int nLevelValue = (int)(nValue * 0.125);
        ushort wFactor = GetRarityFactor(refChar!.Rarity);
        if (wFactor == 0)
            wFactor = refChar.Speed2;

        ushort wTID = TypeID;
        int nSize;
        if ((wTID & 2) != 0 && (wTID & 0x1C) == 4 && (wTID & 0x60) == 0x40 && (wTID & 0x780) == 0x180 && (wTID & 1) != 0)
            nSize = (int)(40.0 / (wFactor / 1.399999976158142) * (nLevelValue * 0x990 / 11796.0));
        else
            nSize = (int)(nLevelValue * 0x990 / 11796.0 * (40.0 / wFactor));

        if (nMax < 1)
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"CLAMP() ==> min({1.0:F3}) exceeded max({(double)nMax:F3}) value), File: {GObjCosFile}, Line: 166");
            nSize = 1;
        }
        else if (nSize < 1)
        {
            return 1;
        }
        if (nSize >= nMax)
            nSize = nMax;
        return nSize;
    }

    /// <summary>
    /// CGObjCOS::GetRarityFactor (sub_4D2DA0): the size factor of a COS rarity (1: 40, 2: 30);
    /// another value is asserted, logged ("COS Rarity Input Error : Input Value = [ %d ]") and gives 0.
    /// </summary>
    public static ushort GetRarityFactor(ushort wRarity)
    {
        switch (wRarity)
        {
            case 1:
                return 40;
            case 2:
                return 30;
            default:
                Diagnostics.AssertFail("CGObjCOS::GetRarityFactor: " + wRarity);
                Diagnostics.Log(LogFlags.FatalToFile, $"COS Rarity Input Error : Input Value = [ {wRarity} ]");
                return 0;
        }
    }

    /// <summary>
    /// CGObjCOS::OnTownGuardCreated (slot 391, 0x4D19D0): a COS whose owner is in body mode 3 or 4
    /// takes that body mode. (The character's part, joining the update, is the spawn's.)
    /// </summary>
    public void OnCreated()
    {
        if (Owner is { BodyMode: 3 or 4 } owner)
            SetBodyMode(owner.BodyMode);
    }

    /// <summary>
    /// CGObjChar::SetBodyMode (GObjChar.cpp:1141) of a COS with (mode, 0xFF, 0, 0): the berserk flag
    /// (byte 5) goes, its parameter 189 too; a change of either goes to the region (state kind 4);
    /// the body mode (byte 3).
    /// </summary>
    public void SetBodyMode(byte byMode)
    {
        if (_state[5] == 1)
            Params.Remove(189, 3);
        if (byMode != _state[CharStateByte.BodyMode] || _state[5] != 0)
        {
            _state[5] = 0;
            SendStateChange(4, byMode);
        }
        _state[CharStateByte.BodyMode] = byMode;
    }

    /// <summary>
    /// CGObjChar::SendStateChange (GObjChar.cpp:474): 0x30BF {game ID, kind, value} to the region
    /// (kind 4 value 1 adds state byte 5); nothing without a command source.
    /// </summary>
    public void SendStateChange(byte byKind, byte byValue)
    {
        if (Tactics == null)
            return;
        Msg msg = new(PlayerCharacter.MsgStateChange);
        msg.WriteUInt32(GameID).WriteByte(byKind).WriteByte(byValue);
        if (byKind == 4 && byValue == 1)
            msg.WriteByte(_state[5]);
        SendToBlock(msg);
    }

    /// <summary>
    /// CGObjCOS::GetOwnerName (sub_4D1C90): "Unknown" without an owner; the character name of a
    /// thief (job state 4), else the nickname.
    /// </summary>
    public string GetOwnerName()
    {
        if (Owner == null)
            return "Unknown";
        return Owner.JobState == 4 ? Owner.Name : Owner.NickName;
    }

    /// <summary>
    /// CGObjCOS::WriteToStream (slot 294, 0x4D1CD0). Mode 1 (the owner's 0x30C8): the game ID, the
    /// record (mode 1) and the inventory (mode 1). Otherwise the NPC's stream, and for a cart the
    /// owner's name, job state and murder state ("Unknown", 4, 0 without an owner). A cart ends with
    /// the owner's game ID (0 without one).
    /// </summary>
    public override void WriteData(ByteStream stream, int nMode)
    {
        if (nMode == 1)
        {
            stream.WriteDword(GameID);
            Record.Write(stream, 1);
            Inventory.Write(stream, 1);
        }
        else
        {
            base.WriteData(stream, nMode);
            if (IsCart)
            {
                string name = "Unknown";
                byte byJobState = 4;
                byte byMurderState = 0;
                if (Owner != null)
                {
                    name = GetOwnerName();
                    byJobState = Owner.JobState;
                    byMurderState = Owner.PKState;
                }
                stream.WriteString(name);
                stream.WriteByte(byJobState).WriteByte(byMurderState);
            }
        }
        if (IsCart)
            stream.WriteDword(Owner?.GameID ?? 0);
    }

    /// <summary>
    /// CGObjCOS::SendOwnerState (slot 402, 0x4D1EA0): for a cart or a gold pet the owner's job state
    /// (bit 0) and murder state (bit 1) go to the region as 0x30CA {game ID, mask, values}. The
    /// trijob bit (2) is dropped before anything is sent; nothing for an empty mask.
    /// </summary>
    public void SendOwnerState(byte byMask)
    {
        if (!IsCart && !IsGoldPet)
            return;
        byMask &= unchecked((byte)~4);
        if (byMask == 0)
            return;
        Msg msg = new(MsgOwnerState);
        msg.WriteUInt32(GameID).WriteByte(byMask);
        if ((byMask & 1) != 0)
            msg.WriteByte(Owner?.JobState ?? 4);
        if ((byMask & 2) != 0)
            msg.WriteByte(Owner?.PKState ?? 0);
        SendToBlock(msg);
    }

    /// <summary>
    /// CGObjCOS::DropItems (slot 398, 0x4D1FD0): only a cart drops; its items go offline first
    /// (MakeAllItemOfflined), then the NPC's drop. True for anything but a cart.
    /// </summary>
    internal override bool DropItems(Game game, PlayerCharacter? killer)
    {
        if (!IsCart)
            return true;
        Inventory.MakeAllItemsOffline();
        return base.DropItems(game, killer);
    }

    /// <summary>CGObjCOS::DropItems (slot 398) without a killer: a cart drops what it carries (OnCOSReleaseReq).</summary>
    public void DropAllItems(Game game) => DropItems(game, null);

    /// <summary>CGObj::CanSell (slot 50, 0x483D80): a COS whose reference has REFOBJ_CAN_SELL (bit 1).</summary>
    public bool CanSell => IsCos && Ref is { } refObj && (refObj.Flags & RefObjFlags.CanSell) != 0;

    /// <summary>CGObjChar::InventoryHasItem (GObjChar.cpp:851): an item in the inventory (from slot 0).</summary>
    public bool InventoryHasItem => Inventory.CountItems() != 0;

    /// <summary>ReturnConst_1_5 (slot 397): every item of a COS's inventory may drop.</summary>
    protected override bool CanDropItem(Game game, PlayerCharacter? killer, InventoryItem item) => true;

    /// <summary>
    /// CGObjCOS::BackupDB (slot 320, 0x4D2010): bit 8 the character's save (the record), bit 4 the
    /// inventory's update statements.
    /// </summary>
    public virtual void CollectSaveQueries(List<string> queries, int nParts)
    {
        if ((nParts & 8) != 0)
        {
            Record.BuildUpdate(out string sql, -1);
            if (sql.Length != 0)
                queries.Add(sql);
        }
        if ((nParts & 4) != 0)
            Inventory.CollectUpdateQueries(queries);
    }

    /// <summary>
    /// CGObjCOS::FollowOwner (slot 401, 0x4D2050): the command source follows the owner (event 11,
    /// kind 1). Without either it asserts and the COS leaves (life state 3); 0 then.
    /// </summary>
    public virtual int FollowOwner()
    {
        if (Tactics != null && Owner != null)
            return Tactics.OnEvent(11, 0, 0, new AiLeaderEvent(1, Owner.GameID));
        Diagnostics.AssertFail("CGObjCOS::FollowOwner: no command source or owner");
        SetLifeState(3);
        return 0;
    }

    /// <summary>CGObjCOS::UseItem (slot 400, sub_825E50): asserted (a pet uses an item).</summary>
    public virtual void UseItem(Game game, Msg msg) => Diagnostics.AssertFail("CGObjCOS::UseItem");

    /// <summary>
    /// CGObjCOS::DetachFromOwner (sub_4D20C0): nothing without an owner; a silk pet removes the
    /// owner's parameters of its buffs (CGCharSkillBlock::RemoveOwnerBuffs, sub_5A0240: every action
    /// of the pet's skill block leaves the owner's parameters), the command source leaves the owner
    /// (event 12), 0x30C9 kind 1 to the owner, no owner, and the COS leaves (life state 3).
    /// </summary>
    public void DetachFromOwner(Game game)
    {
        if (Owner == null)
            return;
        if (IsSilkPet)
        {
            foreach (Skills.SkillAction action in SkillBlock.Actions)
                Owner.Params.RemoveFromAllAndNotify(action.ParamKey);
        }
        Tactics?.OnEvent(12, Owner.GameID, 0);
        SendRemovedToOwner();
        Owner = null;
        SetLifeState(3);
    }

    /// <summary>The "Not ported yet" log of a COS part, once per process (for the COS manager and jobs).</summary>
    internal static void NoteNotPortedOnce(ref int nNoted, string text) => NoteOnce(ref nNoted, text);

    /// <summary>CGObj::GetRefObjID: the reference object ID of the record.</summary>
    public uint RefObjID => unchecked((uint)Record.RefCharID);

    /// <summary>
    /// CGObjChar::Despawn (slot 219): the world controller lets the character die
    /// (<see cref="DieDefault"/>; a cart then leaves its owner).
    /// </summary>
    public void Despawn(Game game) => DieDefault(game);

    /// <summary>
    /// CGObjCOS::DieDefault (slot 306, GObjPC_2.cpp:711): the character's death; a COS with an owner
    /// is released from it (log 101 {last attacker, reference ID}, kind 1); the record ID is cleared.
    /// </summary>
    public override void DieDefault(Game game)
    {
        base.DieDefault(game);
        OnDieDefault(game);
    }

    /// <summary>
    /// The part of slot 306 after CGObjChar::DieDefault: here CGObjCOS's (the release with log 101
    /// and the cleared record ID); the pets have their own (CGObjCOS_Pet::DieDefault).
    /// </summary>
    protected virtual void OnDieDefault(Game game)
    {
        if (Owner != null)
            ReleaseFromOwner(game, 101, LastAttackerID, RefObjID, 1);
        if (Record.ID != 0)
            Record.ID = 0;
    }

    /// <summary>
    /// ReleaseFromOwner (GObjPC_2.cpp:185): the owner's log of the operation, the owner releases the
    /// COS (CGObjPC::ReleaseCOS with the kind, the COS kept), 0x30C9 kind 1 to the owner, no owner.
    /// </summary>
    protected void ReleaseFromOwner(Game game, byte byOperation, uint dwData1, uint dwData2, byte byKind)
    {
        if (Owner is not { } owner)
            return;
        game.Services.Log.LogChar(null, owner, byOperation, dwData1, dwData2);
        owner.ReleaseCos(game, byKind, true, GameID);
        SendRemovedToOwner();
        Owner = null;
    }

    /// <summary>CGObjCOS::SendRemovedToOwner (sub_4D2140): 0x30C9 {game ID, 1} to the owner.</summary>
    public void SendRemovedToOwner()
    {
        if (Owner == null)
            return;
        Msg? msg = Owner.AllocClientMsg(MsgCosNotice);
        if (msg == null)
            return;
        msg.WriteUInt32(GameID).WriteByte(1);
        Owner.SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjCOS::FollowOwnerSpeedMode (sub_4D21A0): the command source stops (event 9) and the COS
    /// takes the owner's speed mode.
    /// </summary>
    public void FollowOwnerSpeedMode()
    {
        if (Owner == null)
            return;
        Tactics?.OnEvent(9, 0, 0);
        SetSpeedMode(Owner.Move.SpeedMode);
    }

    /// <summary>CGObjCOS::NotifyCmdSource10 (sub_4D21E0): event 10 of the command source (it starts again).</summary>
    public void NotifyCmdSource10() => Tactics?.OnEvent(10, 0, 0);

    /// <summary>CGObjCOS::IHaveTradeItem (slot 186, 0x4D27C0): an item of TypeID 0x46C (trade goods) in the inventory.</summary>
    public bool HasTradeItem() =>
        Inventory.HasOwner && Inventory.FindItemHasSameTID(false, 0, Inventory.Size, TradeGoodsTypeID, out _) != null;

    /// <summary>CGObjCOS::GetWorldLayerEventHandlers2 (slot 188, 0x4D2820): an item of TypeID 0x146C in the inventory.</summary>
    public bool HasItem188() =>
        Inventory.HasOwner && Inventory.FindItemHasSameTID(false, 0, Inventory.Size, TypeID188, out _) != null;

    /// <summary>
    /// CGObjCOS::IsTraderSideJob / IsThiefSideJob / IsJobEnemy (slots 337 .. 339): the owner's
    /// (asserted without one).
    /// </summary>
    public PlayerCharacter? JobOwner
    {
        get
        {
            if (Owner == null)
                Diagnostics.AssertFail("CGObjCOS: the side job without an owner");
            return Owner;
        }
    }

    /// <summary>CGObjCOS::GetInventoryValue (sub_4D2910): the reference price of every item times its count.</summary>
    public long GetInventoryValue()
    {
        long nValue = 0;
        for (int nSlot = 0; nSlot < Inventory.Size; ++nSlot)
        {
            if (Inventory[nSlot] is { } item)
                nValue += item.RefPrice * GetStockCount(item);
        }
        return nValue;
    }

    /// <summary>CGObjCOS::CountSpecialtyGoods (sub_4D2D20): the count of the specialty goods (both types) in the inventory.</summary>
    public int CountSpecialtyGoods()
    {
        int nCount = 0;
        for (int nSlot = 0; nSlot < Inventory.Size; ++nSlot)
        {
            if (Inventory[nSlot] is { } item && (item.IsSpecialty || item.IsSpecialtyType2))
                nCount += GetStockCount(item);
        }
        return nCount;
    }

    // CGItem::GetStockCount (slot 314): the Data of an expendable, 1 for any other item.
    private static int GetStockCount(InventoryItem item) => item.IsExpendable ? item.Record.Data : 1;

    /// <summary>The owner rides this COS (the rider test of the move slots: IsRiding and the ride is this).</summary>
    private PlayerCharacter? Rider => Owner is { IsRiding: true } owner && ReferenceEquals(owner.CosMgr.Ride, this) ? owner : null;

    /// <summary>CGObjCOS::StartMove (slot 301, 0x4D29A0): a ridden COS passes the move to its rider.</summary>
    protected override void OnMoveStarted(in MoveInfo move)
    {
        if (Rider is { } rider)
            rider.Movement.StartMove(move, rider.LifeState);
    }

    /// <summary>CGObjCOS::StopMove (slot 300, 0x4D2A00): the NPC's stop; a moving rider stops too.</summary>
    public override void StopMove(float fAngle, bool bNotify)
    {
        base.StopMove(fAngle, bNotify);
        if (Rider is { } rider && rider.Movement.IsMoving)
            rider.StopMove(fAngle, bNotify);
    }

    /// <summary>CGObjCOS::StopTurn (slot 302, 0x4D2A70): the rider turns too.</summary>
    protected override void OnTurnStopped(float fAngle) => Rider?.Movement.StopTurn(fAngle);

    /// <summary>CGObjCOS::UpdateSpeed (slot 314, 0x4D2AD0): the character's; the rider takes the speeds.</summary>
    public override void UpdateSpeed()
    {
        base.UpdateSpeed();
        Rider?.UpdateSpeed();
    }

    /// <summary>
    /// CGObjCOS::MoveBy (slot 305, 0x4D2B20): the COS moves by the step; a rider whose step the COS
    /// manager allows (slot 392) moves to the COS's place (reason 0).
    /// </summary>
    /// <remarks>The original returns what its last call left; the port returns the result of the COS's own move.</remarks>
    public override int MoveBy(Vector3 step)
    {
        int nResult = base.MoveBy(step);
        if (Rider is { } rider && rider.CanMoveBy(step))
            nResult = rider.MoveToPlace(Place, 0);
        return nResult;
    }

    /// <summary>
    /// CGObjCOS::SetSpeedMode (slot 303, 0x4D2BF0): the character's speed mode, then the state
    /// change 1 (2 walk, 3 run) to the region.
    /// </summary>
    public void SetSpeedMode(byte byMode)
    {
        Movement.SetSpeedMode(byMode);
        if (Movement.IsMoving)
            SetMotionState(byMode != 0 ? MotionStates.Running : MotionStates.Walking);
        UpdateSpeed();
        SendStateChange(1, (byte)((byMode != 0 ? 1 : 0) + 2));
    }

    /// <summary>
    /// CGObjCOS::CanChangeRegion (slot 220, 0x4D2C20): no target region or no owner refuses; a cart
    /// whose owner trades (job state 2) may not leave a battlefield region for one that is not
    /// (0x300C {0xC01} to the owner); anything else may.
    /// </summary>
    public override bool CanChangeRegion(Region from, Region to)
    {
        if (to == null || Owner == null)
            return false;
        if (from == null || !IsCart || Owner.JobState != 2 || (from.Ref?.IsBattleField ?? 0) == 0 || (to.Ref?.IsBattleField ?? 0) != 0)
            return true;
        Msg? msg = Owner.AllocClientMsg(0x300C);
        if (msg != null)
        {
            msg.WriteUInt16(0x0C01);
            Owner.SendClientMsg(msg);
        }
        return false;
    }

    /// <summary>
    /// CGObjCOS::OnDeath (slot 311, 0x4D2CD0): a vehicle with an owner whose last attacker's abnormal
    /// PvP value against the owner is 2 does nothing more; otherwise the NPC's death.
    /// </summary>
    protected override void OnDeath(Game game, ref uint dwResult)
    {
        if (Owner != null && IsVehicle)
        {
            CharacterObject? attacker = game.FindObject(LastAttackerID) as CharacterObject;
            if (PlayerCharacter.GetAbnormalPvPValue(game, attacker, Owner) == 2)
                return;
        }
        base.OnDeath(game, ref dwResult);
    }
}

/// <summary>
/// The cart of a trader (CGObjCOS_Cart, GObjCOS.cpp; TypeID 1-2-3-2): a COS whose slots 0, 213
/// and 214 are CGObjCOS's (the class keeps its own pool in the original).
/// </summary>
public sealed class CartObject(InstanceCOS record) : CosObject(record)
{
}
