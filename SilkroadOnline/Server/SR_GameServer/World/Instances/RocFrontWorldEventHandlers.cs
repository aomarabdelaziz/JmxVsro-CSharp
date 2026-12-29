using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.World.Instances;

/// <summary>
/// ROCFRONT_WORLD_EVENT_HANDLERS (GameWorld_Siege.h / GameWorld_Siege.cpp, chunks 94 / 95): the
/// handlers of the Roc front world (<see cref="RocFrontGameWorld"/>). A new layer gets
/// <see cref="OnUpdate_InitialSpawn"/> and <see cref="OnUpdate"/> (kind 2, event 19); the first
/// update with a player spawns the Tahomet Roc (<see cref="OnDead"/>), whose death opens the
/// teleport to the Roc front gate and moves the users there 60 s later.
/// </summary>
/// <remarks>
/// <para>
/// The layer values are the low DWORDs of the layer's 8-byte values (GetRocData); a value written
/// in place keeps its high DWORD (<see cref="GameObject.SetWorldLayerDataLow"/>). A value not
/// set yet reads 0.
/// </para>
/// <para>
/// OnUpdate_InitialSpawn hangs <see cref="OnLeaveWorld"/> (kind 0, event 4) and
/// <see cref="OnPartyStatusChanged"/> (kind 1, event 22) on its own table, the layer's. Those
/// events are only fired on an object's own table (CGObj::LeaveWorld, CGObjPC::vf419), never on
/// a layer's, so in the original the two handlers never run; they are kept here as they are.
/// </para>
/// </remarks>
public static class RocFrontWorldEventHandlers
{
    /// <summary>RocWorld_Front_Initialized: 1 once the Tahomet Roc spawned.</summary>
    public const string Initialized = "RocWorld_Front_Initialized";
    /// <summary>RocWorld_Front_NextEventTime: the elapsed time of the move to the gate.</summary>
    public const string NextEventTime = "RocWorld_Front_NextEventTime";
    /// <summary>RocWorld_Front_ElapsedTime: the ms the layer was updated with players.</summary>
    public const string ElapsedTime = "RocWorld_Front_ElapsedTime";
    /// <summary>RocWorld_Front_Step: 0 until the Tahomet Roc dies, then 1.</summary>
    public const string Step = "RocWorld_Front_Step";
    /// <summary>RocWorld_Front_LastTime: the tick of the last update.</summary>
    public const string LastTime = "RocWorld_Front_LastTime";

    /// <summary>The monster of the Roc front.</summary>
    public const string TahometRocCodeName = "MOB_RM_TAHOMET_ROC";
    /// <summary>The gate structure whose teleport point the users go to.</summary>
    public const string GateCodeName = "STORE_ROC_FRONT_GATE";
    /// <summary>The teleport of <see cref="GateCodeName"/> (asserted otherwise).</summary>
    public const string GateLinkCodeName = "GATE_RC_ROC_FRONT_GATE";
    /// <summary>The text of a player sent home (OnPartyStatusChanged).</summary>
    public const string MsgInsCondition = "UIIT_MSG_QUEST_INS_CONDITION";

    // The place of the Tahomet Roc (region 0x64BD).
    private const ushort TahometRegion = 25789;
    private static readonly Vector3 s_tahometPosition = new(1002.03f, -12.72f, 943.96997f);

    /// <summary>
    /// The handlers of CGameWorld_RocFront::vf13 (CreateLayer, 0x5FCCA0): <see cref="OnUpdate_InitialSpawn"/>
    /// and <see cref="OnUpdate"/> (kind 2, event 19).
    /// </summary>
    public static void InitializeLayer(Game game, GameWorldLayer layer)
    {
        layer.EventHandlers.AddHandler(GameEvents.KindAfter, GameEvents.LayerUpdate, new OnUpdate_InitialSpawn(game));
        layer.EventHandlers.AddHandler(GameEvents.KindAfter, GameEvents.LayerUpdate, new OnUpdate(game));
    }

    /// <summary>
    /// RocFrontTahometPlace: the place of the object with the Tahomet Roc's region and position
    /// (the cell, the mesh object and the WORD after the region stay the object's).
    /// </summary>
    public static NavPlace TahometPlace(GameObject obj)
    {
        NavPlace place = obj.Place;
        place.Region = new RegionId(TahometRegion);
        place.Position = s_tahometPosition;
        return place;
    }

    // CGObj::GetWorldID as a DWORD: the world / layer key of the object.
    private static uint WorldKey(GameObject obj) => GameWorldManager.MakeKey(obj.WorldID, obj.LayerID);

    /// <summary>The handlers of the Roc front world: the game is given when they are made.</summary>
    public abstract class RocFrontEventHandler(Game game) : GameEventHandler
    {
        /// <summary>The game.</summary>
        protected Game Game { get; } = game;
    }

    /// <summary>
    /// ROCFRONT_WORLD_EVENT_HANDLERS::OnUpdate_InitialSpawn::vf01 (0x5FC420; kind 2, event 19 of
    /// the layer): once per layer (Initialized 0) the Tahomet Roc spawns in the world / layer of
    /// the player at <see cref="TahometPlace"/> (<see cref="RocTopManager.SpawnMonster"/>) with
    /// <see cref="OnDead"/> (kind 0, event 2); the layer's table gets <see cref="OnLeaveWorld"/>
    /// (kind 0, event 4) and <see cref="OnPartyStatusChanged"/> (kind 1, event 22); the data
    /// starts at Initialized 1, step 0, elapsed 0, next 0 and the last time now. 2 without a
    /// player, 0 when initialised or the monster did not spawn, 1 after the spawn.
    /// </summary>
    /// <remarks>The original left the WORD after the region of the spawn place as uninitialised stack; it is the player's place WORD here.</remarks>
    public sealed class OnUpdate_InitialSpawn(Game game) : RocFrontEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not PlayerObject obj)
                return 2;
            if (obj.GetWorldLayerDataLow(Initialized) != 0)
                return 0;
            if (RocTopManager.SpawnMonster(Game, WorldKey(obj), TahometRocCodeName, TahometPlace(obj)) is not { } monster)
                return 0;
            monster.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, new OnDead(Game));
            OnPartyStatusChanged party = new(Game);
            OnLeaveWorld leave = new(Game) { PartyHandler = party };
            if (Handlers is { } handlers)
            {
                handlers.AddHandler(GameEvents.KindBefore, GameEvents.LeaveWorld, leave);
                handlers.AddHandler(GameEvents.KindNotify, GameEvents.PartyMember, party);
            }
            obj.SetWorldLayerDataLow(Initialized, 1);
            obj.SetWorldLayerDataLow(NextEventTime, 0);
            obj.SetWorldLayerDataLow(ElapsedTime, 0);
            obj.SetWorldLayerDataLow(Step, 0);
            obj.SetWorldLayerDataLow(LastTime, Game.TickCount);
            return 1;
        }
    }

    /// <summary>
    /// ROCFRONT_WORLD_EVENT_HANDLERS::OnUpdate::vf01 (0x5FCA00): the elapsed time grows by the
    /// ticks since the last update; at step 1, once it reaches the next event time, every user of
    /// the instance world moves to the gate point of <see cref="GateCodeName"/> (world / layer
    /// 1 / 1, mode 2). 2 without an initialised world or for a step other than 0 / 1 (asserted),
    /// else 0 (also without the gate or its teleport).
    /// </summary>
    /// <remarks>
    /// The original looked the gate up for every user; it is looked up once before the users here
    /// (the same answer each time). The users are copied first: a move takes the player out of the layer.
    /// </remarks>
    public sealed class OnUpdate(Game game) : RocFrontEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not GameObject obj || obj.GetWorldLayerDataLow(Initialized) == 0)
                return 2;
            uint dwElapsed = unchecked(obj.GetWorldLayerDataLow(ElapsedTime) + (Game.TickCount - obj.GetWorldLayerDataLow(LastTime)));
            obj.SetWorldLayerDataLow(ElapsedTime, dwElapsed);
            obj.SetWorldLayerDataLow(LastTime, Game.TickCount);
            uint dwStep = obj.GetWorldLayerDataLow(Step);
            if (dwStep == 0)
                return 0;
            if (dwStep != 1)
            {
                Diagnostics.AssertFail("ROCFRONT OnUpdate: step " + dwStep);
                return 2;
            }
            if (dwElapsed < obj.GetWorldLayerDataLow(NextEventTime))
                return 0;
            PlayerObject[] users = RocTopManager.CopyUsers(obj.GetInstanceWorldUsers());
            if (users.Length == 0)
                return 0;
            if (!RocTopManager.FindGatePoint(Game, GateCodeName, GateLinkCodeName, out ushort wRegionID, out Vector3 position))
                return 0;
            foreach (PlayerObject user in users)
            {
                if (user is PlayerCharacter pc)
                    Game.MovePlayer(pc, 1, 1, wRegionID, position, 2);
            }
            return 0;
        }
    }

    /// <summary>
    /// ROCFRONT_WORLD_EVENT_HANDLERS::OnPartyStatusChanged::vf01 (0x5FBD70; player, kind byte,
    /// JID): kind 1, or kind 3 for the player's own JID, sends the player home
    /// (<see cref="MsgInsCondition"/>, <see cref="PlayerCharacter.BanToDefaultWorld"/> 5) and
    /// unlinks the handler. 0.
    /// </summary>
    public sealed class OnPartyStatusChanged(Game game) : RocFrontEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            GameObject? obj = arg.ReadObject() as GameObject;
            byte byKind = arg.ReadByte();
            uint dwJID = arg.ReadUInt32();
            if (obj is PlayerCharacter pc && (byKind == 1 || (byKind == 3 && dwJID == pc.JID)))
            {
                pc.SendQuestEventMessage(MsgInsCondition);
                pc.BanToDefaultWorld(Game, 5);
                Unlink();
            }
            return 0;
        }
    }

    /// <summary>
    /// ROCFRONT_WORLD_EVENT_HANDLERS::OnDead::vf01 (0x5FBE10; victim, killer): when the Tahomet Roc
    /// dies by a killer, the teleport structure INS_QUEST_TELEPORT appears at the Tahomet place
    /// (the killer's cell) with the gate of <see cref="GateCodeName"/> for the users of the
    /// instance (<see cref="RocTopWorldEventHandlers.SpawnRocQuestTeleport"/>); the world goes to
    /// step 1 with the next event 60 s later and the handler unlinks itself. 1; 2 for another
    /// monster or without a killer; else SpawnRocQuestTeleport's 0 / 9999.
    /// </summary>
    public sealed class OnDead(Game game) : RocFrontEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            GameObject? victim = arg.ReadObject() as GameObject;
            GameObject? killer = arg.ReadObject() as GameObject;
            if (victim == null || !RocTopWorldEventHandlers.IsCodeName(victim, TahometRocCodeName) || killer == null)
                return 2;
            int nResult = RocTopWorldEventHandlers.SpawnRocQuestTeleport(Game, victim, killer, TahometPlace(killer),
                                                                         GateCodeName, GateLinkCodeName);
            if (nResult != -1)
                return nResult;
            killer.SetWorldLayerDataLow(NextEventTime, unchecked(killer.GetWorldLayerDataLow(ElapsedTime) + 60000));
            killer.SetWorldLayerDataLow(Step, 1);
            Unlink();
            return 1;
        }
    }

    /// <summary>
    /// ROCFRONT_WORLD_EVENT_HANDLERS::OnLeaveWorld::vf01 (0x5FC3B0): the party handler of the
    /// layer is switched off and unlinked; the handler unlinks itself. 2 when the world is past
    /// step 2, else 0.
    /// </summary>
    public sealed class OnLeaveWorld(Game game) : RocFrontEventHandler(game)
    {
        /// <summary>+24: the <see cref="OnPartyStatusChanged"/> of the same layer.</summary>
        public GameEventHandler? PartyHandler { get; init; }

        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            GameObject? obj = arg.ReadObject() as GameObject;
            if (PartyHandler != null)
                Handlers?.RemoveHandler(PartyHandler, true);
            uint dwStep = obj?.GetWorldLayerDataLow(Step) ?? 0;
            Unlink();
            return dwStep > 2 ? 2 : 0;
        }
    }
}
