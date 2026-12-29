using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Ground;

/// <summary>
/// An item on the ground (CGItem, GItem.cpp, while it is in the world): the storage item it is
/// (<see cref="Item"/>), who may pick it up (<see cref="PickOwnerJID"/>: 0 anybody, 0xFFFFFFFF
/// nobody yet, else the JID of the player for 30 s), who dropped it, its life state (2 on the
/// ground, 3 gone) and the time it has lain there (it decays at the DecayTime of its reference
/// object).
/// </summary>
/// <remarks>
/// Deviation: the original keeps one CGItem with a game ID for an item in a storage and on the
/// ground. The port's storage items are <see cref="InventoryItem"/>s; one that drops gets a ground
/// object with a new game ID (<see cref="Game.CreateGroundItem"/>), which it loses again when it
/// is picked up into a storage. The game ID of a picked item is therefore not kept in the
/// inventory (no message names a storage item by its game ID).
/// </remarks>
public sealed class GroundItem : GameObject
{
    /// <summary>0x304D: the pick owner of the item ended {DWORD game ID}.</summary>
    public const ushort MsgPickOwnerReleased = 0x304D;
    /// <summary>The pick owner of an item nobody may pick up yet (a player's drop before its database job ends).</summary>
    public const uint PickOwnerNobody = 0xFFFFFFFF;
    /// <summary>The seconds the pick owner keeps the item.</summary>
    public const float PickOwnerSeconds = 30.0f;
    /// <summary>The slot of gold in a pick up (the gold of the inventory).</summary>
    public const byte GoldSlot = 0xFE;

    /// <summary>The ground object of the storage item.</summary>
    public GroundItem(InventoryItem item)
    {
        Item = item;
    }

    /// <summary>The storage item (CGItem itself in the original).</summary>
    public InventoryItem Item { get; }
    /// <summary>The item record (m_pRecord).</summary>
    public InstanceItem Record => Item.Record;

    /// <summary>+0x150 m_dwPickOwnerJID: 0 anybody, <see cref="PickOwnerNobody"/>, else the JID of the player.</summary>
    public uint PickOwnerJID { get; private set; }
    /// <summary>+0x158 m_fPickOwnerTime: the seconds since the pick owner was set.</summary>
    public float PickOwnerTime { get; private set; }
    /// <summary>+0x154 m_dwOwnerID: the game ID of the last owner (the storage's object), sent with 0x3015.</summary>
    public uint OwnerID { get; private set; }
    /// <summary>+0x14C m_pOwner: the object whose storage holds the item (null on the ground).</summary>
    public GameObject? Owner { get; private set; }
    /// <summary>m_strDropper: the name of the object that dropped the item ("unknown" for none).</summary>
    public string Dropper { get; private set; } = string.Empty;
    /// <summary>m_nID64: the database ID the item had before it was dropped (SetID64 keeps it here).</summary>
    public long DroppedID64 { get; private set; }
    /// <summary>
    /// The record's serial when the item was picked up: the original's m_nSerial after the pick
    /// up's database job (CGItem::SetSerial keeps the old serial), which the item log names.
    /// </summary>
    public long SerialBeforePick { get; private set; }
    /// <summary>The life state (CGObj::SetLifeState): 2 on the ground, 3 gone, 0 picked into a storage.</summary>
    public byte LifeState { get; private set; }
    /// <summary>m_fLifeStateTime: the seconds the item has lain on the ground.</summary>
    public float LifeStateTime { get; private set; }

    /// <inheritdoc/>
    public override uint DropOwnerData => OwnerID;

    /// <summary>The reference object allows picking it up (REFOBJ_CAN_PICK, CGObj::CanPick).</summary>
    public bool CanPick => Ref is { } r && (r.Flags & RefObjFlags.CanPick) != 0;
    /// <summary>The reference object allows trading it (bit 0, CGObj::CanTrade).</summary>
    public bool CanTrade => Ref is { } r && (r.Flags & RefObjFlags.CanTrade) != 0;

    /// <summary>
    /// CGItem::Initialize (vf212): the object's initialisation, the record's ID64 kept as
    /// <see cref="DroppedID64"/>, the item's owner (the storage's object it comes from).
    /// </summary>
    public bool Initialize(GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID, GameObject? owner)
    {
        if (Record.RefObj == null)
            return false;
        if (!Initialize(map, dwGameID, Record.RefObj, wWorldID, wLayerID))
            return false;
        DroppedID64 = Record.ID64;
        SetOwner(owner);
        return true;
    }

    /// <summary>CGItem::SetOwner: the owner; a new owner also becomes <see cref="OwnerID"/>.</summary>
    public void SetOwner(GameObject? owner)
    {
        Owner = owner;
        if (owner != null)
            OwnerID = owner.GameID;
    }

    /// <summary>CGItem::SetPickOwner (sub_4901B0): the pick owner and its time from 0.</summary>
    public void SetPickOwner(uint dwJID)
    {
        PickOwnerJID = dwJID;
        PickOwnerTime = 0.0f;
    }

    /// <summary>
    /// CGItem::ReleasePickOwner: an item that may be traded loses its pick owner; the players
    /// around get 0x304D {game ID}.
    /// </summary>
    public void ReleasePickOwner()
    {
        if (!CanTrade || PickOwnerJID == 0)
            return;
        PickOwnerJID = 0;
        Msg msg = new(MsgPickOwnerReleased);
        msg.WriteUInt32(GameID);
        SendToBlock(msg);
    }

    /// <summary>CGObj::SetLifeState: state 0 resets the time.</summary>
    public void SetLifeState(byte byState)
    {
        if (byState == 0)
            LifeStateTime = 0.0f;
        LifeState = byState;
    }

    /// <summary>CGItem::SetSpawnLifeState (slot 226): an item enters the world in life state 2.</summary>
    protected override void OnSpawn() => SetLifeState(2);

    /// <summary>
    /// CGItem::Update: the pick owner ends after <see cref="PickOwnerSeconds"/>; then
    /// CGObj::Update: at the DecayTime of the reference object the item goes (life state 3).
    /// </summary>
    public void Update(float fElapsed)
    {
        if (Owner != null)
            Diagnostics.AssertFail("CGItem::Update: owned");
        if (LifeState != 2)
            Diagnostics.AssertFail("CGItem::Update: not on the ground");
        if (PickOwnerJID != 0 && PickOwnerJID != PickOwnerNobody)
        {
            PickOwnerTime += fElapsed;
            if (PickOwnerTime >= 30.0)
                ReleasePickOwner();
        }
        if (LifeState == 2)
        {
            LifeStateTime += fElapsed;
            if (Ref is { } refObj && refObj.DecayTime <= LifeStateTime)
                SetLifeState(3);
        }
    }

    /// <summary>
    /// CGItem::WriteToStream mode 2: the record (mode 2), then without an owner the state
    /// (CGItem::WriteStateToStream: CGObj's game ID, region, position and packed angle, the pick
    /// owner byte and JID, the rarity flags).
    /// </summary>
    public override void WriteSpawn(SpawnWriter writer)
    {
        JmxVsro.ServerCommon.Util.ByteStream stream = writer.BeginStream();
        Record.Write(stream, 2);
        if (Owner == null)
        {
            float fAngle = Angle;
            if (fAngle < 0f)
                fAngle = (float)(fAngle + 2.0 * Math.PI);
            stream.WriteDword(GameID).WriteWord(Place.Region.Value)
                  .Write(Place.Position.X).Write(Place.Position.Y).Write(Place.Position.Z)
                  .WriteWord(MoveInfo.PackAngle(fAngle));
            byte byHasPickOwner = PickOwnerJID != 0 ? (byte)1 : (byte)0;
            stream.WriteByte(byHasPickOwner);
            if (byHasPickOwner == 1)
                stream.WriteDword(PickOwnerJID);
            stream.WriteByte(GetRarityFlags());
        }
        writer.EndStream();
    }

    /// <summary>CGItem::GetRarityFlags: the Rarity of the reference object, bit 0 added for an item with magic parameters that is not rare.</summary>
    public byte GetRarityFlags()
    {
        byte byRarity = Ref?.Rarity ?? 0;
        if (Item.IsEquip && Record.MagParamNum != 0 && (byRarity & 2) == 0)
            byRarity |= 1;
        return byRarity;
    }

    /// <summary>
    /// CGItem::DropToGround: the item lands 8 .. 20 away from the position in a random direction
    /// (a monster owner by its class: 3 / 8 10 .. 30, 4 10 .. 40, 5 20 .. 100), loses its
    /// database ID (kept as <see cref="DroppedID64"/>), takes the owner's name as the dropper and
    /// enters the world with <paramref name="byReason"/>; when it cannot enter there, it enters at
    /// the position itself. 1 when it entered, 0 when not.
    /// </summary>
    /// <remarks>
    /// The offset place keeps the region of the position (the original does not normalise it
    /// either; the move on the mesh resolves it). A COS owner without its owner (+0x1CD8) names
    /// "unknown pc"; a pet names its own name (CGObjCOS_Pet::GetCharName), any other character
    /// the name of its record (CGObjChar::GetCharName).
    /// </remarks>
    public int DropToGround(Game game, ushort wWorldID, ushort wLayerID, NavPlace dropperPlace, byte byReason)
    {
        float fMin = 8.0f;
        float fMax = 20.0f;
        if (Owner is MonsterObject monster)
        {
            switch (monster.Class)
            {
                case 3:
                case 8:
                    fMin = 10.0f;
                    fMax = 30.0f;
                    break;
                case 4:
                    fMin = 10.0f;
                    fMax = 40.0f;
                    break;
                case 5:
                    fMin = 20.0f;
                    fMax = 100.0f;
                    break;
            }
        }
        float fAngle = (float)((float)(game.Rand() / 32767.0) * (2.0 * Math.PI) + 0.0);
        float fRandom = (float)(game.Rand() / 32767.0);
        float fDistance = fMin + (fMax - fMin) * fRandom;
        float fDX = (float)Math.Cos(fAngle) * fDistance;
        float fDZ = (float)Math.Sin(fAngle) * fDistance;
        SetID64(0);

        Dropper = Owner switch
        {
            null => "unknown",
            PlayerCharacter pc => pc.Name,
            CosObject { Owner: null } => "unknown pc",
            PetObject pet => pet.CharName,
            NpcObject npc => npc.Record.GetName(),
            _ => "unknown pc",
        };
        SetOwner(null);

        // The place keeps no cell (resolved on entering); the second place gets the offset position.
        NavPlace place = new(dropperPlace.Region, dropperPlace.Position) { Placement = dropperPlace.Placement };
        NavPlace place2 = dropperPlace;
        place2.Position.X += fDX;
        place2.Position.Z += fDZ;
        float fDir = (float)((float)(game.Rand() / 32767.0) * (2.0 * Math.PI) + 0.0);
        if (EnterWorld(game, wWorldID, wLayerID, place, place2, fDir, byReason))
            return 1;

        place2 = place;
        fDir = (float)((float)(game.Rand() / 32767.0) * (2.0 * Math.PI) + 0.0);
        return EnterWorld(game, wWorldID, wLayerID, place, place2, fDir, byReason) ? 1 : 0;
    }

    /// <summary>
    /// CGItem::EnterWorld: the second place kept on an online region (CMap::FitPlace with keep),
    /// CGObj::EnterWorld, the time from 0 and the game's item list (CGame::AddItem).
    /// </summary>
    private bool EnterWorld(Game game, ushort wWorldID, ushort wLayerID, NavPlace place, NavPlace place2, float fAngle, byte byReason)
    {
        game.FitPlace(ref place2, wWorldID, true, place);
        if (!EnterWorld(wWorldID, wLayerID, place, place2, fAngle, byReason))
            return false;
        LifeStateTime = 0.0f;
        game.AddItem(this);
        return true;
    }

    /// <summary>CGItem::SetID64: the ID64 the record had goes to <see cref="DroppedID64"/>; the record's ID64 is set (no dirty group).</summary>
    public void SetID64(long nID64)
    {
        DroppedID64 = Record.ID64;
        Record.ID64 = nID64;
    }

    /// <summary>
    /// CGItem::PickUp: gold goes to the picker's gold (slot <see cref="GoldSlot"/>), an expendable
    /// onto the picker's stack in the slot; both are used up (1, life state 3). Otherwise the item
    /// goes to the picker (0, life state 0; the caller puts it in the slot). The item leaves the
    /// world either way. An item that is not on the ground is used up (1).
    /// </summary>
    public int PickUp(Game game, byte bySlot, PlayerCharacter picker) => PickUp(game, bySlot, picker, picker.Inventory);

    /// <summary>
    /// CGItem::PickUp for any picker with its inventory (a pet picks into its own): as above; the
    /// gold only goes to a player picker (IsPC).
    /// </summary>
    public int PickUp(Game game, byte bySlot, CharacterObject picker, ItemStorage inventory)
    {
        if (LifeState != 2)
            return 1;
        SerialBeforePick = Record.Serial64;
        int nUsed = 0;
        if (Item.IsGold)
        {
            if (Record.ID64 != 0 || bySlot != GoldSlot)
                Diagnostics.AssertFail("CGItem::PickUp: gold");
            if (picker is PlayerCharacter pc)
                pc.AddGold(game, Record.Data);
            nUsed = 1;
        }
        else if (Item.IsExpendable)
        {
            InventoryItem? stack = inventory[bySlot];
            if (stack != null)
            {
                if (!stack.HasID64)
                    Diagnostics.AssertFail("CGItem::PickUp: stack without ID64");
                if (stack.GetMergeCount(Item) is { } nCount)
                {
                    if (nCount < Item.StockCount)
                        Diagnostics.AssertFail("CGItem::PickUp: merge count");
                    stack.StockCount = unchecked((ushort)(stack.StockCount + nCount));
                }
                else
                {
                    Diagnostics.AssertFail("CGItem::PickUp: no merge");
                }
                nUsed = 1;
            }
        }
        if (Region == null)
            Diagnostics.AssertFail("CGItem::PickUp: no region");
        if (nUsed == 1)
        {
            SetOwner(null);
            SetLifeState(3);
        }
        else
        {
            SetOwner(picker);
            SetLifeState(0);
        }
        game.RemoveItem(this);
        LeaveWorld();
        return nUsed;
    }

    /// <summary>
    /// CGItem::Release: the object's release. (The game's item list is left in
    /// <see cref="Game.RemoveObject(GameObject)"/>, CGItem::LeaveWorld's CGame::RemoveItem.)
    /// </summary>
    /// <remarks>
    /// The original clears the dropper and the life state here; a picked item's object stands
    /// for the original's item in the inventory (whose dropper the item log of the pick up names),
    /// so the port keeps both.
    /// </remarks>
    public override void Release(GameObjectIds ids, bool bClosing = false) => base.Release(ids, bClosing);
}
