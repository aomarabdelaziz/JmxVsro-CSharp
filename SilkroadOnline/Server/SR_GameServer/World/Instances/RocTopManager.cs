using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Instances;

/// <summary>
/// The Roc top manager (CManager_D6A9F8, RocTopManager.cpp; the static object 0xD159D0,
/// g_pRocTopManager): the world key of the open Roc top world, its open state and the counter of
/// the seal stone monsters; it opens and closes the Roc top world with the gate of
/// STORE_RC_TAHOMET_GATE.
/// </summary>
/// <remarks>
/// <para>An object of <see cref="GameWorldManager"/> (<see cref="GameWorldManager.RocTop"/>) instead
/// of the static object; the methods that reach the game take the <see cref="Game"/>.</para>
/// <para>
/// The helpers of the Roc world event handlers (SpawnMonster sub_64A9A0, CreateStruct sub_64ABC0,
/// SendToLayer sub_64AD00, ExpelUsersToMountainGate sub_64AEE0) are the static methods of this
/// class (the ROCTOP handlers: <see cref="RocTopWorldEventHandlers"/>). Not ported yet: the caller
/// of <see cref="Open"/> / <see cref="Close"/>, the schedule job CGameSJ_Roc (the GameSJ_* schedule
/// jobs are not ported).
/// </para>
/// </remarks>
public sealed class RocTopManager
{
    /// <summary>The Roc top world.</summary>
    public const string WorldCodeName = "INS_ROC_TOP";
    /// <summary>The structure of the Roc gate.</summary>
    public const string GateCodeName = "STORE_RC_TAHOMET_GATE";
    /// <summary>The target teleport of the gate's link.</summary>
    public const string GateLinkCodeName = "GATE_RC_ROC_GATE";
    /// <summary>The notice of the open world.</summary>
    public const string NoticeAppear = "UIIT_MSG_QUEST_ROC_APPEAR";
    /// <summary>The notice of the closed world.</summary>
    public const string NoticeDisappear = "UIIT_MSG_QUEST_ROC_DISAPPEAR";

    /// <summary>+00 m_dw00: 1 while closed (after the construction), 0 once the world opened.</summary>
    public uint Closed { get; private set; } = 1;
    /// <summary>+04 m_WorldKey.wWorldID ({ 1, 1 } after the construction).</summary>
    public ushort WorldID { get; private set; } = 1;
    /// <summary>+06 m_WorldKey.wLayer.</summary>
    public ushort LayerID { get; private set; } = 1;
    /// <summary>+18 m_n18: the counter of the seal stone monsters (8 once the world opened).</summary>
    public int Counter18 { get; private set; }

    /// <summary>CGameWorld_RocTop::SetField_0x1 (0x64A980): the world key (WORD world, WORD layer) of the open Roc top world.</summary>
    public uint SetWorldKey(uint dwKey)
    {
        WorldID = unchecked((ushort)dwKey);
        LayerID = unchecked((ushort)(dwKey >> 16));
        return dwKey;
    }

    /// <summary>sub_64A990 (GetWorldKey): the world key as a DWORD.</summary>
    public uint WorldKey => WorldID | (uint)LayerID << 16;

    /// <summary>sub_64ABA0: the counter +0x18 is 0 or less.</summary>
    public bool IsCounter18Empty => Counter18 <= 0;

    /// <summary>sub_64ABB0: the counter +0x18 loses one.</summary>
    public void DecrementCounter18() => --Counter18;

    /// <summary>
    /// sub_649E90 (Open; CGameSJ_Roc::vf05): the Roc top world opens with the layer
    /// (<see cref="OpenWorld"/>), then the shard manager gets UIIT_MSG_QUEST_ROC_APPEAR. Without the
    /// world's reference "Can't open RocTop instance!! reference data is not exists!!" (asserted).
    /// </summary>
    public void Open(Game game, ushort wLayer)
    {
        if (game.Services.RefData.FindGameWorldByCodeName(WorldCodeName) is not { } refWorld)
        {
            Diagnostics.Log(LogFlags.Fatal, "Can't open RocTop instance!! reference data is not exists!!");
            Diagnostics.AssertFail("CManager_D6A9F8::Open: reference");
            return;
        }
        if (OpenWorld(game, unchecked((uint)refWorld.ID), wLayer))
            SendNotice(game, NoticeAppear);
    }

    /// <summary>sub_64A110 (OpenWorld): <see cref="OpenGate"/>; on success "RocTop gate is now opened!!", "RocWorld opened!", open and the counter 8.</summary>
    public bool OpenWorld(Game game, uint dwWorldID, ushort wLayer)
    {
        if (!OpenGate(game, dwWorldID, wLayer))
            return false;
        Diagnostics.Log(LogFlags.Notify, "RocTop gate is now opened!!");
        Diagnostics.Log(LogFlags.Notify, "RocWorld opened!");
        Closed = 0;
        Counter18 = 8;
        return true;
    }

    /// <summary>
    /// sub_64A150 (OpenGate): the public instance of the world / layer (asserted without one; its
    /// binding asserted to give the same) gets the gate: the link of STORE_RC_TAHOMET_GATE's
    /// teleport to GATE_RC_ROC_GATE (case-insensitive; asserted without one) gives the region and
    /// position of a point of kind 2 in the world / layer, which the gate structure of world 1
    /// takes as its custom teleport (AttachTeleportByCodeNameRef); then the instance's world checks
    /// the layer (slot 47). False without the structure's reference, its teleport or the link, or
    /// when no structure took the teleport.
    /// </summary>
    public bool OpenGate(Game game, uint dwWorldID, ushort wLayer)
    {
        if (unchecked((ushort)dwWorldID) == 0xFFFF)
            Diagnostics.AssertFail("CManager_D6A9F8::OpenGate: world 0xFFFF");
        uint dwKey = unchecked((ushort)dwWorldID) | (uint)wLayer << 16;
        PublicInstanceManager instances = game.Worlds.PublicInstances;
        if (instances.Find(dwKey) is not { } instance)
        {
            Diagnostics.AssertFail("CManager_D6A9F8::OpenGate: no instance");
            return false;
        }
        if (instance != instances.BindWorldLayer(unchecked((ushort)dwKey), unchecked((ushort)(dwKey >> 16))))
            Diagnostics.AssertFail("CManager_D6A9F8::OpenGate: bind");

        if (game.Services.RefData.FindRefObjByCodeName(GateCodeName) is not { Teleport: { } teleport })
            return false;
        RefTeleLink? link = null;
        foreach (RefTeleLink entry in teleport.Links)
        {
            if (entry.TargetTeleport is { } target && string.Equals(target.CodeName128, GateLinkCodeName, StringComparison.OrdinalIgnoreCase))
            {
                link = entry;
                break;
            }
        }
        if (link?.TargetTeleport is not { } gate)
        {
            Diagnostics.AssertFail("CManager_D6A9F8::OpenGate: no link");
            return false;
        }
        ushort wRegionID = gate.GenRegion?.RegionID ?? 0;
        Vector3 pos = new(gate.GenPosX, gate.GenPosY, gate.GenPosZ);
        SpawnInfo info = new();
        info.Condition.Kind = SpawnCondition.NotInSet;
        if (dwWorldID >= 0xFFFF)
            Diagnostics.AssertFail("CManager_D6A9F8::OpenGate: world");
        info.Points.Add(GamePoint.Place(dwKey, wRegionID, pos));
        if (game.AttachTeleportByCodeNameRef(1, GateCodeName, info) == 0)
            return false;
        instance.World?.CheckWorldLayer(game, unchecked((ushort)dwKey), unchecked((ushort)(dwKey >> 16)));
        return true;
    }

    /// <summary>
    /// sub_649FD0 (Close; CGameSJ_Roc::vf07): the Roc top world closes with the layer, the world
    /// closed too (<see cref="CloseWorld"/> with 1), then the shard manager gets
    /// UIIT_MSG_QUEST_ROC_DISAPPEAR. Without the reference as <see cref="Open"/>.
    /// </summary>
    public void Close(Game game, ushort wLayer)
    {
        if (game.Services.RefData.FindGameWorldByCodeName(WorldCodeName) is not { } refWorld)
        {
            Diagnostics.Log(LogFlags.Fatal, "Can't open RocTop instance!! reference data is not exists!!");
            Diagnostics.AssertFail("CManager_D6A9F8::Close: reference");
            return;
        }
        if (CloseWorld(game, unchecked((uint)refWorld.ID), wLayer, true))
            SendNotice(game, NoticeDisappear);
    }

    /// <summary>sub_64A700 (CloseWorld): <see cref="CloseGate"/>; when it worked and the world was open, "RocTop gate is now closed!!" and closed.</summary>
    public bool CloseWorld(Game game, uint dwWorldID, ushort wLayer, bool bCloseWorld)
    {
        if (!CloseGate(game, dwWorldID, wLayer, bCloseWorld) || Closed == 1)
            return false;
        Diagnostics.Log(LogFlags.Notify, "RocTop gate is now closed!!");
        Closed = 1;
        return true;
    }

    /// <summary>
    /// sub_64A740 (CloseGate): false without the public instance of the world / layer. With
    /// <paramref name="bCloseWorld"/> the layer is closed (CGameWorldMgr::Sub5F75F0: 0x7C16 {2,
    /// key} to the shard manager) and unbound ("RocWorld Closed!"). Then the gate of world 1 loses
    /// its custom teleport: true when the structure was found.
    /// </summary>
    public bool CloseGate(Game game, uint dwWorldID, ushort wLayer, bool bCloseWorld)
    {
        if (dwWorldID >= 0xFFFF)
            Diagnostics.AssertFail("CManager_D6A9F8::CloseGate: world");
        ushort wWorldID = unchecked((ushort)dwWorldID);
        uint dwKey = wWorldID | (uint)wLayer << 16;
        PublicInstanceManager instances = game.Worlds.PublicInstances;
        if (instances.Find(dwKey) == null)
            return false;
        if (bCloseWorld)
        {
            RequestCloseLayer(game, wWorldID, wLayer);
            instances.UnbindWorldLayer(wWorldID, wLayer);
            Diagnostics.Log(LogFlags.Notify, "RocWorld Closed!");
        }
        return game.DetachTeleportByCodeName(1, GateCodeName);
    }

    /// <summary>The close request of a layer to the shard manager (0x7C16).</summary>
    public const ushort MsgCloseLayer = 0x7C16;

    /// <summary>
    /// CGameWorldMgr::Sub5F75F0 (EventArg.cpp:947): an existing world / layer is closed through the
    /// shard manager: 0x7C16 {BYTE 2, WORD world, WORD layer}; 1, or 6 without the world or layer.
    /// </summary>
    public static byte RequestCloseLayer(Game game, ushort wWorldID, ushort wLayer)
    {
        if (game.Worlds.FindWorld(wWorldID) is not { } world || world.GetLayer(wLayer) == null)
            return 6;
        Msg msg = new(MsgCloseLayer);
        msg.WriteByte(2).WriteUInt16(wWorldID).WriteUInt16(wLayer);
        game.ShardManagerSender(msg);
        return 1;
    }

    /// <summary>
    /// RocTop_SendNotice (sub_64AC80): 0x7808 {0x300C, 0x0C16, text} to the shard manager.
    /// </summary>
    public static void SendNotice(Game game, string text)
    {
        Msg msg = new(Game.MsgShardNotice);
        msg.WriteUInt16(0x300C).WriteUInt16(0x0C16).WriteString(text);
        game.ShardManagerSender(msg);
    }

    /// <summary>The teleport of STORE_RC_TAHOMET_GATE whose point the users leaving the Roc top go to.</summary>
    public const string MountainGateLinkCodeName = "GATE_RC_MOUNTAIN_GATE";
    /// <summary>The client message of <see cref="SendToLayer"/> (AllocMsgForPeer).</summary>
    public const ushort MsgLayerNotice = 0x300C;
    /// <summary>SendToLayer kind 0: the remaining minutes of the Roc (0x0C14 {BYTE}).</summary>
    public const ushort LayerNoticeCrazyMinutes = 0x0C14;
    /// <summary>SendToLayer kind 1: the remaining minutes of the escape (0x0C15 {BYTE}).</summary>
    public const ushort LayerNoticeEscapeMinutes = 0x0C15;
    /// <summary>SendToLayer kind 2: a text (0x0C16 {string}).</summary>
    public const ushort LayerNoticeText = 0x0C16;

    /// <summary>
    /// CManager_D6A9F8::SpawnMonster (sub_64A9A0): the monster of the code name in the world /
    /// layer of the key (CGameWorldMgr::SpawnMonster at the place: no owner, no nest, angle and
    /// radius 0, the kind the low four bits of the reference's rarity, the tactics of
    /// CGameAI::FindForRef with that rarity, the unique notice on). Null without the world, the
    /// layer, the reference or its tactics; else the spawn's result.
    /// </summary>
    /// <remarks>The C# spawn takes a character reference: a reference of another kind spawns nothing (null).</remarks>
    public static NpcObject? SpawnMonster(Game game, uint dwWorldLayer, string codeName, NavPlace place)
    {
        ushort wWorldID = unchecked((ushort)dwWorldLayer);
        ushort wLayerID = unchecked((ushort)(dwWorldLayer >> 16));
        if (game.Worlds.FindWorld(wWorldID) is not { } world || world.GetLayer(wLayerID) == null)
            return null;
        if (game.RefData.FindRefObjByCodeName(codeName) is not RefObjChar refChar)
            return null;
        byte byRarity = refChar.Rarity;
        if (game.AI.FindForRef(refChar, byRarity != 0) is not { } tactics)
            return null;
        return game.SpawnMonster(place, wWorldID, wLayerID, refChar, null, tactics, 0f, 0f, (byte)(byRarity & 0x0F), out _, true);
    }

    /// <summary>
    /// CManager_D6A9F8::CreateStruct (sub_64ABC0): a _STRUCT record of the reference of the code
    /// name made into its structure in the world / layer (CGObjFactory::CreateNPC, flag 1); it has
    /// not entered the world yet. Null without the reference or when the creation fails.
    /// </summary>
    /// <remarks>The shard DB table 0x1B test has no counterpart (the record is made directly, as in <see cref="Game.CreatePortal"/>).</remarks>
    public static StructObject? CreateStruct(Game game, string codeName, uint dwWorldLayer)
    {
        if (game.RefData.FindRefObjByCodeName(codeName) is not { } refObj)
            return null;
        return game.CreateStructObject(refObj, unchecked((ushort)dwWorldLayer), unchecked((ushort)(dwWorldLayer >> 16)), null);
    }

    /// <summary>
    /// CManager_D6A9F8::SendToLayer (sub_64AD00): every user of the world / layer gets 0x300C:
    /// kind 0 {0x0C14, BYTE value}, kind 1 {0x0C15, BYTE value}, kind 2 {0x0C16, text}; kind 3
    /// sends nothing and the user enters the script mode (the text, the value as the time);
    /// another kind is asserted per user. Nothing without the world or the layer.
    /// </summary>
    public static void SendToLayer(Game game, uint dwWorldLayer, byte byKind, byte byValue, string text)
    {
        if (game.Worlds.FindWorld(unchecked((ushort)dwWorldLayer)) is not { } world)
            return;
        if (world.GetLayer(unchecked((ushort)(dwWorldLayer >> 16))) is not { } layer)
            return;
        foreach (PlayerObject user in layer.Users.Values)
        {
            switch (byKind)
            {
                case 0:
                case 1:
                    if (user.AllocClientMsg(MsgLayerNotice) is { } minutes)
                    {
                        minutes.WriteUInt16(byKind == 0 ? LayerNoticeCrazyMinutes : LayerNoticeEscapeMinutes).WriteByte(byValue);
                        user.SendClientMsg(minutes);
                    }
                    break;
                case 2:
                    if (user.AllocClientMsg(MsgLayerNotice) is { } notice)
                    {
                        notice.WriteUInt16(LayerNoticeText).WriteString(text);
                        user.SendClientMsg(notice);
                    }
                    break;
                case 3:
                    (user as PlayerCharacter)?.EnterScriptMode(text, byValue);
                    break;
                default:
                    Diagnostics.AssertFail("CManager_D6A9F8::SendToLayer: kind " + byKind);
                    break;
            }
        }
    }

    /// <summary>
    /// The teleport of the gate structure <paramref name="gateCodeName"/> and its point
    /// (AJ_POINT_RECORD::Get48: the GenRegion and GenPos): false without the structure's reference
    /// or its teleport; a teleport whose code name is not <paramref name="linkCodeName"/> (the case
    /// ignored) is asserted and used.
    /// </summary>
    internal static bool FindGatePoint(Game game, string gateCodeName, string linkCodeName, out ushort wRegionID, out Vector3 position)
    {
        wRegionID = 0;
        position = default;
        if (game.RefData.FindRefObjByCodeName(gateCodeName) is not { Teleport: { } teleport })
            return false;
        if (!string.Equals(teleport.CodeName128, linkCodeName, StringComparison.OrdinalIgnoreCase))
            Diagnostics.AssertFail("FindRocGateTeleport: " + teleport.CodeName128);
        wRegionID = teleport.GenRegion?.RegionID ?? 0;
        position = new Vector3(teleport.GenPosX, teleport.GenPosY, teleport.GenPosZ);
        return true;
    }

    /// <summary>
    /// CManager_D6A9F8::ExpelUsersToMountainGate (sub_64AEE0, chunk 95): the gate point of
    /// STORE_RC_TAHOMET_GATE (its teleport GATE_RC_MOUNTAIN_GATE, compared ignoring the case and
    /// asserted otherwise); every user of the world / layer of the key whose own world / layer is
    /// the key moves there (slot 222, world / layer 1 / 1, mode 2). Nothing without the gate, its
    /// teleport, the world or the layer.
    /// </summary>
    /// <remarks>The users are copied first: a move takes the player out of the layer.</remarks>
    public static void ExpelUsersToMountainGate(Game game, uint dwWorldLayer)
    {
        if (!FindGatePoint(game, GateCodeName, MountainGateLinkCodeName, out ushort wRegionID, out Vector3 position))
            return;
        if (game.Worlds.FindWorld(unchecked((ushort)dwWorldLayer)) is not { } world)
            return;
        if (world.GetLayer(unchecked((ushort)(dwWorldLayer >> 16))) is not { } layer)
            return;
        foreach (PlayerObject user in CopyUsers(layer.Users))
        {
            if (GameWorldManager.MakeKey(user.WorldID, user.LayerID) != dwWorldLayer)
                continue;
            if (user is PlayerCharacter pc)
                game.MovePlayer(pc, 1, 1, wRegionID, position, 2);
        }
    }

    /// <summary>The users of a layer copied (the moves of the callers change the layer).</summary>
    internal static PlayerObject[] CopyUsers(IReadOnlyDictionary<uint, PlayerObject> users)
    {
        PlayerObject[] copy = new PlayerObject[users.Count];
        int i = 0;
        foreach (PlayerObject user in users.Values)
            copy[i++] = user;
        return copy;
    }
}
