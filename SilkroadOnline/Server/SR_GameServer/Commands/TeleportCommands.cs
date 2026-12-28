using System.Numerics;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The NPC teleports of a player (GObjPC_MsgHandler.cpp: OnTeleportRelayReq 0x705A,
/// OnReturnToSavedPlaceReq 0x751D; GObjPC.cpp: CGObjPC::OnTeleportRequest, the answer of the shard
/// manager's relay 0xBCE6 type 5).
/// </summary>
/// <remarks>
/// The teleport NPC may be a structure (CGObjStruct: the teleport buildings and gates).
/// Not ported yet (noted once): the event 0x26 of the teleport done (RaiseEvent2 of the event
/// handlers: the quest events).
/// </remarks>
public static class TeleportCommands
{
    /// <summary>MSG_TELEPORT_ANSWER.</summary>
    public const ushort MsgTeleportAnswer = 0xB05A;
    /// <summary>MSG_RETURN_SAVED_ACK.</summary>
    public const ushort MsgReturnSavedAck = 0xB51D;
    /// <summary>MSG_SM_TELEPORT_RELAY: the relay to the shard manager.</summary>
    public const ushort MsgShardTeleportRelay = 0x7CE6;
    /// <summary>SM_TELEPORT_RELAY_KIND.</summary>
    public const byte ShardTeleportRelayKind = 4;

    /// <summary>TELEPORT_KIND_*.</summary>
    public const byte KindTown = 1, KindLink = 2, KindSpawn = 3, KindReturn = 5;

    /// <summary>TELEPORT_ERROR_*.</summary>
    public const ushort ErrorInvalid = 2, ErrorFailed = 3, ErrorNoGold = 0x1C07, ErrorUnknownKind = 0x1C0F, ErrorHasCart = 0x1C10,
        ErrorCartTooFar = 0x1C13, ErrorTeleporting = 0x1C14, ErrorBlocked = 0x1C17, ErrorTrijob = 0x1C18,
        ErrorLevel = 0x1C20, ErrorNoReturnPoint = 0x1C21, ErrorNotAllowed = 0x1C2F, ErrorWorldRefused = 0x1C31,
        ErrorStructInWorld = 0x1C16, ErrorFortress = 0x1C1D;

    /// <summary>CALL_ERROR_* of the return to the saved place.</summary>
    public const ushort CallErrorFailed = 2, CallErrorInvalid = 3, CallErrorCart = 0x1C10, CallErrorDead = 0x1C36;

    /// <summary>TELEPORT_FILTER_NPCNPC / TELEPORT_FILTER_OTHER.</summary>
    public const uint FilterNpcNpc = 0x146, FilterOther = 0x30;
    /// <summary>TELEPORT_FREE_LEVEL / TELEPORT_FREE_LEVEL2.</summary>
    public const byte FreeLevel = 20, FreeLevel2 = 10;
    /// <summary>TELEPORT_MAX_CART_DISTANCE.</summary>
    public const double MaxCartDistance = 1000.0;
    /// <summary>QB_BLOCK_TELEPORT / QB_BLOCK_RETURN.</summary>
    public const uint QuestBlockTeleport = 0x40000, QuestBlockReturn = 0x20000;
    /// <summary>NPC_INTERACTION_RETURN.</summary>
    public const byte NpcInteractionReturn = 41;
    /// <summary>The job suit slot; the move mode of a teleport.</summary>
    private const int JobSuitSlot = 8;
    private const byte MoveModeTeleport = 2;

    private static int s_nEventNoted;

    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(0x705A, OnTeleportRelayRequest);
        table.RegisterPlayer(0x751D, OnReturnToSavedPlaceRequest);
    }

    // The target NPC of a teleport request (CGame::FindObjectByID, the filter of its kind, FindTarget).
    private static ushort FindTeleportNpc(Game game, PlayerCharacter pc, uint dwTargetID, out GameObject? npc)
    {
        npc = game.FindObject(dwTargetID);
        if (npc == null)
            return 0;
        uint dwFilter = npc.IsNpcNpc ? FilterNpcNpc : FilterOther;
        if (pc.TeleportState != 0)
            return ErrorTeleporting;
        ushort wResult = pc.FindTargetObject(game, dwTargetID, dwFilter, out npc);
        if (wResult != 1 || npc == null)
            return wResult;
        // CGObj::HasAnyInteraction_8_28_9_30.
        if (!npc.HasInteraction(8) && !npc.HasInteraction(0x1C) && !npc.HasInteraction(9) && !npc.HasInteraction(0x1E))
            return ErrorFailed;
        return 1;
    }

    // CGObjPC::GetTeleportPoint (AJ_POINT_RECORD::Get48): the GenRegion / GenPos / GenWorldID of a teleport.
    private static void GetTeleportPoint(RefTeleport teleport, out ushort wRegion, out Vector3 pos, out ushort wWorld)
    {
        wRegion = teleport.GenRegion?.RegionID ?? 0;
        pos = new Vector3(teleport.GenPosX, teleport.GenPosY, teleport.GenPosZ);
        wWorld = teleport.GenWorldID;
    }

    // The fee of a link: none up to the free levels, plus the fortress tax of an NPC of a fortress
    // (CGObj::GetFortressTax of the player's guild, truncated to a DWORD).
    private static uint LinkFee(Game game, PlayerCharacter pc, GameObject npc, RefTeleLink link)
    {
        uint dwFee = link.Fee;
        if (pc.GetMaxLevel() <= FreeLevel)
            dwFee = 0;
        if (pc.GetMaxLevel() <= FreeLevel2)
            dwFee = 0;
        if (npc.HasFortressID)
            dwFee += unchecked((uint)npc.GetFortressTax(game, pc.GuildID, dwFee));
        return dwFee;
    }

    /// <summary>
    /// CGObjPC::OnTeleportRelayReq (0x705A {DWORD NPC, BYTE kind, ...}): the checks of the request
    /// before the shard manager relays it: no NPC ends it silently; teleporting 0x1C14; the target
    /// (FindTarget) and its teleport interactions (3); then by kind: 1 the town; 2 the link (2
    /// without it, the gold 0x1C07, the target world's CheckEnter and entry kind: 1 its layer, 3 the
    /// relay entry (15 logs "CREATE GAMEWORLD SUCCESSED!!!" and ends), 30 0x1C31; a world result
    /// becomes its error, <see cref="GameWorldManager.ToErrorCode"/>); 3 the point of the NPC's custom
    /// teleport (<see cref="SpawnInfo.GetTarget"/>, 2 when refused; its world key relays); 5 a return point 2 / 3 (2, 0x1C21 without a region); another 0x1C0F. A relay goes to the
    /// shard manager as 0x7CE6 {4, DWORD key, DWORD JID, the whole request} (3 without the shard
    /// manager); an error answers 0xB05A.
    /// </summary>
    public static void OnTeleportRelayRequest(Game game, PlayerCharacter pc, Msg msg)
    {
        byte[] request = msg.UnreadSpan.ToArray();
        uint dwTargetID = msg.ReadUInt32();
        byte byKind = msg.ReadByte();
        uint dwKey = GameWorldManager.MakeKey(1, 1);
        ushort wResult = FindTeleportNpc(game, pc, dwTargetID, out GameObject? npc);
        if (wResult == 0)
        {
            msg.SkipRemaining();
            return;
        }
        if (wResult == 1 && npc != null)
        {
            bool bRelay = false;
            switch (byKind)
            {
                case KindTown:
                    bRelay = true;
                    break;
                case KindLink:
                {
                    uint dwLinkID = msg.ReadUInt32();
                    RefTeleLink? link = npc.Ref?.Teleport?.FindLink(dwLinkID);
                    if (link?.TargetTeleport is not { } target)
                    {
                        wResult = ErrorInvalid;
                        break;
                    }
                    uint dwFee = LinkFee(game, pc, npc, link);
                    if (pc.Record.RemainGold < dwFee)
                    {
                        msg.SkipRemaining();
                        wResult = ErrorNoGold;
                        break;
                    }
                    GetTeleportPoint(target, out _, out _, out ushort wWorldID);
                    if (game.Worlds.FindWorld(wWorldID) is not { } world)
                    {
                        wResult = ErrorInvalid;
                        break;
                    }
                    ushort wInstance = 0;
                    ushort wEntry = world.CheckEnter(pc, 0);
                    if (wEntry == 1)
                    {
                        switch (world.GetEntryKind(game, pc, ref wInstance))
                        {
                            case 1:
                                dwKey = GameWorldManager.MakeKey(world.ID, wInstance);
                                bRelay = true;
                                break;
                            case 3:
                                wEntry = world.CreateRelayEntry(game, pc, ref wInstance);
                                if (wEntry == 1)
                                {
                                    dwKey = GameWorldManager.MakeKey(world.ID, wInstance);
                                    bRelay = true;
                                }
                                else if (wEntry == 15)
                                {
                                    Diagnostics.Log(LogFlags.Fatal, "CREATE GAMEWORLD SUCCESSED!!!");
                                    msg.SkipRemaining();
                                    return;
                                }
                                break;
                            case 30:
                                wResult = ErrorWorldRefused;
                                break;
                            default:
                                Diagnostics.AssertFail("CGObjPC::OnTeleportRelayReq: entry kind");
                                wResult = ErrorInvalid;
                                break;
                        }
                        if (bRelay || wEntry == 1)
                            break;
                    }
                    wResult = GameWorldManager.ToErrorCode(wEntry);
                    break;
                }
                case KindSpawn:
                {
                    byte byPoint = msg.ReadByte();
                    if (!npc.SpawnInfo.GetTarget(byPoint, pc, out uint dwSpawnKey, out _, out _))
                    {
                        wResult = ErrorInvalid;
                        break;
                    }
                    dwKey = dwSpawnKey;
                    bRelay = true;
                    break;
                }
                case KindReturn:
                {
                    byte byPoint = msg.ReadByte();
                    if (byPoint is not 2 and not 3)
                    {
                        wResult = ErrorInvalid;
                        break;
                    }
                    ushort wRegion, wWorld;
                    bool bFound = byPoint == 2
                        ? pc.GetReturnPointA(out wRegion, out _, out wWorld)
                        : pc.GetReturnPointB(out wRegion, out _, out wWorld);
                    if (!bFound)
                    {
                        wResult = ErrorInvalid;
                        break;
                    }
                    if (wRegion == 0)
                    {
                        wResult = ErrorNoReturnPoint;
                        break;
                    }
                    dwKey = GameWorldManager.MakeKey(wWorld, 1);
                    bRelay = true;
                    break;
                }
                default:
                    wResult = ErrorUnknownKind;
                    break;
            }
            if (bRelay)
            {
                Msg relay = new(MsgShardTeleportRelay);
                relay.WriteByte(ShardTeleportRelayKind).WriteUInt32(dwKey).WriteUInt32(pc.JID).WriteBytes(request);
                msg.SkipRemaining();
                if (!game.ShardManagerSender(relay))
                {
                    pc.SendError(MsgTeleportAnswer, ErrorFailed);
                    return;
                }
                return;
            }
        }
        msg.SkipRemaining();
        pc.SendError(MsgTeleportAnswer, wResult);
    }

    // SendTeleportError: the rest of the request is skipped, then {2, error}.
    private static void SendTeleportError(PlayerCharacter pc, Msg msg, ushort wError)
    {
        msg.SkipRemaining();
        pc.SendError(MsgTeleportAnswer, wError);
    }

    // SendTeleportDone: the town and link teleports log LogChar(11, 3, 0); 0xB05A {1}.
    private static void SendTeleportDone(Game game, PlayerCharacter pc, byte byKind)
    {
        if (byKind is KindTown or KindLink)
            game.Services.Log.LogChar(null, pc, 11, 3, 0);
        GameWorld.NoteOnce(ref s_nEventNoted, "the event 0x26 of a teleport done (RaiseEvent2, the event handlers)");
        if (pc.AllocClientMsg(MsgTeleportAnswer) is { } ack)
        {
            ack.WriteByte(1);
            pc.SendClientMsg(ack);
        }
    }

    /// <summary>
    /// CGObjPC::OnTeleportRequest (GObjPC.cpp:11188; the relay the shard manager answered 0xBCE6 type
    /// 5 with 1): {DWORD NPC, BYTE kind, ...} as in <see cref="OnTeleportRelayRequest"/>, now done:
    /// 1 the town (a cart 0x1C10; ReturnToTown); 2 the link (the quest block at a structure 0x1C17, a
    /// cart more than 1000 away 0x1C13, the link 2, "GATE_TD" (blocked 0x1C17, a trader or hunter
    /// 0x1C18), <see cref="PlayerCharacter.CheckTeleportLink"/>, the gold 0x1C07, the world's
    /// CheckEnter / entry kind / CreateEntry (15 logs "CREATE GAMEWORLD SUCCESSED!!!"), the job gates
    /// of the temple (0x1C2F without the suit), the layer (2, closing 0x1C2F), the move (3), the fee
    /// but at GATE_TD, the part above the link's fee to the fortress); 3 the custom teleport of the NPC
    /// (<see cref="OnSpawnTeleport"/>); 5 the return point (interaction 0x1E 3,
    /// blocked 0x1C17, cart 0x1C10, max level above 20 0x1C20, point 2 / 3, 0x1C21 without a region,
    /// the move to layer 1 of its world, 2 when it fails); another 0x1C0F. Done answers 0xB05A {1}.
    /// </summary>
    public static void OnTeleportRequest(Game game, PlayerCharacter pc, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        byte byKind = msg.ReadByte();
        ushort wResult = FindTeleportNpc(game, pc, dwTargetID, out GameObject? npc);
        if (wResult == 0)
        {
            msg.SkipRemaining();
            return;
        }
        if (wResult != 1 || npc == null)
        {
            SendTeleportError(pc, msg, wResult);
            return;
        }
        switch (byKind)
        {
            case KindTown:
                if (pc.CosMgr.HasCart)
                {
                    SendTeleportError(pc, msg, ErrorHasCart);
                    return;
                }
                pc.ReturnToTown(game, 0);
                SendTeleportDone(game, pc, byKind);
                return;
            case KindLink:
                OnLinkTeleport(game, pc, npc, msg, byKind);
                return;
            case KindSpawn:
                if (pc.HasInteraction(0x1C))
                {
                    SendTeleportError(pc, msg, ErrorFailed);
                    return;
                }
                if (pc.IsQuestBlocked(QuestBlockTeleport))
                {
                    SendTeleportError(pc, msg, ErrorBlocked);
                    return;
                }
                if (pc.CosMgr.HasCart)
                {
                    SendTeleportError(pc, msg, ErrorHasCart);
                    return;
                }
                OnSpawnTeleport(game, pc, npc, msg, byKind);
                return;
            case KindReturn:
            {
                if (pc.HasInteraction(0x1E))
                {
                    SendTeleportError(pc, msg, ErrorFailed);
                    return;
                }
                if (pc.IsQuestBlocked(QuestBlockTeleport))
                {
                    SendTeleportError(pc, msg, ErrorBlocked);
                    return;
                }
                if (pc.CosMgr.HasCart)
                {
                    SendTeleportError(pc, msg, ErrorHasCart);
                    return;
                }
                if (pc.GetMaxLevel() > FreeLevel)
                {
                    SendTeleportError(pc, msg, ErrorLevel);
                    return;
                }
                byte byPoint = msg.ReadByte();
                if (byPoint is not 2 and not 3)
                {
                    SendTeleportError(pc, msg, ErrorInvalid);
                    return;
                }
                ushort wRegion, wWorld;
                Vector3 pos;
                bool bFound = byPoint == 2
                    ? pc.GetReturnPointA(out wRegion, out pos, out wWorld)
                    : pc.GetReturnPointB(out wRegion, out pos, out wWorld);
                if (!bFound)
                {
                    SendTeleportError(pc, msg, ErrorInvalid);
                    return;
                }
                if (wRegion == 0)
                {
                    SendTeleportError(pc, msg, ErrorNoReturnPoint);
                    return;
                }
                if (!game.MovePlayer(pc, wWorld, 1, wRegion, pos, MoveModeTeleport))
                {
                    SendTeleportError(pc, msg, ErrorInvalid);
                    return;
                }
                SendTeleportDone(game, pc, byKind);
                return;
            }
            default:
                SendTeleportError(pc, msg, ErrorUnknownKind);
                return;
        }
    }

    // The link teleport of CGObjPC::OnTeleportRequest (TELEPORT_KIND_LINK).
    private static void OnLinkTeleport(Game game, PlayerCharacter pc, GameObject npc, Msg msg, byte byKind)
    {
        if (pc.IsQuestBlocked(QuestBlockTeleport) && npc.IsStruct)
        {
            SendTeleportError(pc, msg, ErrorBlocked);
            return;
        }
        if (pc.CosMgr.HasCart)
        {
            if (pc.CosMgr.Cart is not { } cart)
            {
                SendTeleportError(pc, msg, ErrorBlocked);
                return;
            }
            // RegionID::GetOffsetChecked: a field / dungeon mix asserts and leaves the offset (0 here).
            if (!NavMesh.RegionId.TryOffset(cart.Place.Position, cart.Place.Region, pc.Place.Position, pc.Place.Region, out Vector3 offset))
                Diagnostics.AssertFail("RegionID::GetOffsetChecked: field and dungeon");
            if (offset.Length() > MaxCartDistance)
            {
                SendTeleportError(pc, msg, ErrorCartTooFar);
                return;
            }
        }
        uint dwLinkID = msg.ReadUInt32();
        RefTeleLink? link = npc.Ref?.Teleport?.FindLink(dwLinkID);
        if (link?.TargetTeleport is not { } target)
        {
            SendTeleportError(pc, msg, ErrorInvalid);
            return;
        }
        bool bGateTD = string.Equals(target.CodeName128, "GATE_TD", StringComparison.OrdinalIgnoreCase);
        if (bGateTD)
        {
            if (pc.IsQuestBlocked(QuestBlockTeleport))
            {
                SendTeleportError(pc, msg, ErrorBlocked);
                return;
            }
            byte byJob = pc.TrijobJobType;
            if (byJob is 3 or 1)
            {
                SendTeleportError(pc, msg, ErrorTrijob);
                return;
            }
        }
        ushort wResult = pc.CheckTeleportLink(game, link);
        if (wResult != 1)
        {
            SendTeleportError(pc, msg, wResult);
            return;
        }
        uint dwFee = LinkFee(game, pc, npc, link);
        if (pc.Record.RemainGold < dwFee)
        {
            SendTeleportError(pc, msg, ErrorNoGold);
            return;
        }
        GetTeleportPoint(target, out ushort wRegionID, out Vector3 pos, out ushort wWorldID);
        uint dwKey = GameWorldManager.MakeKey(wWorldID, 1);
        if (game.Worlds.FindWorld(wWorldID) is { Kind: GameWorldKind.Siege })
        {
            // The siege world: the gate structure's admission (CanPassGate), else the owner guild
            // or its alliance (0x1C1D). The teleport row is the one of the link ID.
            uint dwFortressID = game.Siege.FortressIDOfWorld(wWorldID);
            if (game.RefData.FindTeleport(dwLinkID) is not { AssocRefObj: { } assoc })
            {
                SendTeleportError(pc, msg, ErrorInvalid);
                return;
            }
            if (RefTypeID.Is(assoc.TypeID, 0, 4, 1, 1, 1))
            {
                if (!game.Siege.CanPassGate(dwFortressID, pc, out ushort wGateError))
                {
                    SendTeleportError(pc, msg, wGateError);
                    return;
                }
            }
            else if (!game.Siege.Sub6353F0(dwFortressID, pc.GuildID) && !game.Siege.Sub635440(dwFortressID, pc.GuildID))
            {
                SendTeleportError(pc, msg, ErrorFortress);
                return;
            }
        }
        else if (((pc.WorldID == 1 && wWorldID == 1) || npc.Place.Region.Value == 0x8002) && pc.PKState == 2 && npc.IsStruct)
        {
            SendTeleportError(pc, msg, ErrorStructInWorld);
            return;
        }
        if (game.Worlds.FindWorld(wWorldID) is not { } world)
        {
            SendTeleportError(pc, msg, ErrorInvalid);
            return;
        }
        ushort wInstance = 0;
        ushort wEntry = world.CheckEnter(pc, 0);
        if (wEntry == 1)
        {
            switch (world.GetEntryKind(game, pc, ref wInstance))
            {
                case 1:
                    dwKey = GameWorldManager.MakeKey(world.ID, wInstance);
                    break;
                case 3:
                    wEntry = world.CreateEntry(game, pc, ref wInstance);
                    if (wEntry == 15)
                    {
                        Diagnostics.Log(LogFlags.Fatal, "CREATE GAMEWORLD SUCCESSED!!!");
                        msg.SkipRemaining();
                        return;
                    }
                    if (wEntry == 1)
                        dwKey = GameWorldManager.MakeKey(world.ID, wInstance);
                    break;
                case 30:
                    SendTeleportError(pc, msg, ErrorWorldRefused);
                    return;
                default:
                    Diagnostics.AssertFail("CGObjPC::OnTeleportRequest: entry kind");
                    SendTeleportError(pc, msg, ErrorInvalid);
                    return;
            }
        }
        if (wEntry != 1)
        {
            SendTeleportError(pc, msg, GameWorldManager.ToErrorCode(wEntry));
            return;
        }
        if (string.Equals(target.CodeName128, "GATE_TEMPLE_MERCHANT_HUNTER_GATE", StringComparison.OrdinalIgnoreCase))
        {
            if (pc.Inventory[JobSuitSlot] is not { } suit || (!RefTypeID.Is(suit.TypeID, 0, 3, 1, 7, 3) && !suit.IsTraderSuit))
            {
                SendTeleportError(pc, msg, ErrorNotAllowed);
                return;
            }
        }
        else if (string.Equals(target.CodeName128, "GATE_TEMPLE_THIEF_GATE", StringComparison.OrdinalIgnoreCase))
        {
            if (pc.Inventory[JobSuitSlot] is not { IsJobSuitType2: true })
            {
                SendTeleportError(pc, msg, ErrorNotAllowed);
                return;
            }
        }
        if (world.GetLayer((ushort)(dwKey >> 16)) is not { } layer)
        {
            SendTeleportError(pc, msg, ErrorInvalid);
            return;
        }
        if (layer.IsClosing)
        {
            SendTeleportError(pc, msg, ErrorNotAllowed);
            return;
        }
        if (!game.MovePlayer(pc, unchecked((ushort)dwKey), (ushort)(dwKey >> 16), wRegionID, pos, MoveModeTeleport))
        {
            SendTeleportError(pc, msg, ErrorFailed);
            return;
        }
        if (!bGateTD)
        {
            if (npc.HasFortressID && link.Fee < dwFee)
                npc.AddFortressTax(game, dwFee - link.Fee);
            pc.OffsetGold(game.Services.Log, -(long)dwFee, 7, 1, 0);
        }
        SendTeleportDone(game, pc, byKind);
    }

    /// <summary>
    /// The custom teleport of CGObjPC::OnTeleportRequest (TELEPORT_KIND_SPAWN, after the
    /// interaction, block and cart checks): the NPC's spawn description must let the player through
    /// (0x1C2F); the point (BYTE) gives the world key, region and position (2); the world of the key
    /// must exist (2) and let him in (CheckEnter of the instance; its error). The first link of the
    /// NPC's reference teleport with RunTimeTeleportMethod 1 (and a target) is checked
    /// (<see cref="PlayerCharacter.CheckTeleportLink"/>) and creates an instance world of layer 1
    /// for the player (a party of entry type 6: its members' JIDs) instead of the move (0x1C31 when
    /// that fails); otherwise the move (MOVE_MODE_TELEPORT, 3 when it fails) and the done answer.
    /// </summary>
    private static void OnSpawnTeleport(Game game, PlayerCharacter pc, GameObject npc, Msg msg, byte byKind)
    {
        SpawnInfo info = npc.SpawnInfo;
        if (!info.Check(pc))
        {
            SendTeleportError(pc, msg, ErrorNotAllowed);
            return;
        }
        byte byPoint = msg.ReadByte();
        if (!info.GetTarget(byPoint, pc, out uint dwKey, out ushort wRegion, out Vector3 pos))
        {
            SendTeleportError(pc, msg, ErrorInvalid);
            return;
        }
        RefObjCommon? refObj = npc.Ref != null ? game.RefData.FindRefObj(npc.Ref.ID) : null;
        if (game.Worlds.FindWorld(unchecked((ushort)dwKey)) is not { } world)
        {
            SendTeleportError(pc, msg, ErrorInvalid);
            return;
        }
        ushort wEntry = world.CheckEnter(pc, (ushort)(dwKey >> 16));
        if (wEntry != 1)
        {
            SendTeleportError(pc, msg, GameWorldManager.ToErrorCode(wEntry));
            return;
        }
        if (refObj?.Teleport is { } teleport)
        {
            RefTeleLink? link = null;
            foreach (RefTeleLink candidate in teleport.Links)
            {
                if (candidate.TargetTeleport != null && candidate.RunTimeTeleportMethod == 1)
                {
                    link = candidate;
                    break;
                }
            }
            if (link != null)
            {
                ushort wResult = pc.CheckTeleportLink(game, link);
                if (wResult != 1)
                {
                    SendTeleportError(pc, msg, wResult);
                    return;
                }
                ushort wWorldID = unchecked((ushort)dwKey);
                if (game.Worlds.FindWorld(wWorldID)?.Ref is not { } worldRef)
                {
                    Diagnostics.AssertFail("CGObjPC::OnTeleportRequest: no world reference");
                    return;
                }
                GameWorldCreateParam param = new()
                {
                    Dw0 = pc.JID,
                    B4 = worldRef.WorldEntryType,
                    Dw8 = 0,
                    B12 = worldRef.WorldEntranceType,
                    B13 = worldRef.WorldLeaveType,
                    Duration = unchecked((uint)worldRef.WorldDurationTime),
                    EmptyRemainTime = unchecked((uint)worldRef.WorldEmptyRemainTime),
                    B24 = 0,
                };
                if (pc.Party is { } party && worldRef.WorldEntryType == 6)
                {
                    foreach (Social.Parties.PartyMember member in party.Members)
                        param.Params.Add(member.JID);
                }
                else
                {
                    param.Params.Add(pc.JID);
                }
                if (game.Worlds.CreateInstanceWorld(game, pc, GameWorldManager.MakeKey(wWorldID, 1), param) != 1)
                    SendTeleportError(pc, msg, ErrorWorldRefused);
                return;
            }
        }
        if (!game.MovePlayer(pc, unchecked((ushort)dwKey), (ushort)(dwKey >> 16), wRegion, pos, MoveModeTeleport))
        {
            SendTeleportError(pc, msg, ErrorFailed);
            return;
        }
        SendTeleportDone(game, pc, byKind);
    }

    /// <summary>
    /// CGObjPC::OnReturnToSavedPlaceReq (0x751D {DWORD NPC}): at a return NPC (interaction 41; else
    /// 3), not blocked (QB_BLOCK_RETURN 2), not dead (0x1C36), without a cart (0x1C10), not trading
    /// or in a stall (state byte 6 above 1: 2): the saved place's world must be one to return to (2)
    /// and let him in (CheckEnter layer 1; its error); the move to layer 1 of it (2 when it fails);
    /// 0xB51D {1}.
    /// </summary>
    public static void OnReturnToSavedPlaceRequest(Game game, PlayerCharacter pc, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        if (pc.FindTarget(game, dwTargetID, FilterNpcNpc, out CharacterObject? npc) != 1 || npc == null || !npc.IsNpcNpc
            || !npc.HasInteraction(NpcInteractionReturn))
        {
            ExchangeCommands.SendRefused(pc, msg, MsgReturnSavedAck, CallErrorInvalid);
            return;
        }
        if (pc.IsQuestBlocked(QuestBlockReturn))
        {
            ExchangeCommands.SendRefused(pc, msg, MsgReturnSavedAck, CallErrorFailed);
            return;
        }
        if (pc.LifeState == 2)
        {
            ExchangeCommands.SendRefused(pc, msg, MsgReturnSavedAck, CallErrorDead);
            return;
        }
        if (pc.CosMgr.HasCart)
        {
            ExchangeCommands.SendRefused(pc, msg, MsgReturnSavedAck, CallErrorCart);
            return;
        }
        if (pc.StallState > 1)
        {
            ExchangeCommands.SendRefused(pc, msg, MsgReturnSavedAck, CallErrorFailed);
            return;
        }
        pc.GetSavedPlace(out ushort wRegion, out Vector3 pos, out ushort wWorld);
        GameWorld? world = game.Worlds.FindWorld(wWorld);
        if (!game.Worlds.CanReturnTo(wWorld) || world == null)
        {
            ExchangeCommands.SendRefused(pc, msg, MsgReturnSavedAck, CallErrorFailed);
            return;
        }
        ushort wEntry = world.CheckEnter(pc, 1);
        if (wEntry != 1)
        {
            ExchangeCommands.SendRefused(pc, msg, MsgReturnSavedAck, GameWorldManager.ToErrorCode(wEntry));
            return;
        }
        if (!game.MovePlayer(pc, wWorld, 1, wRegion, pos, MoveModeTeleport))
        {
            ExchangeCommands.SendRefused(pc, msg, MsgReturnSavedAck, CallErrorFailed);
            return;
        }
        if (pc.AllocClientMsg(MsgReturnSavedAck) is { } ack)
        {
            ack.WriteByte(1);
            pc.SendClientMsg(ack);
        }
    }
}
