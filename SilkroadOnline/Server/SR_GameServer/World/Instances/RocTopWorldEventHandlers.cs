using System.Globalization;
using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.World.Instances;

/// <summary>
/// ROCTOP_WORLD_EVENT_HANDLERS (GameWorld_Siege.h / GameWorld_Siege.cpp, chunks 94 / 95 / 108 /
/// 110): the layer data and the event handlers of the Roc top world (<see cref="RocTopGameWorld"/>).
/// A new layer gets its RocTop_* values and the update handlers (kind 2, event 19); the Roc
/// (MOB_RM_ROC) gets its timers and its death handler when it enters, the seal stone monsters
/// (MOB_RM_TAHOMET_ROC / MOB_RM_WINGTRIBEKNIGHT) theirs.
/// </summary>
/// <remarks>
/// <para>
/// The layer values are the low DWORDs of the layer's 8-byte values (GetRocData); a value written
/// in place keeps its high DWORD (<see cref="GameObject.SetWorldLayerDataLow"/>).
/// </para>
/// <para>
/// RocTop_pRocObject holds the Roc's game ID instead of its address (a managed reference does not
/// fit a DWORD); <see cref="OnTimer_Second"/> finds the object of the ID (<see cref="Game.FindObject"/>).
/// </para>
/// <para>
/// The timers of the Roc (kind 1, events 20 / 31) are fired by the monster's 60 s / 1 s ticks
/// (<see cref="MonsterObject.FireTickEvent"/>), whose callers come with the monster update.
/// </para>
/// </remarks>
public static class RocTopWorldEventHandlers
{
    /// <summary>RocTop_Initialstage: 1 once the layer is set up.</summary>
    public const string Initialstage = "RocTop_Initialstage";
    /// <summary>RocTop_ElapsedTime: the ms the layer was updated with players.</summary>
    public const string ElapsedTime = "RocTop_ElapsedTime";
    /// <summary>RocTop_LastTime: the tick of the last update.</summary>
    public const string LastTime = "RocTop_LastTime";
    /// <summary>RocTop_NextEventTime: the elapsed time of the next step.</summary>
    public const string NextEventTime = "RocTop_NextEventTime";
    /// <summary>RocTop_pRocObject: the Roc (its game ID here).</summary>
    public const string RocObject = "RocTop_pRocObject";
    /// <summary>RocTop_Step: the step of the layer (0 .. 6).</summary>
    public const string Step = "RocTop_Step";
    /// <summary>RocTop_CrazyMessageStep: the remaining time messages of step 3.</summary>
    public const string CrazyMessageStep = "RocTop_CrazyMessageStep";
    /// <summary>RocTop_EscapeMessageStep: the remaining time messages of the Roc's timers.</summary>
    public const string EscapeMessageStep = "RocTop_EscapeMessageStep";

    /// <summary>The Roc.</summary>
    public const string RocCodeName = "MOB_RM_ROC";
    /// <summary>A seal stone monster.</summary>
    public const string TahometRocCodeName = "MOB_RM_TAHOMET_ROC";
    /// <summary>A seal stone monster.</summary>
    public const string WingTribeKnightCodeName = "MOB_RM_WINGTRIBEKNIGHT";
    /// <summary>The teleport structure that appears when the Roc dies.</summary>
    public const string QuestTeleportCodeName = "INS_QUEST_TELEPORT";
    /// <summary>The skill of the Roc after one hour (OnTimer_Second).</summary>
    public const string RocAttackSkill = "MSKILL_RM_ROC_ATTACK10";
    /// <summary>The script of step 1 (SendToLayer kind 3, 42 s).</summary>
    public const string EntranceScript = "roc_entrance";
    /// <summary>The text of the last seal stone monster's death (SendToLayer kind 2).</summary>
    public const string NoticeBreakStone = "UIIT_MSG_QUEST_ROC_BREAK_STONE";

    /// <summary>The four spirits (OnSoulDead / OnTimer).</summary>
    public static readonly string[] Spirits = ["MOB_RM_SPIRITS", "MOB_RM_SPIRITS_CLON", "MOB_RM_SPIRITS_CLON2", "MOB_RM_SPIRITS_CLON3"];
    // "RocTop_%s" of the spirits (StringCchPrintfA).
    private static readonly string[] s_spiritValues = ["RocTop_MOB_RM_SPIRITS", "RocTop_MOB_RM_SPIRITS_CLON", "RocTop_MOB_RM_SPIRITS_CLON2", "RocTop_MOB_RM_SPIRITS_CLON3"];

    /// <summary>0x5FFC8C (0xADE8C4): the delays of the six remaining time messages of the Roc (each one second past the minute).</summary>
    public static readonly uint[] MessageDelays = [10801000, 11701000, 12001000, 12301000, 12421000, 12541000];
    /// <summary>The minutes of the remaining time messages (the bytes 1E 0F 0A 05 03 01 of OnTimer_Second_SendMessageTimeRemaining).</summary>
    public static readonly byte[] MinutesLeft = [30, 15, 10, 5, 3, 1];
    // The minutes of the crazy messages (the bytes 1E 0F 0A 05 03 01 00 of OnUpdate; by the message step minus one).
    private static readonly byte[] s_crazyMinutes = [30, 15, 10, 5, 3, 1, 0];
    // The next event delays of the crazy message steps 0 .. 7 (ms).
    private static readonly uint[] s_crazyDelays = [1800000, 900000, 300000, 300000, 120000, 120000, 60000, 1800000];

    // The seal stones (OnUpdate_InitialSpawn): code name, region (a float in the binary's table), position.
    private static readonly (string CodeName, float Region, Vector3 Position)[] s_sealStones =
    [
        ("MOB_RM_SEALSTONE", 26301.0f, new Vector3(1031.79f, 17.9f, 165.58f)),
        ("MOB_RM_SEALSTONE_2", 26045.0f, new Vector3(467.64999f, 8.04f, 1805.65f)),
        ("MOB_RM_SEALSTONE_3", 26045.0f, new Vector3(171.00999f, -0.94999999f, 1311.78f)),
        ("MOB_RM_SEALSTONE_4", 26045.0f, new Vector3(436.01999f, -4.3600001f, 779.71997f)),
        ("MOB_RM_SEALSTONE_5", 26045.0f, new Vector3(999.71002f, -4.0500002f, 550.84003f)),
        ("MOB_RM_SEALSTONE_6", 26045.0f, new Vector3(1586.4301f, -13.06f, 728.75f)),
        ("MOB_RM_SEALSTONE_7", 26045.0f, new Vector3(1582.73f, 17.09f, 1795.8f)),
        ("MOB_RM_SEALSTONE_8", 26045.0f, new Vector3(1858.34f, 26.25f, 1241.77f)),
    ];

    // The respawn points of the four spirits (OnTimer; region, x, y, z as floats on the stack).
    private static readonly (float Region, Vector3 Position)[] s_spiritPoints =
    [
        (26045.0f, new Vector3(1339.62f, -0.52f, 1498.44f)),
        (26045.0f, new Vector3(715.95f, -27.52f, 1101.13f)),
        (26045.0f, new Vector3(714.96f, -23.86f, 1497.42f)),
        (26045.0f, new Vector3(1338.3f, -16.68f, 1101.78f)),
    ];

    // The Roc's place of step 2 (OnUpdate).
    private const ushort RocRegion = 26045;
    private static readonly Vector3 s_rocPosition = new(1028.9f, -7.29f, 1769.52f);

    /// <summary>
    /// The layer part of CGameWorld_RocTop::vf13 (CreateLayer, 0x5FF660): the RocTop_* values
    /// (Initialstage 0, the last time <paramref name="dwNow"/>, the four spirit values 1, the rest
    /// 0; the high DWORDs 0, the original left them as its stack had them), the handlers
    /// <see cref="OnUpdate_InitialSpawn"/> and <see cref="OnUpdate"/> (kind 2, event 19), then
    /// Initialstage 1.
    /// </summary>
    /// <remarks>Without the game (a world manager made alone) the handlers are not added.</remarks>
    public static void InitializeLayer(Game? game, GameWorldLayer layer, uint dwNow)
    {
        layer.SetData(Initialstage, 0);
        layer.SetData(ElapsedTime, 0);
        layer.SetData(LastTime, dwNow);
        layer.SetData(NextEventTime, 0);
        layer.SetData(RocObject, 0);
        layer.SetData(Step, 0);
        layer.SetData(CrazyMessageStep, 0);
        layer.SetData(EscapeMessageStep, 0);
        foreach (string value in s_spiritValues)
            layer.SetData(value, 1);
        if (game != null)
        {
            layer.EventHandlers.AddHandler(GameEvents.KindAfter, GameEvents.LayerUpdate, new OnUpdate_InitialSpawn(game));
            layer.EventHandlers.AddHandler(GameEvents.KindAfter, GameEvents.LayerUpdate, new OnUpdate(game));
        }
        layer.SetData(Initialstage, 1);
    }

    /// <summary>
    /// The monster part of CGameWorld_RocTop::vf14 (OnObjectEnter, 0x5FFA50): MOB_RM_ROC gets
    /// <see cref="OnTimer_Second"/> (1 h, kind 1 event 31), <see cref="OnTimer"/> (every 5 min,
    /// kind 1 event 20), <see cref="OnTimer_Second_WorldClosed"/> (3.5 h, event 31) and
    /// <see cref="OnRocDead"/> (kind 0, event 2); RocTop_EscapeMessageStep becomes 0, six
    /// <see cref="OnTimer_Second_SendMessageTimeRemaining"/> (event 31, <see cref="MessageDelays"/>)
    /// follow, and the Roc becomes RocTop_pRocObject. MOB_RM_TAHOMET_ROC (CompareStringA) or
    /// MOB_RM_WINGTRIBEKNIGHT (Util_StrCmpNoCase) get <see cref="OnSealStoneSpawnMonsterDead"/>.
    /// </summary>
    public static void AttachMonsterHandlers(Game game, GameObject obj)
    {
        if (IsCodeName(obj, RocCodeName))
        {
            EventHandlers handlers = obj.EventHandlers;
            GameEventHandler handler = new OnTimer_Second(game);
            handler.SetTimer(3600000, 0);
            handlers.AddHandler(GameEvents.KindNotify, MonsterObject.Tick1sEvent, handler);
            handler = new OnTimer(game);
            handler.SetTimer(300000, 300000);
            handlers.AddHandler(GameEvents.KindNotify, MonsterObject.Tick60sEvent, handler);
            handler = new OnTimer_Second_WorldClosed(game);
            handler.SetTimer(12600000, 0);
            handlers.AddHandler(GameEvents.KindNotify, MonsterObject.Tick1sEvent, handler);
            handlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, new OnRocDead(game));
            obj.SetWorldLayerData(EscapeMessageStep, 0);
            foreach (uint dwDelay in MessageDelays)
            {
                handler = new OnTimer_Second_SendMessageTimeRemaining(game);
                handler.SetTimer(dwDelay, 0);
                handlers.AddHandler(GameEvents.KindNotify, MonsterObject.Tick1sEvent, handler);
            }
            obj.SetWorldLayerDataLow(RocObject, obj.GameID);
        }
        else if (IsCodeName(obj, TahometRocCodeName)
                 || string.Equals(obj.QuestCodeName, WingTribeKnightCodeName, StringComparison.OrdinalIgnoreCase))
        {
            obj.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, new OnSealStoneSpawnMonsterDead(game));
        }
    }

    /// <summary>IsCodeName / IsRocCodeName: the code name equals the name (CompareStringA, locale 0x400, NORM_IGNORECASE | NORM_IGNOREKANATYPE).</summary>
    public static bool IsCodeName(GameObject obj, string name) =>
        string.Compare(obj.QuestCodeName, name, CultureInfo.CurrentCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType) == 0;

    // CGObj::GetWorldID as a DWORD: the world / layer key of the object.
    private static uint WorldKey(GameObject obj) => GameWorldManager.MakeKey(obj.WorldID, obj.LayerID);

    // CGObjChar::GetCharName of the object (an empty name for another object).
    private static string CharName(GameObject obj) => (obj as CharacterObject)?.GetCharName() ?? string.Empty;

    /// <summary>
    /// The inlined tail of ROCTOP OnRocDead (SpawnRocQuestTeleport): a structure INS_QUEST_TELEPORT
    /// (<see cref="RocTopManager.CreateStruct"/> in the world / layer of the victim) enters that
    /// world at the place (angle 0, flag 1); it gets the teleport of the gate
    /// <paramref name="gateCodeName"/> (one point of kind 2: world / layer 1 / 1 at the gate point)
    /// for the users of the killer's instance world (their IDs in the set, GOBJ_SPAWN_IN_SET),
    /// attached again after every user inserted. -1 on success (the caller goes on); 9999 without
    /// the structure, when it cannot enter (removed again) or an attach fails; 0 without the gate
    /// or its teleport.
    /// </summary>
    internal static int SpawnRocQuestTeleport(Game game, GameObject victim, GameObject killer, NavPlace place,
                                              string gateCodeName, string linkCodeName)
    {
        if (RocTopManager.CreateStruct(game, QuestTeleportCodeName, WorldKey(victim)) is not { Ref: { } refObj } teleport)
            return 9999;
        if (!Game.EnterStruct(teleport, refObj, place, 0f))
        {
            game.RemoveObject(teleport);
            return 9999;
        }
        if (!RocTopManager.FindGatePoint(game, gateCodeName, linkCodeName, out ushort wRegionID, out Vector3 position))
            return 0;
        SpawnInfo info = new();
        info.Points.Add(GamePoint.Place(GameWorldManager.MakeKey(1, 1), wRegionID, position));
        info.Condition.Kind = SpawnCondition.InSet;
        foreach (PlayerObject user in killer.GetInstanceWorldUsers().Values)
        {
            info.Condition.IDs.Add(SpawnCondition.GetID64Low(user));
            if (teleport.AttachCustomTeleport(info) == 0)
                return 9999;
        }
        return -1;
    }

    // MoveRocUsers: every user of the layer moves (slot 222, mode 2) to world / layer 1 / 1 at the point.
    private static void MoveRocUsers(Game game, IReadOnlyDictionary<uint, PlayerObject> users, ushort wRegionID, Vector3 position)
    {
        foreach (PlayerObject user in RocTopManager.CopyUsers(users))
        {
            if (user is PlayerCharacter pc)
                game.MovePlayer(pc, 1, 1, wRegionID, position, 2);
        }
    }

    /// <summary>The handlers of the Roc top world: the game is given when they are made.</summary>
    public abstract class RocTopEventHandler(Game game) : GameEventHandler
    {
        /// <summary>The game.</summary>
        protected Game Game { get; } = game;

        /// <summary>g_pRocTopManager.</summary>
        protected RocTopManager Manager => Game.Worlds.RocTop;
    }

    /// <summary>
    /// ROCTOP_WORLD_EVENT_HANDLERS::OnTimer_Second_SendMessageTimeRemaining::vf01 (0x5FD0B0): on
    /// the Roc, the layer gets the remaining minutes of RocTop_EscapeMessageStep
    /// (<see cref="RocTopManager.SendToLayer"/> kind 1) and the step goes up (in place). 2 without
    /// an object, else 4 (once).
    /// </summary>
    public sealed class OnTimer_Second_SendMessageTimeRemaining(Game game) : RocTopEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not GameObject obj)
                return 2;
            if (IsCodeName(obj, RocCodeName))
            {
                uint dwStep = obj.GetWorldLayerDataLow(EscapeMessageStep);
                if (dwStep >= MinutesLeft.Length)
                    return 4;
                RocTopManager.SendToLayer(Game, WorldKey(obj), 1, MinutesLeft[dwStep], string.Empty);
                obj.SetWorldLayerDataLow(EscapeMessageStep, dwStep + 1);
            }
            return 4;
        }
    }

    /// <summary>
    /// ROCTOP_WORLD_EVENT_HANDLERS::OnTimer_Second_WorldClosed::vf01 (0x5FD220): on the Roc, every
    /// user of the open Roc top layer (the manager's world key) goes to the gate point of
    /// STORE_RC_TAHOMET_GATE (GATE_RC_MOUNTAIN_GATE, world / layer 1 / 1). 2 without the object,
    /// the world or the layer; 0 without the gate or its teleport; else 4 (once). Another object: 4.
    /// </summary>
    public sealed class OnTimer_Second_WorldClosed(Game game) : RocTopEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not GameObject obj)
                return 2;
            if (!IsCodeName(obj, RocCodeName))
                return 4;
            if (Game.Worlds.FindWorld(Manager.WorldID) is not { } world)
                return 2;
            if (world.GetLayer(Manager.LayerID) is not { } layer)
                return 2;
            if (!RocTopManager.FindGatePoint(Game, RocTopManager.GateCodeName, RocTopManager.MountainGateLinkCodeName,
                                             out ushort wRegionID, out Vector3 position))
                return 0;
            MoveRocUsers(Game, layer.Users, wRegionID, position);
            return 4;
        }
    }

    /// <summary>
    /// ROCTOP_WORLD_EVENT_HANDLERS::OnSoulDead::vf01 (0x5FD4A0; victim, killer): logged; the layer
    /// value "RocTop_&lt;spirit code name&gt;" of the killer gets the elapsed time (in place). 2.
    /// </summary>
    public sealed class OnSoulDead(Game game) : RocTopEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            GameObject? victim = arg.ReadObject() as GameObject;
            GameObject? killer = arg.ReadObject() as GameObject;
            if (victim == null || killer == null)
                return 2;
            Diagnostics.Log(0x3000000, $"RocWorldLog SoulDead MonsterCodeName : {victim.QuestCodeName} , AttackerID : {CharName(killer)}");
            int i = 0;
            while (i < Spirits.Length && !IsCodeName(victim, Spirits[i]))
                ++i;
            if (i == Spirits.Length)
                return 2;
            killer.SetWorldLayerDataLow(s_spiritValues[i], killer.GetWorldLayerDataLow(ElapsedTime));
            return 2;
        }
    }

    /// <summary>
    /// ROCTOP_WORLD_EVENT_HANDLERS::OnTimer_Second::vf01 (0x5FD6E0): on the Roc, the Roc object of
    /// the layer (RocTop_pRocObject) uses MSKILL_RM_ROC_ATTACK10 (CGCharSkillBlock::UseSkill; a
    /// missing skill is asserted and used anyway, which fails). 2 without the object or without a
    /// Roc object (asserted), else 4 (once).
    /// </summary>
    public sealed class OnTimer_Second(Game game) : RocTopEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not GameObject obj)
                return 2;
            if (IsCodeName(obj, RocCodeName))
            {
                var skill = Game.RefData.FindSkillByCodeName(RocAttackSkill);
                if (skill == null)
                    Diagnostics.AssertFail("OnTimer_Second: no skill " + RocAttackSkill);
                uint dwRocID = obj.GetWorldLayerDataLow(RocObject);
                if ((dwRocID != 0 ? Game.FindObject(dwRocID) : null) is not CharacterObject roc)
                {
                    Diagnostics.AssertFail("OnTimer_Second: no Roc object");
                    return 2;
                }
                Game.SkillEngine.UseSkill(roc, skill != null ? unchecked((uint)skill.ID) : 0u, 0, 0);
            }
            return 4;
        }
    }

    /// <summary>
    /// ROCTOP_WORLD_EVENT_HANDLERS::OnRocDead::vf01 (0x5FE000; victim, killer): logged; when the Roc
    /// dies the teleport structure INS_QUEST_TELEPORT appears at the Roc's place with the gate of
    /// STORE_RC_TAHOMET_GATE for the users of the killer's instance
    /// (<see cref="SpawnRocQuestTeleport"/>); the killer's layer goes to step 5 with the next event
    /// 30 min later. 4 (once); 2 without both objects or for another monster; else the teleport's
    /// 0 / 9999.
    /// </summary>
    public sealed class OnRocDead(Game game) : RocTopEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            GameObject? victim = arg.ReadObject() as GameObject;
            GameObject? killer = arg.ReadObject() as GameObject;
            if (victim == null || killer == null)
                return 2;
            Diagnostics.Log(0x3000000, $"RocWorldLog RocDead AttackerID : {CharName(killer)}");
            if (!IsCodeName(victim, RocCodeName))
                return 2;
            int nResult = SpawnRocQuestTeleport(Game, victim, killer, victim.Place, RocTopManager.GateCodeName,
                                                RocTopManager.MountainGateLinkCodeName);
            if (nResult != -1)
                return nResult;
            uint dwElapsed = killer.GetWorldLayerDataLow(ElapsedTime);
            killer.SetWorldLayerDataLow(NextEventTime, unchecked(dwElapsed + 1800000));
            killer.SetWorldLayerDataLow(Step, 5);
            return 4;
        }
    }

    /// <summary>
    /// ROCTOP_WORLD_EVENT_HANDLERS::OnUpdate_InitialSpawn::vf01 (0x5FE7D0; kind 2, event 19 of the
    /// layer): the eight seal stones are spawned in the world / layer of the object
    /// (<see cref="RocTopManager.SpawnMonster"/>; the object's place with the stone's region and
    /// position), each with <see cref="OnSealStoneDead"/> (a failed spawn is asserted); then
    /// RocTop_Initialstage is 1. 2 without an object, else 4 (once).
    /// </summary>
    public sealed class OnUpdate_InitialSpawn(Game game) : RocTopEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not GameObject obj)
                return 2;
            foreach ((string codeName, float fRegion, Vector3 position) in s_sealStones)
            {
                NavPlace place = obj.Place;
                place.Region = new RegionId(unchecked((ushort)(int)fRegion));
                place.Position = position;
                if (RocTopManager.SpawnMonster(Game, WorldKey(obj), codeName, place) is { } stone)
                    stone.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, new OnSealStoneDead(Game));
                else
                    Diagnostics.AssertFail("OnUpdate_InitialSpawn: " + codeName);
            }
            obj.SetWorldLayerDataLow(Initialstage, 1);
            return 4;
        }
    }

    /// <summary>
    /// ROCTOP_WORLD_EVENT_HANDLERS::OnSealStoneDead::vf01 (0x5FE580; victim, killer): logged, then
    /// the handler unlinks itself. 2 without both objects, else 4.
    /// </summary>
    public sealed class OnSealStoneDead(Game game) : RocTopEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            GameObject? victim = arg.ReadObject() as GameObject;
            GameObject? killer = arg.ReadObject() as GameObject;
            if (victim == null || killer == null)
                return 2;
            Diagnostics.Log(0x3000000, $"RocWorldLog SealStoneDead SealStoneCodeName: {victim.QuestCodeName} AttackerID : {CharName(killer)}");
            Unlink();
            return 4;
        }
    }

    /// <summary>
    /// ROCTOP_WORLD_EVENT_HANDLERS::OnTimer::vf01 (0x5FD840, chunk 108): on the Roc, the spirits
    /// whose layer value "RocTop_&lt;code name&gt;" is set (the time they died,
    /// <see cref="OnSoulDead"/>) are sorted by it (std::list::sort, stable, unsigned); 3 minus the
    /// number of unset ones, the earliest first, are spawned again at their point (the object's
    /// place with the point's region and position) with <see cref="OnSoulDead"/> and their value
    /// cleared (in place). 0; 2 without an object, for another object, when a spawn fails
    /// ("Spirits Spawn Filaed !!") or the list runs out ("Spirits List is Worng !!"), both asserted.
    /// </summary>
    public sealed class OnTimer(Game game) : RocTopEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not GameObject obj)
                return 2;
            if (!IsCodeName(obj, RocCodeName))
                return 2;
            int nUnset = 0;
            int nListed = 0;
            Span<int> indices = stackalloc int[4];
            Span<uint> values = stackalloc uint[4];
            for (int i = 0; i < Spirits.Length; ++i)
            {
                uint dwValue = obj.GetWorldLayerDataLow(s_spiritValues[i]);
                if (dwValue == 0)
                {
                    ++nUnset;
                    continue;
                }
                // The stable sort: after every value that is not greater.
                int nAt = nListed;
                while (nAt > 0 && values[nAt - 1] > dwValue)
                {
                    values[nAt] = values[nAt - 1];
                    indices[nAt] = indices[nAt - 1];
                    --nAt;
                }
                values[nAt] = dwValue;
                indices[nAt] = i;
                ++nListed;
            }
            int nSpawn = 3 - nUnset;
            int nFront = 0;
            for (int k = 0; k < nSpawn; ++k)
            {
                if (nFront >= nListed)
                {
                    Diagnostics.AssertFail("OnTimer: spirits list");
                    Diagnostics.Log(0x2000001, "Spirits List is Worng !!");
                    return 2;
                }
                int nIndex = indices[nFront];
                NavPlace place = obj.Place;
                place.Region = new RegionId(unchecked((ushort)(int)s_spiritPoints[nIndex].Region));
                place.Position = s_spiritPoints[nIndex].Position;
                if (RocTopManager.SpawnMonster(Game, WorldKey(obj), Spirits[nIndex], place) is not { } spirit)
                {
                    Diagnostics.AssertFail("OnTimer: spirit spawn");
                    Diagnostics.Log(0x2000001, "Spirits Spawn Filaed !!");
                    return 2;
                }
                spirit.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, new OnSoulDead(Game));
                obj.SetWorldLayerDataLow(s_spiritValues[nIndex], 0);
                ++nFront;
            }
            return 0;
        }
    }

    /// <summary>
    /// ROCTOP_WORLD_EVENT_HANDLERS::OnSealStoneSpawnMonsterDead::vf01 (0x5FE610, chunk 108; victim,
    /// killer): logged; when the victim is dead (HP 0 or less) the manager's seal stone monster
    /// counter goes down and, once it is empty, the killer's layer gets
    /// UIIT_MSG_QUEST_ROC_BREAK_STONE (<see cref="RocTopManager.SendToLayer"/> kind 2), the victim's
    /// layer step 1 with the next event 10 min after the elapsed time (logged): 4. Otherwise the
    /// handler unlinks itself: 2. 2 without both objects.
    /// </summary>
    /// <remarks>DecrementCounter18 always gives the manager here (its NULL result was asserted).</remarks>
    public sealed class OnSealStoneSpawnMonsterDead(Game game) : RocTopEventHandler(game)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not GameObject victim)
                return 2;
            if (arg.ReadObject() is not GameObject killer)
                return 2;
            Diagnostics.Log(0x3000000,
                $"RocWorldLog SealStoneSpawnMonster SealStoneSpawnMonsterCodeName: {victim.QuestCodeName} AttackerID : {CharName(killer)}");
            if (((victim as CharacterObject)?.CurHP ?? 0) <= 0)
            {
                Manager.DecrementCounter18();
                if (Manager.IsCounter18Empty)
                {
                    RocTopManager.SendToLayer(Game, WorldKey(killer), 2, 0, NoticeBreakStone);
                    uint dwElapsed = victim.GetWorldLayerDataLow(ElapsedTime);
                    victim.SetWorldLayerDataLow(NextEventTime, unchecked(dwElapsed + 600000));
                    victim.SetWorldLayerDataLow(Step, 1);
                    Diagnostics.Log(0x3000000,
                        "RocWorldLog SealStoneSpawnMonsterAllDead " +
                        $"LastSealStoneSpawnMonsterCodeName: {victim.QuestCodeName} AttackerID : {CharName(killer)} ElasedTime : {unchecked((int)dwElapsed)}");
                    return 4;
                }
            }
            Unlink();
            return 2;
        }
    }

    /// <summary>
    /// ROCTOP_WORLD_EVENT_HANDLERS::OnUpdate::vf01 (0x5FEE10, chunk 110; kind 2, event 19 of the
    /// layer {its first player}): once the layer is set up (RocTop_Initialstage) the elapsed time
    /// goes up by the ticks since RocTop_LastTime. After one hour, while the manager's seal stone
    /// monster counter is above 0, every user is expelled to the mountain gate
    /// (<see cref="RocTopManager.ExpelUsersToMountainGate"/>). Then by RocTop_Step:
    /// 1: at the event time the layer gets the script "roc_entrance" (kind 3, 42), the next event
    ///    is 42 s later, step 2 (logged as 1), and the gate closes (CloseWorld of the manager's key,
    ///    flag 0) with the notice UIIT_MSG_QUEST_ROC_DISAPPEAR.
    /// 2: at the event time (logged) MOB_RM_ROC appears at region 26045 (1028.9, -7.29, 1769.52)
    ///    (the object's place otherwise): step 3; a failed spawn is asserted.
    /// 3: at the event time the crazy message step: 0 waits 30 min; 1 .. 7 send the remaining
    ///    minutes (kind 0) and wait; from 8 on 0xFF is sent and the step counts up to 12 (step 4)
    ///    with 30 min waits (logged).
    /// 5: at the event time (logged) the users are expelled (step 6).
    /// Steps 0, 4 and 6 do nothing; another step is asserted. Always 2.
    /// </summary>
    public sealed class OnUpdate(Game game) : RocTopEventHandler(game)
    {
        private const string StepLog = "RocWorldLog RodWorldStep : ";

        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not GameObject obj || obj.GetWorldLayerDataLow(Initialstage) == 0)
                return 2;
            uint dwElapsed = unchecked(obj.GetWorldLayerDataLow(ElapsedTime) + (Game.TickCount - obj.GetWorldLayerDataLow(LastTime)));
            obj.SetWorldLayerDataLow(ElapsedTime, dwElapsed);
            obj.SetWorldLayerDataLow(LastTime, Game.TickCount);
            if (dwElapsed >= 3600000 && !Manager.IsCounter18Empty)
                RocTopManager.ExpelUsersToMountainGate(Game, WorldKey(obj));
            uint dwStep = obj.GetWorldLayerDataLow(Step);
            uint dwNext = obj.GetWorldLayerDataLow(NextEventTime);
            switch (dwStep)
            {
                case 0:
                case 4:
                case 6:
                    return 2;
                case 1:
                {
                    if (dwNext > dwElapsed)
                        return 2;
                    RocTopManager.SendToLayer(Game, WorldKey(obj), 3, 0x2A, EntranceScript);
                    obj.SetWorldLayerDataLow(NextEventTime, unchecked(dwElapsed + 42000));
                    Diagnostics.Log(0x3000000, StepLog + unchecked((int)dwStep));
                    obj.SetWorldLayerDataLow(Step, 2);
                    RocTopManager manager = Manager;
                    if (manager.CloseWorld(Game, manager.WorldID, manager.LayerID, false))
                        RocTopManager.SendNotice(Game, RocTopManager.NoticeDisappear);
                    return 2;
                }
                case 2:
                {
                    if (dwNext > dwElapsed)
                        return 2;
                    Diagnostics.Log(0x3000000, StepLog + 2);
                    NavPlace place = obj.Place;
                    place.Position = s_rocPosition;
                    place.Region = new RegionId(RocRegion);
                    if (RocTopManager.SpawnMonster(Game, WorldKey(obj), RocCodeName, place) == null)
                    {
                        Diagnostics.AssertFail("OnUpdate: " + RocCodeName);
                        return 2;
                    }
                    obj.SetWorldLayerDataLow(Step, 3);
                    return 2;
                }
                case 3:
                {
                    if (dwNext > dwElapsed)
                        return 2;
                    uint dwCrazy = obj.GetWorldLayerDataLow(CrazyMessageStep);
                    if (dwCrazy == 0)
                    {
                        obj.SetWorldLayerDataLow(NextEventTime, unchecked(dwElapsed + s_crazyDelays[0]));
                        obj.SetWorldLayerDataLow(CrazyMessageStep, 1);
                        return 2;
                    }
                    uint dwWorldLayer = WorldKey(obj);
                    if (dwCrazy <= 7)
                    {
                        RocTopManager.SendToLayer(Game, dwWorldLayer, 0, s_crazyMinutes[dwCrazy - 1], string.Empty);
                        obj.SetWorldLayerDataLow(NextEventTime, unchecked(dwElapsed + s_crazyDelays[dwCrazy]));
                        obj.SetWorldLayerDataLow(CrazyMessageStep, dwCrazy + 1);
                        return 2;
                    }
                    RocTopManager.SendToLayer(Game, dwWorldLayer, 0, 0xFF, string.Empty);
                    obj.SetWorldLayerDataLow(CrazyMessageStep, ++dwCrazy);
                    if (dwCrazy == 12)
                        obj.SetWorldLayerDataLow(Step, 4);
                    else
                        obj.SetWorldLayerDataLow(NextEventTime, unchecked(dwElapsed + 1800000));
                    Diagnostics.Log(0x3000000, StepLog + unchecked((int)obj.GetWorldLayerDataLow(Step)));
                    return 2;
                }
                case 5:
                    if (dwElapsed < dwNext)
                        return 2;
                    Diagnostics.Log(0x3000000, StepLog + 5);
                    RocTopManager.ExpelUsersToMountainGate(Game, WorldKey(obj));
                    obj.SetWorldLayerDataLow(Step, 6);
                    return 2;
                default:
                    Diagnostics.AssertFail("OnUpdate: step " + dwStep);
                    return 2;
            }
        }
    }
}
