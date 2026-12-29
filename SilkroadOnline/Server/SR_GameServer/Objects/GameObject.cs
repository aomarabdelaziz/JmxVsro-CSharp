using System.Numerics;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// The reasons an object enters a message block (the BYTE of CGObj::MoveToPlace, EnterWorld's
/// flag, sent with 0x3015). Only the values the world code tests are named.
/// </summary>
public static class PlaceReason
{
    /// <summary>The object was moved without its old block checking the place (UpdatePlace commits it).</summary>
    public const byte Forced = 3;
    /// <summary>The default reason of a region change (UpdatePlace's reason 0 becomes 4).</summary>
    public const byte RegionChange = 4;
    /// <summary>An item dropped (0x3015 adds the DWORD +0x154 of the item).</summary>
    public const byte ItemDrop = 5;
    /// <summary>An item dropped by a monster (the same extra DWORD).</summary>
    public const byte ItemDropByMonster = 6;
    /// <summary>The object is placed without the move check (MoveToPlace reason 7).</summary>
    public const byte Teleport = 7;
}

/// <summary>
/// A game object (CGObj, GObj.cpp / GameWorldContextEX.cpp): its game ID, its reference object,
/// where it is (world, layer, navigation place, region, message block) and how it enters, moves
/// in and leaves the world. The kinds of object derive from it.
/// </summary>
/// <remarks>
/// The original's 300-slot interface is not kept: the type tests read the TypeID of the reference
/// object, and each behaviour lives in the class that has it. The event handlers (fired on enter
/// and leave: kinds 0 / 2, events 3 / 4) are in GameObject.Events.cs; objects are ordinary heap
/// objects (the class pools of the original are not kept).
/// </remarks>
public abstract partial class GameObject
{
    private SortedSet<byte>? _interactions;

    /// <summary>+008 m_dwGameID: the game ID, 0 when the object is not initialised.</summary>
    public uint GameID { get; private set; }
    /// <summary>The reference object of the instance record (m_pRecord->m_pRefObj).</summary>
    public RefObjCommon? Ref { get; protected set; }
    /// <summary>The map the object lives on (set by <see cref="Initialize"/>).</summary>
    public GameMap? Map { get; private set; }

    /// <summary>The TypeID of the reference object (CGObj::GetTID), 0 without one.</summary>
    public ushort TypeID => Ref?.TypeID ?? 0;

    // The type tests (GOBJ_TID_PREDICATE of GameWorldContextEX.cpp).
    /// <summary>slot 6: a character (bionic, TypeID1 1).</summary>
    public bool IsChar => RefTypeID.Is(TypeID, 1, 1);
    /// <summary>slot 7: a player (1-1).</summary>
    public bool IsPlayer => RefTypeID.Is(TypeID, 1, 1, 1);
    /// <summary>slot 8: an NPC (1-2: monsters, NPCs, COS, siege objects).</summary>
    public bool IsNpc => RefTypeID.Is(TypeID, 1, 1, 2);
    /// <summary>slot 9: an NPC that is a plain NPC (1-2-2).</summary>
    public bool IsNpcNpc => RefTypeID.Is(TypeID, 1, 1, 2, 2);
    /// <summary>slot 10: a monster (1-2-1).</summary>
    public bool IsMonster => RefTypeID.Is(TypeID, 1, 1, 2, 1);
    /// <summary>CGObj::IsMonsterType1 (slot 238): TypeID 1 / 2 / 1 / 1.</summary>
    public bool IsMonsterType1 => RefTypeID.Is(TypeID, 1, 1, 2, 1, 1);
    /// <summary>slot 11: a COS (1-2-3).</summary>
    public bool IsCos => RefTypeID.Is(TypeID, 1, 1, 2, 3);

    /// <summary>slot 12: a cart (1-2-3-2).</summary>
    public bool IsCart => RefTypeID.Is(TypeID, 1, 1, 2, 3, 2);
    /// <summary>slot 13: a vehicle (1-2-3-1).</summary>
    public bool IsVehicle => RefTypeID.Is(TypeID, 1, 1, 2, 3, 1);
    /// <summary>CGObj::IsPet (slot 14, GameWorldContextEX.cpp): a COS of TypeID4 3 or 4 (a pet).</summary>
    public bool IsPet => ServerCommon.Records.InstanceRecordUtil.IsCOSTypeID4_3or4(TypeID);
    /// <summary>slot 15: a guild mercenary (1-2-3-5).</summary>
    public bool IsMercenary => RefTypeID.Is(TypeID, 1, 1, 2, 3, 5);
    /// <summary>slot 270: a gold pet (1-2-3-3).</summary>
    public bool IsGoldPet => RefTypeID.Is(TypeID, 1, 1, 2, 3, 3);
    /// <summary>slot 271: a silk pet (1-2-3-4).</summary>
    public bool IsSilkPet => RefTypeID.Is(TypeID, 1, 1, 2, 3, 4);
    /// <summary>CGObj::IsAttackableCOS (slot 16): a COS whose reference character has a default skill.</summary>
    public bool IsAttackableCos => IsCos && Ref is RefObjChar { HasDefaultSkill: true };
    /// <summary>CGObj::CanBeVehicle (slot 287): a COS whose reference has flag bit 10.</summary>
    public bool CanBeVehicle => IsCos && (Ref!.Flags & RefObjFlags.CanBeVehicle) != 0;
    /// <summary>CGObj::CanControl (slot 288): a COS whose reference has flag bit 11.</summary>
    public bool CanControl => IsCos && (Ref!.Flags & RefObjFlags.CanControl) != 0;
    /// <summary>slot 18: an item (TypeID1 3).</summary>
    public bool IsItem => RefTypeID.Is(TypeID, 0, 3);
    /// <summary>slot 17: a structure (TypeID1 4).</summary>
    public bool IsStruct => RefTypeID.Is(TypeID, 0, 4);
    /// <summary>slot 256: an event zone object (4-2).</summary>
    public bool IsEventZone => RefTypeID.Is(TypeID, 0, 4, 2);

    /// <summary>+078 the game world of the object (slot 5's first WORD).</summary>
    public ushort WorldID { get; private set; }
    /// <summary>+07A the layer of the world (slot 5's second WORD).</summary>
    public ushort LayerID { get; private set; }
    /// <summary>+098 the game world, set by <see cref="EnterWorld"/>.</summary>
    public GameWorld? World { get; private set; }
    /// <summary>+09C the layer of the world, set by <see cref="EnterWorld"/>.</summary>
    public GameWorldLayer? Layer { get; private set; }

    /// <summary>+07C the navigation place (cell, mesh instance, region, position).</summary>
    public NavPlace Place;

    /// <summary>+024 the direction on the ground plane (cos, 0, sin of the angle; slot 230).</summary>
    public Vector3 Direction { get; private set; }

    /// <summary>+128 the region the object is in (slot 235).</summary>
    public Region? Region { get; private set; }
    /// <summary>+12C the message block the object is in (slot 299), null outside the world.</summary>
    public MessageBlock? Block { get; private set; }
    /// <summary>+038 the move flags handed to the navigation mesh (1 after reset).</summary>
    public int MoveFlags { get; protected set; } = 1;

    /// <summary>+130 the interactions the object offers (slots 89, 227 .. 229), in value order.</summary>
    public IReadOnlyCollection<byte> Interactions => (IReadOnlyCollection<byte>?)_interactions ?? [];

    /// <summary>
    /// CGObj::vf212 (0x484B80): the map, the game ID (0 asserts), the reference object and the
    /// world / layer, then the fortress of an NPC or structure (<see cref="InitFortressID"/>). (The
    /// 21-bit overflow test of the original cannot fail and is not kept.)
    /// </summary>
    public virtual bool Initialize(GameMap map, uint dwGameID, RefObjCommon refObj, ushort wWorldID, ushort wLayerID)
    {
        if (dwGameID == 0)
            Diagnostics.AssertFail("CGObj::Initialize: no game ID");
        if (Ref != null)
            Diagnostics.AssertFail("CGObj::Initialize: initialised twice");
        Map = map;
        GameID = dwGameID;
        Ref = refObj;
        WorldID = wWorldID;
        LayerID = wLayerID;
        return InitFortressID(map.RefData);
    }

    /// <summary>
    /// The world context part of CGObjPC::SetPosition (sub_4E0410): the world, layer and place of an
    /// object that is not in a world yet (its cell resolved when it enters).
    /// </summary>
    protected void SetWorldContext(ushort wWorldID, ushort wLayerID, NavPlace place)
    {
        WorldID = wWorldID;
        LayerID = wLayerID;
        Place = place;
    }

    /// <summary>CGObj::vf230 (0x482440): the direction of the angle (cos, 0, sin).</summary>
    public void SetDirection(float fAngle) =>
        Direction = new Vector3((float)Math.Cos(fAngle), 0f, (float)Math.Sin(fAngle));

    /// <summary>The angle of <see cref="Direction"/> (atan2 of z and x).</summary>
    public float Angle => (float)Math.Atan2(Direction.Z, Direction.X);

    /// <summary>slot 89: the object offers the interaction.</summary>
    public void AddInteraction(byte byKind) => (_interactions ??= []).Add(byKind);
    /// <summary>slot 228.</summary>
    public bool HasInteraction(byte byKind) => _interactions?.Contains(byKind) == true;
    /// <summary>slot 229.</summary>
    public void RemoveInteraction(byte byKind) => _interactions?.Remove(byKind);

    /// <summary>
    /// CGObj::vf172 (0x485360): the object enters the world / layer at <paramref name="place"/>
    /// (its cell resolved when it has none), facing <paramref name="fAngle"/>, then moves to
    /// <paramref name="place2"/> with the reason, then the world takes it
    /// (<see cref="GameWorld.OnObjectEnter"/>). Each failure is logged as in the original.
    /// </summary>
    public bool EnterWorld(ushort wWorldID, ushort wLayerID, NavPlace place, NavPlace place2, float fAngle, byte byReason)
    {
        GameMap map = Map ?? throw new InvalidOperationException("CGObj::EnterWorld before Initialize");
        Place = place;
        if (Place.Cell == null && !map.Navigation.ResolveCell(ref Place, this))
        {
            Diagnostics.Log(LogFlags.FatalToFile, FormattableString.Invariant(
                $"CGObj::EnterWorld Failed!!! at ResolveCellAndHeight() GAMEWORLDID[{wWorldID},{wLayerID}], Pos({place.Position.X:F3},{place.Position.Y:F3},{place.Position.Z:F3})"));
            return false;
        }
        SetDirection(fAngle);
        OnSpawn();
        if (wWorldID < 1)
            Diagnostics.AssertFail("CGObj::EnterWorld: world 0");
        WorldID = wWorldID;
        LayerID = wLayerID;
        World = map.Worlds.FindWorld(wWorldID);
        if (World == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"CGObj::EnterWorld Failed!!! at GetWorld() GAMEWORLDID[{wWorldID},{wLayerID}]");
            Diagnostics.AssertFail("CGObj::EnterWorld: no world");
            return false;
        }
        Layer = World.GetLayer(wLayerID);
        if (Layer == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"CGObj::EnterWorld Failed!!! at GetWorldLayer() GAMEWORLDID[{wWorldID},{wLayerID}]");
            return false;
        }
        if (World.Controller == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"CGObj::EnterWorld Failed!!! at GetWorldContextController() GAMEWORLDID[{wWorldID},{wLayerID}]");
            Diagnostics.AssertFail("CGObj::EnterWorld: no world context controller");
            return false;
        }
        FireObjectEvent(Events.GameEvents.KindBefore, Events.GameEvents.EnterWorld);
        if (MoveToPlace(place2, byReason) == 0)
        {
            Diagnostics.Log(LogFlags.FatalToFile, FormattableString.Invariant(
                $"CGObj::EnterWorld Failed!!! at MoveTo() GAMEWORLDID[{wWorldID},{wLayerID}] Pos({place2.Position.X:F3},{place2.Position.Y:F3}, {place2.Position.Z:F3}) Reason({byReason}) Err(0)"));
            return false;
        }
        // The original tests kind 0 again before it fires kind 2.
        if (!IsEventBlocked(Events.GameEvents.KindBefore, Events.GameEvents.EnterWorld))
            FireEvent(Events.GameEvents.KindAfter, Events.GameEvents.EnterWorld, new Events.GameEventArg().WriteObject(this));
        byte byResult = World.OnObjectEnter(wLayerID, this);
        if (byResult == 1)
            return true;
        Diagnostics.AssertFail("CGObj::EnterWorld: instance world");
        Diagnostics.Log(LogFlags.FatalToFile,
            $"CGame::EnterWorld Instance GameWorld Enter Failed!!! GAMEWORLDID[{wWorldID},{wLayerID}] error[{byResult}]");
        return false;
    }

    /// <summary>
    /// CGObj::vf217 (0x485150): event 4 of kind 0, then the object leaves its block (the players
    /// around it are told) and its region, then event 4 of kind 2. Only the first event while the
    /// game is closing (<paramref name="bClosing"/>); no kind 2 event for an object without a block.
    /// </summary>
    public virtual void LeaveWorld(bool bClosing = false)
    {
        FireObjectEvent(Events.GameEvents.KindBefore, Events.GameEvents.LeaveWorld);
        if (bClosing)
            return;
        if (Block == null)
        {
            Region = null;
            return;
        }
        ChangeBlock(null, false, 0);
        Region = null;
        Block = null;
        FireObjectEvent(Events.GameEvents.KindAfter, Events.GameEvents.LeaveWorld);
    }

    /// <summary>
    /// CGObj::vf231 (0x485740): <see cref="PlaceReason.Teleport"/> places the object without the move
    /// check (its block is left first); any other reason resolves the move on the mesh first (a
    /// refused move: 0). 2 after a clean move, 1 after a collision, 0 when refused.
    /// </summary>
    public virtual int MoveToPlace(NavPlace place, byte byReason)
    {
        GameMap map = Map!;
        NavMoveResult result = NavMoveResult.None;
        if (byReason == PlaceReason.Teleport)
        {
            ChangeBlock(null, false, 0);
            if (!map.Navigation.ResolveCell(ref place, this))
                return 0;
            Place = place;
            Region = null;
            Block = null;
        }
        else
        {
            result = map.Navigation.ResolveMove(IsPlayer || IsCos ? 1 : 0, MoveFlags, ref Place, ref place, null, this);
            if ((result & NavMoveResult.Refused) != 0)
            {
                OnMoveRefused();
                return 0;
            }
        }
        if (!UpdatePlace(place, byReason))
            return 0;
        if ((result & NavMoveResult.Collided) == 0)
            return 2;
        OnMoveCollided();
        return 1;
    }

    /// <summary>
    /// sub_4858E0: the place is taken when the current block keeps it (or for reason 3); otherwise
    /// the region of the place is entered. A region the object may not change to or enter refuses;
    /// an inactive region (another server's) moves a player there instead (<see cref="MoveToOtherServer"/>).
    /// </summary>
    private bool UpdatePlace(NavPlace place, byte byReason)
    {
        if (place.Cell == null)
            return false;
        if (Block != null)
        {
            if (Place.Region != place.Region && byReason != PlaceReason.Forced && Block.Contains(place))
                Diagnostics.AssertFail("CGObj::UpdatePlace: the block keeps a place of another region");
            if (byReason == PlaceReason.Forced || Block.Contains(place))
            {
                Place = place;
                return true;
            }
        }
        Region? region = Map!.FindRegion(WorldID, place.Region.Value);
        if (region == null)
            return false;
        bool bSetRegion = false;
        if (region != Region)
        {
            if (Region != null && !CanChangeRegion(Region, region))
                return false;
            if (!region.CanEnter(this, Region))
                return false;
            if (!region.IsActive)
            {
                if (!IsPlayer)
                {
                    Diagnostics.AssertFail("CGObj::UpdatePlace: inactive region");
                    return false;
                }
                MoveToOtherServer(region.RegionID, place.Position);
                return true;
            }
            bSetRegion = true;
        }
        Place = place;
        if (bSetRegion)
            SetRegion(region);
        MessageBlock? block = region.FindBlock(Place);
        if (block == null)
            Diagnostics.AssertFail("CGObj::UpdatePlace: no block");
        ChangeBlock(block, bSetRegion, byReason != 0 ? byReason : PlaceReason.RegionChange);
        return true;
    }

    /// <summary>CGObj::SetRegion (slot 235): the object's region (UpdatePlace, once the place is taken).</summary>
    protected virtual void SetRegion(Region region) => Region = region;

    /// <summary>
    /// CGObj::vf236 (0x485BB0): the object leaves its block towards <paramref name="to"/>, enters
    /// <paramref name="to"/> coming from its old block, then keeps it (slot 299).
    /// </summary>
    protected virtual void ChangeBlock(MessageBlock? to, bool bSetRegion, byte byReason)
    {
        MessageBlock? from = Block;
        from?.RemoveObject(this, to);
        to?.AddObject(this, from, byReason);
        OnBlockLinkChanging(to);
        Block = to;
        OnBlockLinkChanged();
    }

    /// <summary>The end of slot 299 (SetRegionLink) after the object keeps its new block (CGObjChar: the relations hear of it).</summary>
    protected virtual void OnBlockLinkChanged()
    {
    }

    /// <summary>
    /// The start of slot 299 (SetRegionLink) before the object keeps <paramref name="to"/>:
    /// <see cref="Block"/> is still the old block. A player stores its position here.
    /// </summary>
    protected virtual void OnBlockLinkChanging(MessageBlock? to)
    {
    }

    /// <summary>
    /// CGObj::SendToRegion (0x484D90): the message to the players of the object's layer in its block
    /// and the blocks that see it; nothing outside the world. The message is marked read.
    /// </summary>
    public void SendToBlock(Msg msg)
    {
        Block?.SendToLayer(LayerID, msg);
        msg.SkipRemaining();
    }

    /// <summary>
    /// CGObj::vf220 (0x559C70 in the base: 0): the object may go from one region to another. Objects
    /// that move (characters) allow it.
    /// </summary>
    public virtual bool CanChangeRegion(Region from, Region to) => false;

    /// <summary>CGObj::vf221: the object may enter a proxy terrain region (none in the base).</summary>
    public virtual bool CanEnterProxyTerrain => false;

    /// <summary>CGObj::vf226 (SetSpawnLifeState): the state of the object when it enters the world.</summary>
    protected virtual void OnSpawn()
    {
    }

    /// <summary>
    /// RaiseEvent2(10, 0, player) of the blocks (WorldLayerObjContainer.cpp:913 / 920): a player got
    /// the spawn data of this NPC (the blocks call it for NPCs only); its quest handlers show their
    /// marks to him. The original raises it only when the viewer is a player character.
    /// </summary>
    public virtual void OnSeenBy(PlayerObject player)
    {
        if (player is PlayerCharacter)
            RaiseEvent2(10, 0, player);
    }

    /// <summary>The display effect of a refused move ("MoveTo bad region" of the original; characters show it).</summary>
    protected virtual void OnMoveRefused()
    {
    }

    /// <summary>The display effect of a collided move (characters show it).</summary>
    protected virtual void OnMoveCollided()
    {
    }

    /// <summary>
    /// CGObj::vf222 with mode 3: a player walked into a region of another game server and is moved
    /// there (<see cref="PlayerCharacter"/>); only a player gets here (UpdatePlace asserts otherwise).
    /// </summary>
    protected virtual void MoveToOtherServer(ushort wRegionID, Vector3 position)
    {
    }

    /// <summary>
    /// CGObj::vf294 with mode 2: the spawn data of the object, as the clients around it get it in
    /// 0x3015 and 0x3019.
    /// </summary>
    public abstract void WriteSpawn(SpawnWriter writer);

    /// <summary>The DWORD a dropped item adds to 0x3015 (CGItem +0x154, reasons 5 and 6).</summary>
    public virtual uint DropOwnerData => 0;

    /// <summary>
    /// CGObj::vf214 (0x484A80): the object leaves the world and lets its game ID go.
    /// </summary>
    /// <remarks>
    /// Deviation: the original also gives a non-pet's record back to its table's pool. The port's
    /// records are collected by the GC and DBTable.FreeRecord only clears the owner and counts, so
    /// the record is left alone.
    /// </remarks>
    public virtual void Release(GameObjectIds ids, bool bClosing = false)
    {
        LeaveWorld(bClosing);
        World = null;
        Layer = null;
        if (GameID != 0)
        {
            ids.Release(GameID);
            GameID = 0;
        }
        DetachCustomTeleport();
        _interactions?.Clear();
        ReleaseEventHandlers();
    }

    /// <inheritdoc/>
    public override string ToString() => $"#{GameID} {Ref?.CodeName128}";
}
