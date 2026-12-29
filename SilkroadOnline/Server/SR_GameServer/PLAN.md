# SR_GameServer: port and refactor plan

Working plan for porting `SR_GameServer` from the OpenVSRO C++ to JmxVsro. The rules in
`..\PORTING.md` apply: the wire protocol, log lines, SQL and observable order must not change;
the code is written the way the refactored modules are written. This file adds what is specific
to the GameServer. It goes away when the port is done; the parts worth keeping move into the root
`README.md`.

## Size

| C++ source | Lines | Notes |
|---|---:|---|
| `SR_GameServer` (root) | 186,700 | objects, world, items, skills, AI, guilds, siege, DB jobs, ... |
| `SR_GameServer\Quest` | 59,300 | quest engine + ~300 hard-coded quest/event classes |
| `SR_GameServer\Object` | 8,900 | the player's message handlers and GM commands |
| `SR_GameServer\skill` | 3,500 | skill globals |
| `JMX_Library\NavMesh_new` | 10,900 | regions, navigation mesh, collision; no C# port yet |
| `JMX_Library\EngineCommon` | 1,600 | math, memory pools |
| `ThirdParty\lua-5.1` | (C) | quest scripts |

That is about 200K lines, roughly five times the ShardManager. The work is split into phases,
and each phase ends with something that builds, passes its tests and can be checked.

## Decisions already taken

- **64-bit process.** The GameServer loads no 32-bit DLL (no ImageTrans, no XTrap), so it runs
  x64: no 4 GB ceiling for the world, navmesh and object pools.
- **Lua 5.1, managed.** `Script\VIETNAM\*.sct` are compiled Lua 5.1 chunks (`\x1bLuaQ`, 4-byte
  `size_t`, 8-byte numbers). No managed Lua library (MoonSharp, NLua/KeraLua 5.4) loads them, and
  this machine has no compiler that builds an x64 `lua51.dll`. So `JmxVsro.Lua` is a small
  managed Lua 5.1 VM for precompiled chunks: undump plus every 5.1 instruction. The scripts call
  no standard library function, use 18 of the 38 opcodes, and pass only numbers and strings to
  the host. *(Changed in Phase 0; was: native `lua51.dll` through `[LibraryImport]`.)*
- **One owner thread for the world.** As in the original, the main process thread owns every
  object, region and manager; no locks in game logic. DB work runs as overlap jobs and comes back
  in `OnComplete`; anything else uses `PostToProcess`.

## Target layout

```
JMX_Library\NavMesh        JmxVsro.NavMesh      regions, cells, navmesh, terrain height, collision
JMX_Library\Lua            JmxVsro.Lua          managed Lua 5.1 VM for the compiled scripts
SilkroadOnline\Server\SR_GameServer             JmxVsro.GameServer (exe)
  App\            GameServerApp, options, startup (cert, cords, ref data, world load)
  Protocol\       opcodes by name, message readers/builders per feature
  World\          GameWorld, layers, regions, visibility grid (AOI), spawn/despawn
  Objects\        Entity -> Character -> Player / Monster / Npc / Cos; id allocator, pools
  Players\        Player split into components: Inventory, Skills, Buffs, Party, Guild,
                  Quests, TimedJobs, Teleport, Stall/Exchange, ...  (no 12K-line class)
  Handlers\       the player's message handlers, one file per feature (Movement, Chat,
                  Inventory, Skill, ...), GM commands in Handlers\Gm
  Items\          GItem*, storages, inventory ops, enchant/alchemy, sockets, magic options
  Skills\         skill objects, buffs, abnormal states, damage formulae, cooldowns
  AI\             nests, hives, squads, AI states and tactics
  Social\         party, guild, union, messenger, whisper
  Cos\            pets, transport, mercenaries
  Siege\  Arena\  Temples\  TrainingCamp\  Instances\  Events\  Triggers\
  Jobs\           DB jobs (the AsyncQuery_* classes) as overlap jobs
  Timing\         timer wheel for the timed jobs (TJ_*, TimedJobManager*)
  Gui\            status page for ServerGui
SilkroadOnline\Server\SR_GameServer.Quests      JmxVsro.GameServer.Quests (library)
  Engine\  Lua\  Content\   the quest engine, the script bindings, the ~300 quest classes
```

The quests are a separate library because they are content, not engine: they are built against a
small interface the GameServer exposes (player, items, NPC talk, rewards), so the 59K lines of
quest classes do not reach into the GameServer internals and the GameServer builds without them.

## Refactor goals and how they are met

| Goal | How |
|---|---|
| Modular | feature folders; players are a set of components instead of one god class; quests are a separate library behind an interface; no `GetSingleton_*` (services are passed in) |
| Readable | C# names, named opcodes, small handlers, message readers/builders in `Protocol\`, XML docs naming the original function and address |
| Maintainable | pure logic (formulae, inventory rules, AOI, navmesh queries, packet layouts) in classes the tests reach without a server; documented deviations |
| CPU | owner thread with no locks; visibility grid with fixed cells and cached neighbour lists; timer wheel instead of scanning every object each tick; `FrozenDictionary` for reference data; no LINQ or closures in per-tick or per-message paths |
| Memory | object pools for objects that are created and destroyed constantly (monsters, items on the ground, skill objects); `struct` for small value types (positions, ids, stats); pooled wire buffers (BSNet already has them); `ArrayPool` / `stackalloc` for temporary buffers; reference data loaded once into compact arrays |

## Phases

Each phase lists its gate: what must work before the next phase starts.

| # | Phase | Contents | Gate |
|---|---|---|---|
| 0 | Libraries | NavMesh port, Lua host (managed Lua 5.1 VM), EngineCommon math on `System.Numerics`, the parts of ServerCommon the GameServer needs that the ShardManager did not | unit tests: load real navmesh/region files read-only, find heights and paths; load `define.sct` in the Lua host |
| 1 | Process | exe on the 2011 framework, Server.cfg, certification, cords to GlobalManager / ShardManager / AgentServer, reference data load, world and region load, GUI page | starts in the fakecert harness, certifies, loads everything; startup time and memory measured against the original |
| 2 | Enter the world | char data loader, world entry, spawn/despawn and visibility, movement, chat, teleport, logout, character save | a real client logs in, walks, chats, teleports, logs out; data saved |
| 3 | Items | inventory, equipment, storage, guild storage, NPC shops, item mall, exchange, stall, consumables, enchant/alchemy, sockets, magic options | buy, equip, move, trade, stall, plus/alchemy work |
| 4 | Combat | skills, buffs, abnormal states, formulae, death/revive, exp/SP, monsters, spawns (nests, hives, squads), AI, drops | fight monsters, level up, drops, uniques spawn |
| 5 | Social | party, party matching, guild, union, messenger, whisper | party exp/item share, guild functions |
| 6 | COS and jobs | pets, transport, mercenaries, trade/thief/hunter jobs | summon pets, job trade runs |
| 7 | World features | fortress siege, battle arena, capture the flag, temples, instances, training camp, server events, triggers | each feature checked in game |
| 8 | Quests | quest engine, Lua bindings, the quest classes | quest scripts load; quests start, progress and finish |
| 9 | Parity and performance | replay harness (same client session against the original and the port, answers diffed), soak test, profiling | no differences left that are not documented deviations |

Phases 3 to 7 depend on 2 but hardly on each other, so they can run in parallel.

## Testing

- Unit tests in `Tests\JmxVsro.Tests` (`GameServer*Tests.cs`) for the pure parts.
- Phase 1 uses the in-process fakecert harness, as for the other modules.
- From phase 2 on, checks need a real client and the shard DB. The live servers in
  `D:\Silkroad\VSRO_TestIn` are never touched: the GameServer runs from a scratch folder against a
  test certification setup that you start.

## Progress

### Phase 0: NavMesh (`JMX_Library\NavMesh`, `JmxVsro.NavMesh`) — done

The C++ `JMX_Library\NavMesh_new` as used by the server: `NavWorld` (CRegionManagerBody +
`g_pRegionManager`, the globals `m_pCurTerrain` / `m_pCurInst` / `m_pCurObj` /
`g_vNavObjEdgeHit` as members), `MapLoader` (CMapLoader), `TerrainMesh`, `ObjectMesh`,
`DungeonMesh` / `DungeonBlock`, the cells and edges, `MeshCache` (both LRU caches: 16 regions, 1024
object meshes), the zones (`NavZone`, `NavObjectInfo`, `NavZoneDef`, `NavEventArea`).

Tests (`NavMeshTests.cs`, read-only on `D:\Silkroad\VSRO_TestIn\Data`): every enabled field region
(3300) and every dungeon (17) load, link and activate in about 1.4 s (640 MB managed); 15.5K places
(3K on object meshes) and 110K moves resolve, plus 500 dungeon places and 4K dungeon moves.

Not ported (the server never reaches it):

- regioninfo.txt and its queries (`IsTown`, `GetAreaName`, `GetRegionInfoName`): the server loads
  with "skip region info".
- the move recording (`m_dwFlags` bit 0: `QueryLastMove`, `QueryMove`, the dungeon edge normal):
  the server passes no flags.
- the zone objects of the objectstring.ifo definitions (`bNoZoneObjects` is set by "skip region
  info"); the definitions are kept for `CreateZoneObject` and the "event" pads.
- `SetMemberC4` / `SetMemberD0` / the activation callback `m_dwD4`, `ReleaseAll`, `AcquireDungeon`,
  `GetDungeonInfo` of the interface: never called.
- the mesh builder (`Simplify`, `CollapseEdges`, `Validate`, `Save`, `SaveFile`, `IsEdgeUnique`;
  `m_by2088` is never set), the missing-file list and the event object markers (client tools).
- the object pools (`CInstPool` / `CMemPool`): the GC and plain objects replace them.

Hardening (the original crashes or reads past its data; documented in the code):

- file indexes (cells, edges, vertices, instances, blocks) are checked at load, and a bad file
  fails the region instead of crashing later; tile values outside the region read 0.
- a null cell or placement where the original dereferences it refuses the move.
- a missing side of an event-area cell is dropped from the zone border (the original copies
  through a null pointer).
- `MeshCache.Release` of a missing key returns -1; an entry its own release evicts returns 0.

Kept as in the original (on purpose): the quad cell edge counter that `RemoveNonInternalEdges`
does not lower; `CutRotationSuffix("x_r")` gives 0; `ResolveCell` on a terrain compares each
instance against the height the previous hit left; the order of the edge tests and the float /
double rounding of the formulas.

Found on the way: the triangle normal is (v1 - v0) x (v2 - v0), as `ComputePlane` computes it;
the header comment of `NavTriangle` names the operands the other way round.

### Phase 0: Lua host (`JMX_Library\Lua`, `JmxVsro.Lua`) — done

`LuaState` replaces `CScriptState` (BSLib\thread\ScriptState) and the statically linked Lua 5.1:

- Members map one to one: `Register`, `DoFile` (`.LUA`, else `.sct`, via `ResolveScriptPath`),
  `DoBuffer`, `DoString`, and `LastError` (the error text `CheckTopString` reads).
- Host functions get `LuaArgs`: `OptNumber` / `OptString` / `Check*` / `Push`, as
  `luaL_opt*` / `luaL_check*` / `lua_push*`.
- New: `Call(name, args)` runs a script function without building the `"Name(%d,\"%s\")"`
  text. The quest and event ports use it.
- Globals live in slots that each GETGLOBAL constant resolves once, so a global read needs no
  hash lookup. Values are 16-byte structs; numbers and booleans allocate nothing.
- Error messages are Lua 5.1's (`chunk:line: attempt to call global 'X' (a nil value)`,
  `bad argument #1 to 'F' (number expected, got table)`), because the event loader logs them.

Tests (`LuaTests.cs`):

- Hand-assembled chunks cover loops, tables, concat, compare jumps, closures with closed
  upvalues, varargs, host calls, reentrant calls and the error texts.
- The local install's 5 scripts load in 6 ms. `QUEST_LIST()` and the 528 functions it lists
  run in 3 ms, with stub host functions (35 distinct names called).

Not supported, because the scripts do not use them:

- source chunks (no compiler: a `.LUA` file is a load error, and `DoString` accepts only
  `Name(literal, ...)`, the one form the game builds);
- metatables, coroutines and the standard library (the original opens it; no script calls it).

Differences: the 20000-call depth limit also stops when the .NET stack runs short ("stack
overflow"). Results of a top-level call are dropped (the original leaves them on its stack).

### Phase 0: ServerCommon mode 2 (`ServerCommon\Reference`, `ServerCommon\Db`) — done

The game server half of ServerCommon (`#ifdef SR_GAMESERVER`, ShardDB mode 2):

- `ShardDb.GameServerMode` (2): `RegisterRefTables` registers `ShardTableLists.RefAll` (the 122
  tables of `s_aRefAll`, in its order); `RegisterInstanceTables` registers `InstanceMode2` (21
  tables). The new instance records are in `Records\Instance\InstanceGameServer.cs`.
- `ReferenceData.BuildMode2Slot` builds every mode-2 slot: siege, items, triggers, AI, rewards,
  gacha (WIN / LOSE reward sets), event zones, HWAN levels, default quests, optional teleports,
  game world NPCs, alchemy merits, collection book, the shop chain, and the drop tables (gold, opt
  level, class select, item group, assigned random drops). An unknown slot asserts.
- `ReferenceData.GameServerRules` turns on the game server reader variants: an optional teleport of
  an unknown region and a package item with a bad ExpandTerm are dropped.

Tests (`ServerCommonTests.ReferenceMode2.cs`, synthetic rows): gacha free parameters and FourCC,
WIN keys and LOSE running totals (2500 / 5000 / 10000), HWAN bonuses, default quests, and the
mode-2 table lists.

Deferred to the phase that uses them: the runtime drop logic (`RefItemDrop.cpp`, `CRefDropData`);
only the table builders are ported.

### Phase 1, part 1: the process (`SR_GameServer`) — done

The exe on the August 2011 framework (x64, console or `--gui`):

- `GameServerApp` (CGameServer): the main process and the seven overlap tasks; DB connect,
  reference tables (mode 2, `GameServerRules`), instance tables, `InitGame`, state 4, the endless
  loop checker. The log lines of the original are kept.
- `EndlessLoopChecker`: the watchdog with its log file, traces, reset and the dump-and-exit after
  the fifth stuck check. `Step()` is one pass, so the tests drive it with their own clock.
- `GameMainProcess` (CMainProcess): the loop (passes of 3 s, the game update in state 4 or 5), the
  cords (shard manager session, the connect / disconnect log lines), the server states (0x7C10
  world request, game servers up / down), 0x3C06 (`ShardInfo.Read`, now in ServerCommon) and
  `SendToShardManager`.
- `Game` (CGame): `Initialize` in the original order (locale, AbuseFilter.txt, game server
  positions, rates, timers, GM levels); the steps of later phases are marked in place.
  `Update` keeps the frame math, the slow pass and the averages; the 1 s timer keeps the query
  count ring.
- `GameConfig` (GameConfig_LoadRates), `GameTime` (CGameTime), `TickStat` (GAME_TICK_STAT),
  `GameServerIndex` (g_mapShardGameServerIndex), the GUI page.
- `StringCheck` moved to `JMX_Library\BSLib\Util` and `ScheduledCallbacker` to `JMX_Library\BSNet`
  (their C++ homes), so the shard manager and the game server share them.

Tests (`GameServerTests.cs`): rates and their log lines (`"0,1"` is 0, so the default; a missing
HwanGainFactor ends at 10.0 as in the original), the game clock, the loop checker (startup,
traces, shutdown, reset, debugger), positions, the frame update, the 0x3C06 round trip.

Deviations: the overlap tasks are not pinned to CPUs 2..3 (the engine has no affinity); a game
clock that was never started stays at 00:00 (the original divides by zero).

### Phase 1, part 2: the worlds and the map (`SR_GameServer\World`) — done

- `GameWorldManager` (CGameWorldMgr): a `GameWorld` per reference world with its kind
  (`GameWorldKind`, from the code name or GAME_WORLD_NORMALIZE_TYPE; an unknown type is logged,
  asserted and skipped), layer 0, the start positions, the arena worlds of this server's arena
  area, `CanReturnTo`. `ReferenceData.GameWorld.cs` adds the world config parameter lookups.
- `GameMap` (CMap + CAINavDataManager): the navigation mesh (`NavWorld`), a `WorldMap` per world,
  the simple dungeon data, the event zone objects (gates, region object zones), the weather round,
  `SetGameServerOnline`, `Clear`. Runtime state lives here; the reference data stays read-only.
- `WorldMap` (CWorldMap): the regions of this server's position, their meshes, climates and
  activation; the climate times from the shard manager (`OnClimateTimes`).
- `Region` (CRgn): `TerrainRegion` (8 neighbour slots, LINK_REGION ERROR), `ProxyTerrainRegion`,
  `DungeonRegion` (mesh, cell count, `SimpleDungeonData` cell table).
- `Game.Initialize` now runs the worlds, the initial resources (map, structures), the weather
  timer (600000 ms / active regions, 1000..120000) and the game servers already up in the shard.

Tests (`GameServerTests.World.cs`): world kinds, the world manager (skipped type, arenas,
CanReturnTo asserts), the simple dungeon data reader (good, bad end mark, bad offset, truncated),
and a map built on the local data (regions 25000/25001 and dungeon 32769: links, climates, cell
table, active regions, the weather round, online flags, clear; skipped without the data).

Deviations: the simple dungeon data is read from the navmesh folder of the data root instead of
DATA\navmesh of the working folder (the same folder when the server runs from its own folder).
Kept as in the original: `SetGameServerOnline` compares the region's server position to a body ID.
Deferred to their phases and marked in place: the message blocks and visibility, the NPCs of
`InitializeStructures`, the event zone effect, the world layers' update, AI and triggers.

The live start needs the user's own test certification setup.

### Phase 2 plan: three parts

1. Objects and visibility: the game object base, game IDs, the message blocks of the regions,
   the agent multicast, the world layers' users.
2. Entering: the AgentServer link, the lobby, the character data loader (SQL), the player
   object, the character data packet, the shard manager's world layers (0xBC10).
3. Playing: movement, chat, teleport, logout and the character save.

### Phase 2, part 1: objects and visibility (`SR_GameServer\Objects`, `World`, `Net`) — done

- `GameObject` (CGObj): game ID, reference object, world / layer, navigation place, direction,
  region and message block; `EnterWorld`, `MoveToPlace` (the teleport reason places without the
  move check), `UpdatePlace` (region change, other-server regions), `LeaveWorld`, `SendToBlock`,
  interactions. The type tests read the TypeID (GOBJ_TID_PREDICATE); the 300-slot interface of
  the original is not kept, each behaviour goes to the class that has it.
- `PlayerObject` (the part of CGObjPC the world needs): client address, 0x2209 client messages,
  the split sends of 0x3019.
- `GameObjectIds` (CGObjIDAllocator), `SpawnWriter` (the reused spawn data buffer 0xC66A00).
- `MessageBlock` / `TerrainBlock` / `DungeonBlock` (CMsgBlock*): links, difference lists, the
  layered object maps, `AddObject` / `RemoveObject` with 0x3015 / 0x3016 and the object lists
  0x3017 / 0x3019 / 0x3018, `SendToLayer`. The player count keeps the original's double count.
- `Region`: 6 × 6 terrain blocks, a block per dungeon cell, `FindBlock`, `BuildBlocks`, the
  difference lists after activation, `CollectBlocks` (CMap::CollectCells), `SetTime` sends 0x3809;
  `GameMap.OnTimeChanged` sends 0x3027 (one region per tick, or all when forced).
- `AgentMulticast` (CAgentMsg): 0x220A, or 0x220F lists and 0x220E above 4076 bytes.
- `GameWorldLayer`: players by JID, named values; `GameWorld.CreateLayer`, `OnObjectEnter`
  (full layer 14, GMs excepted), `OnPlayerLeave`.

Tests (`GameServerTests.Objects.cs`): IDs, the multicast (one session, the list form), block
links and difference lists, the visibility messages of NPC / two players entering, stepping and
leaving, 0x3809, and a player entering world 1 on the local navmesh, teleported to the edge,
walking into region 25001 and leaving.

Deviations: the object class pools of the original are not kept (ordinary objects); a terrain
place outside the region's cells gives no block (the original goes on with the computed
address); the terrain quad of a block and `LinkObjectBlock` are not kept (nothing reads the plane;
dungeon cells never link to the terrain, IDungeon slot 8 is 0).
Deferred, marked in place: the enter / leave event handlers, the world context controller and
trigger events, the NPC talk on sight (`OnSeenBy`), the item drop data, the 0x7C14 empty-layer
notice, the server move of a player walking into another server's region.

### Phase 2, part 2, step (a): the login (`SR_GameServer\Login`, `Net`, `Game.Players.cs`) — done

Part 2 runs in three steps: (a) the lobby and the login protocol, (b) the character data (the
loader on the shard DB, the 0x3013 packet, the spawn data of a player, the save), (c) what is
left of entering and leaving once (b) is there.

- `GameUserInfo` (GAME_USER_INFO): the login data of 0x7802 and its extra values of kinds 3 / 4.
- `LobbyEntry`, `Lobby` (CLobby): prepare (0x418 / 0x411 / 0x415 / 0x417), the load completion
  (0xB002, the party of modes 2 / 3), the stale entries (300 s in state 2), the save of a player
  that left the world (0x34B5, 0x7005), the agent server loss. The lobby reaches the game server
  through `ILobbyHost` (the main process; tests use a fake).
- `CommandSource` / `CommandDispatcher` (CCmdSrcNet / CCmdDispatcher): the client packets of a
  player by the trailing JID, queued until its frame.
- `PlayerCharacter` (CGObjPC, growing): record, command source, enter-game value (meter rate drop
  rate), 0x3020, life state byte +0x11 (`WorldState`), place and world of the record.
- `Game.Players.cs`: object and player maps, `CreatePlayer`, `EnterWorld` (the integrity counter,
  the record world on layer 1), `RemoveObject`, `DisconnectPlayer` (life state 3, taken out by the
  next frame), `OnPlayerDisconnected`; the cord losses disconnect the players (reason 4).
- `GameMainProcess.Login.cs`: 0x6208, 0x7802, 0x7803 (`EnterGame`, the login world check),
  0x3012, 0x7804, 0x34B6, 0x6903, 0x3D02, 0x3510, registered in the order of the table.
- `GameWorld.CheckEnter` / `TryGetEntryPoint` (the base world has no entry point).

Tests (`GameServerTests.Login.cs`): the login data, the dispatcher, the lobby (every error
answer, the load, the party of mode 2, the stale entries, the agent loss, the four save paths),
the handlers of the main process, and a login on the local map: 0x7802, the load, 0x7803, 0x3012
put the player into the game's maps, its block and the layer's users; 0x7804 and the next frame
take it out and the save ends the entry with 0x7005.

Deviations: the exceptions the original catches while an entry is deleted are not caught (a bug
of the port); the login world check passes the player's layer (the original passes the region
ID); 0x3D02 copies the rest of the packet (CopyPayloadFrom). Until step (b) the production host
posts no load (a login answers 0x417) and a save completes at once; `PrepareEnterWorld`,
`WriteMoveState` and the spawn data of a player are empty or refused.
Deferred, marked in place: the siege login, the server event data, the party rejoin, the passive
skills / stats / body mode / guild of OnTownGuardCreated, the harmony skills of a GM, the
character log, the open market notice, the billing URL, the client packet handlers (part 3), the
place to log in again and the members of a disconnect (part 3).

### Phase 2, part 2, step (b): the character data — done

Step (b) runs in three sub-steps: (b1) the loader, (b2) the 0x3013 packet, (b3) the spawn data of
a player, the save and the move state.

(b1) the loader (`Login`):
- `CharacterData` / `CharRecords` / `CosData` / `LinkedStorageData` (PCData / CharData): the
  loaded records; `Clear` keeps what PCData::Clear keeps.
- `ShardQueries` (`IShardQueries`, `ShardDbQueries`): the statements of the loader on connection 1.
- `CharacterLoader` (AQ_CharDataLoader): the whole load with the original SQL and log lines,
  storages, COS, pet timed jobs, magic cube storages, the collection book.
- `CharDataLoadJob` (an overlapped job): runs the loader, hands the data to the lobby, then the
  blocked whisperers to the player; the production host posts it.

(b2) the 0x3013 packet (`Items`, `Objects/Player`, `Skills`, `PlayerCharacter`):
- `InventoryItem` / `CosSummonerItem` / `StorageItem` (CGItem, 3-2-1, 3-2-3) and `ItemStorage`
  (CGStorage + CGStorageOP): load with slots, binding options, rent infos and the stack fixes;
  write in modes 1 and 2; the magic cube storages.
- `PlayerSkills` (the record part of CGCharSkillBlock: skills, masteries, the granted siege
  weapon skill, the list of top learned levels), `SkillLevels` (the next-level links and the
  siege weapon skills of SkillGlobal), `ClientConfig` (CPCClientConfig), `CollectionBook`
  (PC_BLOCK_22C0), `PlayerQuests` (the record part of the quest manager).
- `PlayerCharacter.Load` (CGObjPC::Initialize): the player takes the character data (inventories,
  ExpOffset fix, skills, collection book, quests, timed jobs, static avatars, trijob, client
  configuration, instance world data, the COS of the COS manager and of the summoner items, the
  speeds, a random direction, the daily PK reset, the PK state, the chest information, the
  magic cube storages); `Game.CreatePlayer` now takes the `CharacterData`.
- `PlayerCharacter.PrepareEnterWorld` (0x34A5, 0x3013 in parts, 0x34A6) and `WriteData` /
  `WriteState` (slot 294 / 293, mode 1); `MoveInfo` (GOBJ_MOVE_INFO), `PackedDateTime`,
  `PackageFlags` (CManager_D6A9B0); `Game.PlayerDataBuffer` (g_PCDataBuffer, 1 MiB).
- `ReferenceData.AddSkill` / `AddSkillMastery` / `AddRefObj` / `AddCollectionBookTheme`
  (internal, for tests).

Tests (`GameServerTests.Loader.cs`, `GameServerTests.CharData.cs`): the loader's 31 statements in
order and its failures; the packed time and move info; the storage (slots, options, rent, stack
logs, modes 1 and 2, the failures); a full player load and its 0x3013 bytes compared byte by byte;
the load failures and the logged fixes.

Deviations: items in a storage are not game objects (no game ID; a drop makes one in Phase 4); a
player whose load fails gives its game ID back; a collection book slot 0 is logged and skipped
(the original's vector::at throws).
Not there yet, written as "none" and marked in place: the buffs (Phase 5), the spots (Phase 3),
the quest contents / time limits / script counters and the QEVENT_GUIDE value (Phase 8: the Lua
quest manager), riding (Phase 6), the battle arena / flag world team (Phase 7: 0xFF), the
parameters past the speeds and the empty HP / MP fix (Phase 4), the job suits (Phase 9), the
0x34BA handler (Phase 4).

(b3) the spawn data, the save and the move state (`PlayerCharacter`, `Login`, `Objects`):
- `PlayerCharacter.WriteData` / `WriteState` in mode 2 (slot 294 / 293): the auto invest byte, the
  equipment only, the transformation, one name, the short trijob, the teleport / stall / trade
  scale states, the guild name and block, the state 0x13 value; `WriteSpawn` writes it through the
  new scratch stream of `SpawnWriter` (`BeginStream` / `EndStream`, reused).
- `PlayerCharacter.CollectSaveQueries` (CGObjPC::BackupDB, mask `SaveParts`): the record (all dirty
  groups), the inventory items (`ItemStorage.CollectUpdateQueries`: groups 0 / 1 dropped, group 2),
  the quests in ID order (`PlayerQuests.CollectUpdateQueries`), the trijob and safe trade, the
  client configuration (`ClientConfig.CollectUpdates`); `PrepareBackup` (the ExpOffset fix of
  BackupData).
- `CharDataSaveJob` (AQ_CharDataSaver): the statements on connection 0 (`IShardQueries.Execute`),
  the error log, the answer to the lobby or to the player; the production host posts it to the
  second overlap task (`PostCharDataSave`: Posted / NotFilled / Failed; `BackupPlayer`).
- The position store of CGObjPC::SetRegionLink: a player that leaves a block in a saved world
  (CanReturnTo, layer 1) writes region, position and world into the record
  (`GameObject.OnBlockLinkChanging`).
- `PlayerCharacter.WriteMoveState` (slot 292): the next world (`NextWorld`) for modes 2 / 3, the
  mode, the move with speed mode for mode 3 (`MoveInfo.Write(Msg, bool)`), the move values
  (`MoveValues`, m_map2030), the billing DWORD, the buy-back list.
- Log flags of b2 corrected to the original's 0x2000000 (`Fatal`) where they were `Warning`.

Tests (`GameServerTests.Save.cs`): the spawn bytes compared byte by byte (and the reused scratch
stream); the save statements (clean player, record only, all parts in order, the item dirty bits,
a trader without safe trade); the save job (statements, error log, counts, answers, pool); the
move state of modes 1 / 2 / 3. The lobby save test checks the move state after 0x7005 {JID, 2};
the local-map login checks the place stored on leaving.

Deviations: the save job is made per save (no class pool); the position is stored on every block
change (SetRegion's own store, its record save and 0x3809 come with the movement of part 3).
Not there yet, written or collected as "none": the transformation (Phase 5), the trade scale of a
cart and the COS saves (Phase 6), the guild / alliance and an active instance world (Phase 7), the
flea market (Phase 9), the asynchronous job of state 0x13 (Phase 5), the chest and timed job saves
and the buy-back list (Phase 4), the async-query flag and the player's answer of a save while
playing (part 3).

### Phase 2, part 2, step (c): the leftovers of entering and leaving — done

- The char log (`Logging`): `CharLogEntry` / `LogWriteJob` (AQ_LogWriter, `{CALL _ADDLOGCHAR ...}`
  on the log DB, `ILogQueries`) and `LogBuilder` (CLogBuilder's char part: `LogChar`,
  `LogCharByID`, the gold / place descriptions of operations 9 and 11, `FormatPosition`); posted to
  the third overlap task. `Game.EnterWorld` writes operation 9.
- The players by nickname (`FindPlayerByName2`, m_mapPCByName2).
- On activation: the trijob state (`SendTrijobState` 0x51: masks 0x40 / 0x41 / 0x50 / 0x51, the
  safe trade record, "I'm Not Trader" log) and the association icon (`NotifyApIconStatus`, level
  105, the temple worlds, not on a teenage shard).
- The disconnect: InWorld or LoggingOut; reason 4 stores the logout place
  (`StoreLogoutPlace`); the backup of the parts 12 (`IPlayerSaver.Backup`, the main process);
  `MarkLeaving` (life state 3, dirty bit 6); the records go back to their tables on release
  (`PlayerCharacter.Release` → `ReleaseRecords`; a chest without table logged).
- The peer closes: the shard manager and an agent server back up every (their) player, then
  disconnect it. The shutdown save (`Game.Shutdown` → `ShutdownObjects`: the save statements of
  every player run in line with the original's progress logs, then the objects are released).
- `ReferenceData.TryGetConfigInt` (the shard content config, e.g. TRADE_SAFETY_NUM).
- The unhandled messages (`GameMainProcess.OnUnhandledMsg` → `Game.OnUnhandledMsg`,
  `Game.Messages.cs`): 0xBC10 (`GameWorldManager.OnGameWorldList`: reset, the layers, state 3 →
  4), 0x34BA (`PackageFlags.Set`, the change broadcast to every world:
  `GameWorldManager.Broadcast` / `GameWorld.SendToAll`), 0x3809 (`GameMap.OnShardMsg`: every world
  map from the same read position); the opcodes of later phases skipped; the rest to the command
  dispatcher, so client packets reach the players. An exception skips the packet and is logged.

Tests (`GameServerTests.Leave.cs`): the char log statements; the trijob state and the association
icon; leaving and the release of the records; the shutdown statements and progress logs; the
unhandled routing (dispatch, a skipped later opcode, the layers of 0xBC10 and their reset, an
unknown world, the exception log, 0x34BA and the world broadcast bytes). The local-map login
checks the char log, the backup on logout, the backups of a closing shard manager and the
shutdown save.

Deviations: 0x3C03 (the shard time) does not set the system clock; the world layers are not
pooled (ResetLayers drops them). Not there yet: the box office, the event zone objects and the
fortress spawns of 0xBC10 (Phase 7) and its quest job 28 (Phase 8); the relay job results
(0xB866 / 0xB8F7 / 0xBB06 / 0xBC14 / 0xBC80) wait for the jobs of later phases; passive skills,
stats and body mode on entering (Phase 4); guild / camp / siege leave hooks (Phase 7); silk
(Phase 9); OnEnteredWorld, the equipment set checks, the return point of a dead player, the
messenger and the COS (with their phases).

### Phase 2, part 3: playing — steps

(a) the command pipeline (pump, filter, handler tables), (b) movement, (c) chat and emotions,
(d) logout, (e) teleport.

### Phase 2, part 3, step (a): the command pipeline (`SR_GameServer\Commands`, `Game.Pump.cs`) — done

- `Game.PumpCommands` (CGObjChar::PumpCmds, every frame from UpdateObjects): a packet while a
  database job holds the player (state byte 4, `SetAsyncQueryPending`) goes to `OnCmd`; otherwise
  `MessageFilter` (CGMsgFilter: 17 entries of rules by state value, the original's table) refuses
  it to `OnCmd` or passes it to `PlayerCommandTable` (the player's table, then the character's, by
  the low 11 bits). Unhandled (bit 0x800 or no handler): logged, life state 3, cut off (reason 4).
  An exception skips the packet and cuts the player off. The rest of every packet is checked.
- `PlayerCommands.CreateDefault`: every opcode of PC_MSG_TABLE_INIT and CHAR_MSG_TABLE_INIT;
  ported now: the client configuration 0x7158 (`ClientConfig.OnRequest`: reset, quick slot,
  options, dirty group 2), the no-ops 0x700F / 0x70C0, the skipped 0x70B6 / 0x70ED, the locale
  check 0x700D. Every other opcode goes to `Pending(feature)`: skipped, logged once per opcode
  (a port-only Notify line), so a client using an unported feature is not cut off.
- `PlayerCharacter.OnCmd` (CGObjPC::OnCmd): the refusals of 0x7034 / 0x7045 / 0x7046, the 0x70C5
  answers, 0x7158; `SendError`. `SetLifeState` 2 / 3 hands the queue to OnCmd first; a player is
  alive (1) on entering the world (`OnSpawn`, SetSpawnLifeState).

Tests (`GameServerTests.Commands.cs`): the filter's states (life, motion, trade, world, teleport,
frozen, a value outside a table); the tables (player before character, slot sharing, bit 0x800,
duplicates, replace, the default table with pending opcodes); the pump (refused to OnCmd, the
client configuration, a held player, an unhandled packet, an exception).

Deviations: the pending opcodes are skipped instead of reaching their handlers (they come with
their phases); the abnormal states of the filter are never set before Phase 4. Not there yet: the
suspected-user dump (Phase 3), the cart of a cut-off trader (Phase 6), 0x7074 / 0x7155 / 0x70EA in
OnCmd (Phases 4 / 3 / 8).

Next: Phase 2, part 3, step (b) (movement).

### Phase 2, part 3, step (b): movement (`Objects\Movement.cs`, `PlayerCharacter.Movement.cs`, `Commands\MovementCommands.cs`) — done

- `Movement` (CGObjMobile's move state, composed rather than inherited): the move info, walk /
  run speed and speed mode, the movers by command (an angle) and by destination (a place: the
  region-near check, the 5-unit same-destination check, turning to it, arriving within 0.5), the
  step (at most 160 a frame, cut to what is left). The owner's virtual StopMove / MoveBy are called
  through `IMovementOwner`, as the original calls its slots.
- `PlayerCharacter` (CGObjChar / CGObjPC): `StopMove` (0xB023 with the position when notified),
  `SetSpeedMode` (0x30D0 walk / run), `ChangeMotion` (stand, walk, run, sit: 0x30BF and the timed
  state change 0x12 through the 0.3 s schedule), the last place (saved on start / stop, checked
  every 5 s: away from it, 0x3028 to the block), `MoveToPlace` stops a moving player.
- `MovementCommands`: 0x7021 move (by command or destination; refused while casting or changing;
  0xB021 to the block: id, move, source region and position as dungeon ints or field WORDs),
  0x7023 stop, 0x7024 turn (0xB024), 0x704F motion.
- `Game.UpdateObjects`: after the pump, each player's `Update` (movement, then the schedules).
- `Msg.WriteSingle` added to JMX_Library (a float written as its bits).

Tests (`GameServerTests.Movement.cs`, local navigation data): the 0xB021 bytes, a step after
0.2 s, stop, turn, walk, sitting through state 0x12 and standing up, a move refused while sitting,
a destination move that arrives silently, 0x7022 skipped, a teleport noticed by the last-place
check (0x3028), no asserts.

Deviations: 0x7022 (move to a place, the client's cell pointers) is skipped, not ported: the
original trusts the client's position, which lets a client go anywhere. Not there yet: riding and
COS moves, the trade cart (Phase 6), casts / abnormal states stopping moves and the 4 s regen
schedule (Phase 4), transformation speeds (Phase 5).

Next: Phase 2, part 3, step (c) (chat and emotions).

### Phase 2, part 3, step (c): chat and emotions (`Commands\ChatCommands.cs`, `PlayerCharacter.Chat.cs`) — done

- `ChatCommands.OnChatRequest` (CGObjChar::OnChatRequest, 0x7025): a chat block of the command
  source (extra 4) answers 0x3405 {kind, packed time} and skips the request; the region chat (type
  3 for a GM; a player goes through the limiter) as 0x3026 to the block; the whisper to a player
  of this server (0x3026 {2, name, text}; a target that blocks the sender, or the sender itself,
  gets nothing and the sender success) or relayed to the shard manager (0x7808 {0x7025, 2, JID,
  index, target, name, text}, no answer); the GM notice relayed (0x7808 {0x7025, 7, text}); type
  10 nothing, 17 dropped, an unknown type cuts the player off. Texts over 0x80 bytes are cut and
  get "...". The answer 0xB025 {1, or 2 and the error; type, index}.
- `ChatLimiter` (PC_CHAT_LIMITER): the fourth message within 4 s or the sixth within 10 s blocks
  the region chat for 10 s; `CheckChatLimit` (0x302D {10} for the refused one, 0x200D while
  blocked); `NotifyIfBlocked`, `PackSystemTime` (SystemTime_Pack).
- `ChatCommands.OnEmotionRequest` (0x7091): 0x3091 {game ID, emotion} to the block.
- `Game.TickCount`, `Game.ShardManagerSender` (the main process's SendToShardManager; tests
  replace it); `Game.IndexPlayerName` (internal, tests).

Tests (`GameServerTests.Chat.cs`, local navigation data, two players): the region chat, the cut
text, the limiter (refused, blocked, free again), whispers (delivered, blocked by the target,
relayed), the errors of every type without its group, types 10 / 17, the emotion, the chat block
of the command source, the cut-off of an unknown type.

Deviations: none in behaviour. Not there yet: the party chat (Phase 5; until then 0x200A), the
guild and alliance chats (Phase 5; 0x200B), the stall (Phase 3; 5), the training camp (Phase 7;
0x200F): no player has one of these before its phase.

Next: Phase 2, part 3, step (d) (logout).

### Phase 2, part 3, step (d): logout (`Commands\LogoutCommands.cs`, `PlayerCharacter.Logout.cs`) — done

- `LogoutCommands.OnLogoutRequest` (CGObjPC::OnLogoutReq, 0x7005 {mode}): refused with 0x801
  for a player who is not safe (state 0x0D with PK state 1 / 2, or a job suit), with 0x802 while
  a teleport runs; otherwise `Logout(true)` and 0xB005 {1, countdown, mode}.
- `OnLogoutCancelRequest` (0x7006): 0xB006 {1}, world state 1 again; {2, 0} when not logging out.
- `PlayerCharacter.Logout` (sub_50EF70): StopActions (a moving player stops with 0xB023), world
  state 4, the countdown (5 s; 20 s for an unsafe player without the save flag).
- The 1 s schedule of a player (CGObjChar::Init registers it after the four of Reset;
  OnTick1s, the world controller's slot 11, vf415): the countdown; at 0 the game sends 0x7808
  {0x300A, JID} to the shard manager and disconnects the player (reason 4, `Game.FinishLogout`
  from UpdateObjects right after the player's update).
- `PlayerCharacter.SetStateByte` (internal; the plain cases of SetCharacterState, tests).

Tests (`GameServerTests.Logout.cs`, local navigation data): the cancel without a logout, the
request and its answer, a move refused by the filter while logging out, the cancel after two
ticks, the refusals 0x801 (PK, job suit) and 0x802 (teleport), a moving player stopped, the end
of the countdown (0x7808 {0x300A, JID}, disconnected), no asserts.

Deviations: vf415 finishes the logout inside the tick; the port marks it due and the game
finishes it right after the player's update (same frame, same order for everything ported).
Not there yet: the 60 s of a trade item and closing the trade / stall (Phases 6 / 3); the free
battle team, siege and guild refusals (Phases 7 / 5); the auto command, navigator and skills
that StopActions also stops (Phase 4); the world controllers (Phase 7: slot 11 is vf415 for
every world until then, vf416 in a siege world).

Next: Phase 2, part 3, step (e) (teleport).

### Phase 2, part 3, step (e1): the move to another place (`Game.Teleport.cs`) — done

Every teleport of the original is a server move: CGObjPC::MoveTo never places the player
itself. Step (e) is split: (e1) that core now, (e2) the requests made through NPCs with Phase 4
(they need NPC objects: FindTarget, the interactions, the teleport links, the spawn targets).

- `Game.MovePlayer` (CGObjPC::MoveTo): refused for region 0, a region without a reference row,
  a layer 0 (asserted) or a region whose game server (AssocServer, the farm position) is not
  running; otherwise the actions stop, the player leaves the world, the target becomes its next
  world (`NextWorld`), a world one can return to goes into the record, and the player is
  disconnected with mode 2 / 3. The lobby already ported saves it, resets the client (0x34B5),
  ends with 0x7005 {JID, mode, move state} on 0x34B6, and the login of mode 2 brings it back.
- `Game.IsGameServerOnline` (this server is in the list once it runs, from
  OnServerBodyStateChanged).
- 0x705B (CGObjPC::OnTeleportCancelReq): {2, 6} without a teleport, else `ClearTeleportState`
  (0x30BF kind 11).

Tests (`GameServerTests.Teleport.cs`, local data, through the main process and lobby): the
refusals, the move (next world, record, mode 2), the save and client reset, 0x7005 with the move
state, the entry again at the target, a world one cannot return to (record kept, mode 3), layer
0. The cancel is in `GameServerTests.Logout.cs`.

Not there yet: closing the trade / stall (Phases 6 / 3); the teleport jobs of the states 1 .. 3
(return scrolls, Phase 3; NPC teleports, Phase 4) and the job removal of the cancel; (e2) 0x7059
designate, 0x705A teleport relay (0x7CE6 to the shard manager) and its answer
(CGObjPC::OnTeleportRequest), 0x751D return to the saved place, ReturnToTown: Phase 4, with the
NPCs. The entry into an instance world from the next world context comes with Phase 7.

Phase 2 is complete in code apart from (e2). Its gate (a real client logs in, walks, chats,
teleports, logs out) needs a live run by the user; a teleport needs a GM move or the NPCs.

Next: Phase 3 (items), the first fan-out phase (confirm with the user first).

### Phase 3 plan: the shared item core first, then the fan-out

The user approved: the shared core is written here (slices a .. c below), then 3 .. 4 subagents
run in parallel on (1) consumables, (2) enchant / alchemy, magic options and sockets, (3)
exchange and stall, (4) the item mall. The NPC shops wait for the NPCs (Phase 4).

### Phase 3, core slice (a): inventory moves (`Items`, `Commands\StorageCommands.cs`, `Game.Storage.cs`) — done

- `Items\StorageUpdate.cs`: STORAGE_UPDATE: `StorageOp`, `StorageError` (the verified codes:
  Ok 1, Dead 2, NotInDB 3, InvalidOp 5, BadSlot 0x1806, Full 0x1807, NoItem 0x1809, Denied
  0x180E, PostFailed 0x1811, CountTooBig 0x1814, BadCount 0x1829, Busy 0x1834, Silent 0x189B),
  `Read` (table of all 44 request layouts) and `Write` (every answer layout of sub_4F76E0).
- `Items\ItemStorage.Slots.cs`: CGStorageOP (SetItem, PopItem, MoveItem, SplitItemTo, SwapItem,
  RemoveItemByUpdate with CheckType, RemoveItem, FindFirstEmptySlot, CountCanBeMerged) and
  CGStorage::MoveItemInside; `UpdateLogger` is CLogBuilder::LogStorageUpdate (set at EnterWorld).
- `InventoryItem`: GetMergeCount, SplitStack (record copy, no ID64), IsSpecialty, IsGoldType1,
  IsFullStack, HasID64.
- `Items\StorageJob.cs` / `StorageUpdateJob.cs`: AQ_SlotUpdater (type 8; an inventory merge that
  keeps its source has no statement: the stacks go with the character save) and
  AQ_StorageUpdater (type 1) with BuildMoveInStorage (`_STRG_MOVE_ITEM`, `_STRG_MERGE_ITEM`,
  `_STRG_SPLIT_ITEM` with the two bigint in/out parameters, `_STRG_SWAP_ITEM`), Execute,
  SetItemDBID, OnComplete / OnFail with the original's log lines.
- `IShardQueries.ExecuteWithReturnValue` / `ExecuteWithParams` (connection 0).
- `Game.Storage.cs`: STORAGE_UPDATE::Post (`GameServices.StorageJobPoster`, the main process
  posts to overlap task 1), OnStorageUpdated / OnSlotUpdated / OnQueryFailed, LogStorageUpdates.
- `Commands\StorageCommands.cs`: CGObjPC::StorageOperation (0x7034, both tables) with the
  g_apfnPCStorageOp slots; operation 0 inside the inventory. The other operations of the table
  answer InvalidOp and are noted once ("Not ported yet: storage operation 0x..").
- `PlayerCharacter.SendStorageUpdate` (0xB034 {1, answer}).
- `LogBuilder.LogStorageUpdate`: the item log (slice c).

Tests (`GameServerTests.Storage.cs`, local data): move, partial merge (no statement, full stack
logged), full merge (source removed, logged), split (ID64 9001 and serial from the parameters),
swap (target slot first), the refusals 0x1806 / 0x1809 / 0x1829 / 0x1814 / 5 / 0x1834, a failed
statement (logged, no answer, disconnect).

Not there yet: see slices (b) and (c). The pet inventory (operation 0x10) comes with the COS
(Phase 6).

### Phase 3, core slice (b): the equipment (`Commands\StorageCommands.Equip.cs`, `PlayerCharacter.Equip.cs`) — done

- `InventoryItem.Equip.cs`: the TypeID predicates (IsEquip, IsWeapon, IsBow, IsCrossBow,
  IsShield, IsArmor, IsAccessory, IsRobe, IsBullet, IsArrow, IsBolt, IsJobEquip, IsJobSuit,
  IsAvatarItem, IsDevilSpirit, IsHandEquip, ...), GetEquipSlot, IsVisibleEquip, IsBroken (from
  the durability), IsCompatibleWith, GetRentState (CheckPeriod), GetReqLevel, CheckReqLevel,
  CheckEquipSlot (equipment / bullets / other), CheckEquip / CheckUnequip (no job suit).
- `ItemStorage`: CountItem, CountEmptySlot, GetFirstItem, FindItemHasSameTID, HasOwner.
- `StorageCommands.Equip.cs`: AttachEquipItem (armour kinds, accessories, weapons with the shield /
  bullets / ammunition sub-updates, shields and bullets with the two-handed weapon out, the empty
  bullet stack removed), DetachEquipItem, Attach / DetachJobEquipItem, LogAbuser.
- `PlayerCharacter.Equip.cs`: ApplyEquipChanges / OnEquipMoved (0x3038 {ID, slot, item mode 2} and
  0x3039 {ID, slot, RefObjID} to the region, the put-on / taken-off lists), CheckEquipsetIntegrity
  and CheckAvatarsetIntegrity with the original's log lines. StorageOperation disconnects on a
  broken set; OnStorageUpdated / OnSlotUpdated check them again.
- `StorageUpdate`: the original's defaults (slots and bytes 0xFF) and `Reset`.

Tests (`GameServerTests.Storage.cs` `PlayerEquipment`): sword and shield on, the bow swapping with
the sword and the shield with the arrows (sub-update, both swaps, the notices), the bow off with
its arrows, armour kinds (0x1832), the ring's slots (0x180E), the level requirement (0x186C), a
broken set (no answer, logged).

Not there yet, with their systems: the stat effects of ApplyEquipChanges (Phase 4), Str / Int
from the character stats (the record's until Phase 4), the job suits (SendJobSuitChange, the job
checks, the move to town: Phase 6), the siege weapon's guild authority (Phase 5; refused until
then), the binding options (magic options), the put-on event (Phase 8), the avatar operations
0x23 / 0x24 and the drop of an equipped item (with those operations).

### Phase 3, core slice (c): item stats, item text, item log, add / delete statements — done

- `Items\InventoryItem.Stats.cs`: CGItemEquip's stats (`EquipStats`, made in `InventoryItem.Create`
  as CGItemEquip::Initialize does; job equipment has the maximum durability 1): UpdateStats
  (CalcBaseStats per armour / weapon / shield / accessory, ApplyMagParams with 'er' / 'hr' /
  'duru' / 'nrep' / 'dura', the durability cut to the maximum except devil spirits),
  GetOptLevel (binding option type 2 and 'rein'), GetVariance, FindMagParam, GetMagParamDesc,
  `MagParamCode`. `RefMagicOptFunc.Dword10` / `Dword14` are the descriptor DWORDs the game server
  reads (0 for a six-values descriptor: a pointer in the original).
- `Items\InventoryItem.Text.cs` + `ItemMagicText.cs`: CGItem::GetText (kinds 1 / 2 / 4 / 8) and
  MagText_Build with both ITEM_MAGTEXT tables (log texts and bless texts).
- `Logging\LogBuilder.Items.cs`: `ItemLogEntry` (_LogItem, kind 1, `_ADDLOGITEM`), LogItem,
  LogStorageUpdate, GetStorageLogOperation, FillItemLog (storage choice, FillItemSerial,
  AppendRentInfo, SetEquipmentData, SetItemRefAndData, MakeLong) with the cases 10 .. 16, 20, 21,
  73, 119, 120, 146, 147; posted to overlap task 3 (`LogBuilder.ItemPoster`). A log operation
  without its case is noted once and writes no row: each feature adds its cases.
- `StorageUpdate`: `PC` / `PC2` (m_pPC / m_pPC2, set by StorageOperation and the sub-updates) and
  `ParamItem` / `ParamObject` (m_adwParam[1] / [2] when they hold pointers).
- `Items\StorageUpdateJob.Items.cs`: BuildAddItem (`_STRG_ADD_SPECIALTY` / `_ALCHEMYSTONE` /
  `_ITEM_MAGIC` / `_EXPENDABLE` / `_EQUIP_NORMAL`, CheckOptLevel, LogAddItemFailure),
  BuildDeleteItem (`_STRG_DEL_ITEM`), and after the new item's ID64: the binding options
  (`_Bind_Option_Manager`) and the rent info (`_Rent_Info_Manager`, `FormatRentInfo` /
  `ExecRentInfo` shared with the package updater). Create builds the operations 6, 7, 8, 9, 14,
  15, 28 (17 / 18 / 21 / 22 are the COS's: Phase 6).

Tests: `PlayerStorage` / `PlayerEquipment` check the item rows (a move or swap inside the bag and
equipping write none, as CheckType keeps operation 0 out of LogStorageUpdates; a full stack, a
removed stack and a split do), case 10 with the maximum durability, the item text; `ItemStats`
(the stat formula, the cut, the detail text); `StorageAddDelete` (add / magic add / delete
statements, the ID64 and serial, the rent statement, the refusals 602 and 427).

Not in the core, with the features: the linked storages (operations 0x27 / 0x28 / 0x29,
BuildMoveBetweenStorages), the chest (Phase 4), the cash item purchase (operation 24, item mall),
the restored sold items (operation 34, NPC shops in Phase 4).

### Phase 3, consumables: the item use request 0x704C (`Commands\UseItemCommands.cs`, `Items\Consumables`) — done

- `Commands\UseItemCommands.cs`: CGObjPC::OnUseItemReq (0x704C, 0x510980) with every check the
  ported systems allow (not encoded: logged and disconnected, the item still used; stall state
  0x1835; held by a database job 2; slot 0x1806; no item 0x1809; rent 0x183D; not alive 0x1889
  with the 3-3-13 TypeID4 6 exception; CanUse 0x183E; TypeID / ID64 3; empty stack asserted, count
  1, 0x1814; cool time 0x185B; quest / event items in a siege world 0x18F3; the level requirement;
  the guild point items 0x18CB), DoJob, the item log of operation 0x10, the stack count or the
  delete of the last item, {1, slot, count, TypeID}, 0x305C to the region and the cool time.
  SendUseItemError with its log line and disconnect for 0x1814 / 0x1811.
- `Items\Consumables\ItemUse.cs`: CGItem slot 306 by class (CGItemExpendable::DoJob,
  CGItemEquip::DoJob, the COS items, CGItem's assert) and the TypeID3 / TypeID4 dispatch;
  `ItemUse.Scrolls.cs`: UseSummonOrScroll (TypeID4 1 resurrection / thief den, 3 return with the
  points A / B and the optional teleports, 5 the shard-wide chat 0x7808 {0x7025, 6, name, text}),
  UseReturnScroll, UseResurrectScroll and the checks of UseMiscItem / UsePotion / UseResurrection.
- `Items\Consumables\ItemCoolTimes.cs`: PC_BLOCK_1F40's item part (IsCoolTimeOver,
  StartItemCoolTime below 5 minutes, the group bytes).
- `Objects\PlayerCharacter.Teleport.cs`: CGObjChar::SetTeleportState with the teleport job
  (AJStateChanger of AJ_STATE_TELEPORT in the timed state changes: the wait while a database job
  holds the player, the targets 1, 2, 3, 7), GetReturnPointA / B, SaveCurPosAsLastTelPosition;
  0x705B now removes the job (a slot-183 job is kept). `Game.Consumables.cs`: the move of the job
  (MovePlayer, then the state cleared), CGObjPC::DelItem_EXT for a whole inventory stack (operation
  0x0F), CGameWorldMgr::Sub5F6C90 / IsSiegeWorld.
- `LogBuilder.FillItemLog`: cases 40 / 41 (the deleted item, with the token texts).

Tests (`GameServerTests.Consumables.cs`): the use of a cash item (answer, 0x305C, item log 0x10,
cool time and its refusal), the last item (operation 0x0F, `_STRG_DEL_ITEM`, 0xB034, item log 41),
every refusal, a pending effect, the empty stack, the not encoded request; the scrolls (the return
scroll's refusals, state, log 11 {4, kind}, cancel, the job's wait and move, the chat relay, the
thief den and resurrection scrolls, the job to town); the move through the game frame; the cool
time block and the logged TypeIDs.

Not there yet, each noted once ("Not ported yet: item use ...") and answered with the result the
original holds before the effect (0x183E; 2 in UseMiscItem), the item kept: the potions and status
potions, the Hwan potion, the skill, premium, data stream, resurrection and open market items, the
item cool times of 5 minutes and more and the used item limits / buff items (CUsedItemLimit,
CBuffItem: the timed job manager), the summon scrolls (Phase 4 / 6), the job to town
(ReturnToTown, Phase 4), the pet items, pet rent time and COS summoners (Phase 6), the guild items
(Phase 5), the siege items, instance world entry and the flag event items (Phase 7), the quest use
event (Phase 8: a quest item answers 2), the static avatar, collection book, repair, mutation,
character model, avatar period and inventory expansion items (their jobs: OffsetItemDurability,
MutateItemAt, DB_Update_CHAR, AQ_AvatarSpecial, AQ_StorageExpander), the avatar item activation.
Always passing until their systems: the stone buff, the query blocks 8 / 0x20000, the use events
of the event handlers, the cart, the running siege, the entry limits of a data-driven world.

### Phase 3, exchange and stall — done

- `Trade\TradeSession.cs`, `Trade\TradeManager.cs`: CTradeMgr (open / establish / steps /
  confirm / exchange / DealIt / close with the 0x3088 notices and the trade item log rows 50 .. 60,
  70 .. 77, 80 in `Logging\LogBuilder.Trade.cs`), the item / gold lists of each side, the
  receiver slots, the 320 distance check and the InteractionAbuser log.
- `Trade\Transaction.cs`: transaction / CWaitResponse (type 1, the trade invitation: 0x3080,
  the 30 s timeout, the answers through 0x7080) and the transaction manager ticked by OnTimer1s.
- `Trade\ItemExchangeJob.cs`: AQ_ItemXChanger (`_STRG_MOVEITEM_NEW` operation 38 per moved item,
  the `RemainGold` updates) posted to overlap task 1 (`Game.ExchangeJobPoster`).
- `Trade\FleaMarket.cs`, `Trade\FleaMarketManager.cs`: CFMarket / CFMarketManager (open with the
  title suffixes, the change operations 1 .. 7, enter / leave, buy, sold out, the stall chat).
- `Commands\ExchangeCommands.cs` (0x7080 .. 0x7084), `Commands\StallCommands.cs` (0x70B1 .. 0x70B5,
  0x70BA), `Commands\StorageCommands.Trade.cs` (storage operations 4, 5, 0x0D), `Game.Trade.cs`
  (CloseTradeAndStall on logout / disconnect / teleport, LeaveTradeStates), the stall title in the
  spawn data.

Tests: `PlayerExchange` (two players trade items and gold: invitation, steps, the moves, the rows),
`ExchangeCancelPaths` (declined, timed out, cancelled, empty, the partner gone), `PlayerStall` (a stall
opened, visited, bought from, left, closed by the owner and by the logout).

Not there yet: the pet checks on a trade (Phase 6), the exchange quest event (Phase 8), the
logout countdown with trade items (Phase 6), the stall purchase through the ware network
(context 2) and the contexts 3 / 4, the other wait-response types (Phases 4 / 5 / 7), the open
market search state 9 (Phase 9), the trade close on death (Phase 4), the hide / party check of
the stall target and the NPC talk end on a trade (TerminateMenuReq).
### Phase 3, enchanting: reinforcement, stones, sockets, avatar bless (`Items\Enchant`, `Commands\EnchantCommands.cs`) — done

- `Commands\EnchantCommands.cs`: OnReinforceReq 0x7150, OnStoneEnchantReq 0x7151, OnSocketReq
  0x716A (1 cancel, 2 the stone inserted as a make-stuff job, 3 / 4 a socket made / a stone erased
  at once), OnAvatarEnchantReq 0x74A7, OnBlessAvatarItemReq 0x74A9 (CBless_AvatarItemWithNPC).
- `Items\Enchant`: the CEnchant objects (`Enchant.cs`: entries, rent check, materials consumed
  through DelItem_EXT in `InventoryOps.cs`, the stone roll, attribute / magic assimilation),
  `EnchantReinforce.cs` (CEnchant_Reinforce with the elixir / lucky powder / 'luck' ratio and the
  plus reset at a failure, CEnchant_UpperReinforce with the binding option type 2),
  `EnchantStones.cs` (attribute stones, magic stones, the avatar enchantment that answers 2 as the
  original), `EnchantSockets.cs` (socket maker, stone eraser, stone inserter with the magic option
  group roll), `BlessAvatarItem.cs`, `MakeStuffSteps.cs` (CGObjPC::ExecuteMakeStuff /
  the socket insert step, the answers 0xB150 / 0xB151 / 0xB16A / 0x34A8 / 0x34AA),
  `MakeStuffState.cs` + `Objects\PlayerCharacter.MakeStuff.cs` (PC_MAKESTUFF_STATE, the job ticked
  in OnTick1s: the step at the fourth tick, a dead player aborts), `BindOptionJob.cs`
  (AQ_BindOptionWithItem, `_Bind_Option_Manager`, AQ type 29), `Items\BrutalQueryJob.cs`
  (AQ_BrutalQuery: the record's UPDATE), `EnchantServices.cs` (the roll source `ServerGlobals.Rand`,
  the job posters and the parameter hook, replaceable by the tests).
- `Items\InventoryItem.Enchant.cs`: the magic parameter add / set / remove, the variance, the
  socket state and binding option type 1 helpers of CGItem / CGItemEquip used by the enchants.
- `Logging\LogBuilder.Items.cs`: FillItemLog cases 40 / 41, 90 / 91, 113, 130 .. 137, 148, 159, 160.

Tests: `EnchantReinforcement` (success / failure, the elixir stack, the last elixir deleted, the
UPDATE, the rows 0x5A / 0x5B / 41, cancel and the refusals), `EnchantStones` (magic stone,
attribute stone, the full counter 0x5422), `EnchantSockets` (socket made with `_Bind_Option_Manager`
kind 0, the existing socket 0x6C0B, the stone inserted from the group, erased, the rows 0x9F),
`EnchantAvatarBless` (bless option, row 0x94, the errors 9 / 3 / 8 / 10, 0x74A7 answering 2).

Not there yet: 0x7155 OnMakeStuffReq and 0x7157 OnResolveEquipCheckedReq (still in the pending
list: they need AddItem_EXT and the resolve tables); CGObjPC::ContinueMakeStuff (make-stuff kinds
1 / 2, noted once); DelItem_EXT kinds 2 / 6 (COS / linked storage items, noted once: the
reinforcement with an elixir inside a magic cube 3-2-3-1 is refused with 0x5410 until then); the
ParamKeeper parameters 172 / 173 (the success bonus, 0 until Phase 4); the equipped item's stat
refresh and the socket skills on the character (Phase 4).
### Phase 3, item mall

- `Items\Mall\ShopFactory.cs`: CGShopFactory / CShopAppFactory (Build of the groups without an
  NPC, AddGroup, FindGroup, FindShopApp), `ShopContext` (the services a shop uses: reference
  data, shard queries, teenage shard, local time, the shard manager link, the rent record
  factory, the item log), CGShopAppGroup (`ShopGroup`: the shops, the stock quantity and stock
  period maps, ReduceStockQuantity, SendStockInfo 0xB121).
- `Items\Mall\Shop.cs` + `Shop.Buy.cs`: CShopApp / CGShop (LoadGoods, LoadStockQuantity from
  `_ShopItemStockQuantity`, LoadStockPeriod, CalcPrice, CheckAccess) and the purchase: CheckBuy,
  CheckPrice, CheckPayment, CalcBuyPrice, CheckBuyItem, BuyItem (the items cloned into the
  inventory, the rent info, PutBoughtItem), PayAndUpdateStock (0x3167 to the shard manager),
  PayPrice (the silk parts, OffsetGold with 0x304E).
- `Items\Mall\PackageItem.cs`: CPackageItem / CGPackageItem (the item records of the scrap items,
  the rent rows, the stock record and period, ClampBuyCount, the currency prices).
- `Items\Mall\ShopPrice.cs`, `ServiceConditions.cs`: RefPrice with the currency kinds, the
  service conditions USLV / GDLV (SC_Check, SC_CheckAll, SC_CheckItemConditions).
- `Items\Mall\PackageItemJob.cs` + `PackageItemQueries.cs`: AQ_StorageUpdaterForPacakageItem (job
  type 18): `_STRG_ADD_PACKAGEITEM` / `_STRG_ADD_PACKAGEITEM_WITH_STOCKQUANTITY`, the rows (items,
  amounts, result), the rent info statements of operation 24, the Init / DoWork failures.
- `Game.Mall.cs`: the factory, InitializeSilkmall ("Silkmall is successfully initialized"),
  OnPackageItemBought (GObjPC.cpp:1305: the checks, the amounts, ID64 / serial, the out-of-stock
  result, the item logs, the answer), the shard manager's 0x3167, OnShardMsg_AA00.
- `Objects\PlayerCharacter.Silk.cs`: the silk (0x3153), the shard's silk update (0x3154),
  ApplyUpdatePrice and the rent tail of the purchase answer.
- `Commands\MallCommands.cs`: 0x7121 (the stock of a group) and STORAGE_UPDATE operation 0x18.
- `Logging\LogBuilder.Items.cs`: FillItemLog case 35.

Tests: `MallPurchase` (0x7121 without stock, the refusals 0x18AB / 0x1806 / 0x1809 / 2 / 0x1880,
the statement, 0x3153 then 0xB034, the item's ID64 and serial, the item log, the silk update
0x3154, a rejected purchase and a failed statement); `MallStockAndRent` (the stock query, 0x7121
with the stock, 0x3167 both ways, the stock statement, the rent statement and tail, the
out-of-stock result 6351 and the empty stock 0x18CF).

Not there yet: the guild points price (mask 8: no guild objects, Phase 5; refused 0x18C4) and the
guild level condition (fails until Phase 5), honor points (training camps, Phase 5 / 7), the
token prices and operation 0x2B (NPC shops, Phase 4), the cart of a trade good (COS, Phase 6),
the NPC tax on a gold price (NPC shops; 0 here), the silk loading of a player (AQ_GDBSelector,
Phase 9) and the 0xB808 relay that carries 0xAA00 (`Game.OnShardSilkUpdate` waits for it), the
gacha 0x7118 (Phase 4), operation 24 through STORAGE_UPDATE::Post's BuildBuyCashItem (unreachable).


### Phase 3, open market (`Trade\OpenMarket`, `Commands\OpenMarketCommands.cs`, `Game.OpenMarket.cs`) — done

- `Protocol\OpenMarketOpcodes.cs`: 0x7506 .. 0x750E and their answers, 0x350D (the goods changed),
  0x3510 (the sold item notice from the shard manager), the error codes 2, 3, 0x7008 .. 0x7022.
- `Trade\OpenMarket\OpenMarketGoods.cs`: the goods (CopyFromRecord / CopyFromSearchRecord, the sale
  of 3 days and the keep of 28, WriteTo with the MkTime32 end time) and the search context.
- `Trade\OpenMarket\OpenMarketAgent.cs`: the player's goods (AddGoods, CalcFreeSlots, PutonGoods,
  PutoutItemWithDBIDX / OverTime, OnServiceEnded with the GS-4131 fix, CheckExpired, ReceiptGoods).
- `Trade\OpenMarket\OpenMarketJob.cs`: AQ_OpenMarket (operations 0 .. 8) with the original SQL;
  deviation as for the exchange: the game objects change on the main thread (Init, OnComplete /
  OnFail), Execute runs only the statements, the item logs and the gold change are noted and made
  after it.
- `Trade\OpenMarket\OpenMarketManager.cs` + `.Answers.cs`: the requests (put on, put out, purchase,
  search, select, detail, receipt), the fees (price tiers, set and sell fee rates from the config),
  the search contexts and pages, the answers, the sold notice (0x3510), the item logs 0xA3 .. 0xA8.
- `Objects\PlayerCharacter.OpenMarket.cs`: the agent, the ticket (timed job category 11, read from
  the `_TIMEDJOB` records until the timed job manager exists).
- Hooks: the open market mode (state byte 6 = 9) ends in CloseTradeAndStall, on 0x7507 and on a
  disconnect; the agent is cleared on release.

Tests: `OpenMarketPutonAndReceipt`, `OpenMarketSearchAndPurchase`, `OpenMarketFeesAndExpiry`.

Not there yet: the NPC entry (interaction 0x23, `Game.StartOpenMarketSearch` waits for Phase 4),
the 60 s player tick that calls UpdateOpenMarketGoods (Phase 4 / 6), the ticket keeper timed job
(Phase 6); no test of the put out (cancel) yet.

### Phase 3, item quotation (`Items\ItemQuotationJob.cs`, `Commands\QuotationCommands.cs`) — done

- 0x74D4 {NPC ID} → AQ_ItemQuotation (job type 27, the first overlap task): `_ITEMQUOTATION` rows of
  the NPC in service; 0xB4D4 {count, {RefItemID, percent}} with the original float / double /
  DWORD steps and the CLAMP log. Fix: a price of 0 gives 0 (the original divides by zero). A failed
  select sends the empty answer, logs "AQ Failed! Log out!! [AQType: 27]" and disconnects.

Tests: `ItemQuotation` (the select, the percents, both clamps, the price 0, the failure).

Phase 3 is done apart from what needs NPCs (Phase 4): the gacha 0x7118, 0x7155 / 0x7157, the NPC
shops and chest, the open market NPC entry. Next: Phase 4 (combat), the largest phase.

### Phase 4 plan: the character core first, then the fan-out

The C++ of Phase 4 is about 30K lines: the skill engine (ZoeZoeRnd.cpp 8.2K, skill\SkillGlobal.cpp
3.1K, GSkillObject, sTargetHitResult, CoolTime, GCharAbnormalStatusMgr), the characters (GObjChar,
GObjChar_2, GObj), the NPCs and monsters (GObjNPC, GObjMob, GObjNPCNPC), the AI (AITactics,
AITactics_ExtRoutine, AIState*, AISkill, AINest, AIHive, AISquad*), Formulae.cpp, the auto command
actor, and the combat parts of GObjPC (exp, death, revive, pick up).

Core slices (Claude):
- (a) the character layer: `CharacterObject` (CGObjChar) between GameObject and PlayerObject, the
  parameter keeper (`Objects\Params`), the player's parameters, the equipment parameters, the stats
  (0x303D), HP / MP changes (0x3057) and regeneration.
- (b) NPCs and monsters: CGObjNPC / CGObjMob / CGObjNPCNPC objects, their spawn data, the nests
  and hives that place them (no AI yet: they stand).
- (c) the formulae (Formulae.cpp) and the skill pipeline: the action request 0x7074, the skill
  actor, targets, hit results, damage, death, exp / SP.

Fan-out after the core (subagents, confirmed with the user): the AI (tactics, states, squads), the
abnormal states / buffs / cooldowns, NPC interactions (shops, teleports 0x7059 / 0x705A / 0x751D,
gacha 0x7118, chest, the open market entry 0x23, 0x7155 / 0x7157), drops and pick up.

### Phase 4, core slice (a), step 1: the parameters (`Objects\Params`, `Objects\CharacterObject.cs`) — done

- `Objects\Params\ParamDefs.cs`: g_aParamDef (the 117 definitions) and a direct lookup table for
  g_mapParamDef; `ParamID` names the IDs the port uses by name; `ParamCategory`.
- `Objects\Params\Param.cs`: CParamElementCategory (`ParamModifiers`, in key order) and CParam
  (SetModifier with the neutral value, links, Remove, Calc with the original float / double steps
  and the CLAMP log). Deviation: a link's modifier key is 0xFFFF0000 plus the order the keeper made
  the parameter in, not the address of the CParam. No pools.
- `Objects\Params\ParamKeeper.cs`: CParamKeeper (Set, Link, Remove with the speed update and the
  stats of a player, RemoveFromAll / AndNotify, GetValue, Update, GetBaseModifier).
- `Objects\CharacterObject.cs`: the state block (a player 0x15 bytes, an NPC 6), the parameters,
  HP / MP, MaxHP / MaxMP / Level from parameters 3 / 4 / 0, InitParams, the regeneration flags.
  `PlayerObject` derives from it.
- `Objects\PlayerCharacter.Params.cs`: CGObjPC::LoadRefParams (the links, the element resistances,
  the fixed values, the level factor 1.02 ^ (level - 1)); the load runs InitParams; an empty HP / MP
  of the record becomes 40 % of the maximum (InitStates); UpdateSpeed reads parameters 23 / 24.

Tests: `ParamKeeperMath` (the categories, the neutral value, the clamp, the notices, links and the
neutral-0 quirk of a removed link), `PlayerParams` (HP / MP of level 1 and 10, speeds, fixed values).

Not there yet: the ride / transformation speeds (Phases 5 / 6).

### Phase 4, core slice (a), step 2: skill data, equipment stats, 0x303D — done

- `Skills\SkillSlot.cs` (generated from SkillGlobal.h: the 210 SKILLPTR_ places) and
  `Skills\SkillParams.cs`: RefSkill::ParseParams (sub_587630) with s_aParamDef (164 codes) and
  s_aGetvDef (40), the flag bits, efr / setv / reqi / getv / ssou, the unknown-code logs. The port
  keeps the index of a place's first value; the values are a copy of Param1 .. Param50 padded with
  zeros (the original reads the fields after the row past Param50).
- `Skills\SkillTable.cs`: SkillSystem_Initialize (sub_5893E0): the ReqWeapon log, the casting time
  with the preparing time (kept beside the row, not written into it), the harmony skills, the 'bu'
  check, the basic attacks and fortress weapons, the chains, the next / previous levels (indexed
  by group instead of the original's all-pairs loop; the same first matches), MOB_AUTOMOB.
  `Game.Skills` is built at start-up ("Skill System is successfully initialized").
- `Objects\PlayerCharacter.EquipParams.cs`: RemoveParamKeeperItemEntry (the white stats under the
  item's key, weapon range and percentages, the harp's MP +50 %, armour percentages and the set
  bonus, shield), ApplyEquipToOwner, RemoveItemParamEntries, GetEquipSetType, the refresh of the
  worn items at the load (RefreshEquipParamEntryForPC), GetWeaponSkillID / FindUsableSkill /
  GetSkillMasteryLevel and SendCharStats (0x303D). `InventoryItem.ParamKey`: the item's key (the
  original uses the CGItem address; see the remarks). ApplyEquipChanges now applies the effects.

Tests: `SkillParamParse`, `SkillTableBuild`, `EquipParams` (the stats of a garment set and a blade,
the set speed, 0x303D, taking off; the multiply-on-0 quirk).

Not there yet: the item abilities (the magic options as parameters: ApplyMagicOptParam, the set
and binding options, the devil spirit's plus bonus), the skill block's item resistances and passive
buffs again (ReapplyItemBuffs), the command actor's ranges. The magic option parameters are a
candidate for the fan-out.

### Phase 4, core slice (a), step 3: HP / MP, 0x3057, regeneration — done

- `Objects\CharacterObject.Vitals.cs`: CGObjChar::SetCurHP / SetCurMP (the CLAMP logs of
  GObjChar.h lines 364 / 369), OffsetHPMP (with the original's at-the-maximum quirk: the last value
  is not kept at the maximum, so a recovery there still counts as a change), Recover (parameters
  143 / 144; OutputChatMsg is a nullsub in every kind and is left out), ConsumeHpMp (never below
  1 HP), SendVitalChange (slot 313: the changed bits; the region gets 0x3057 only for the abnormal
  states or mode 5 at 0 HP; `MonsterVitalMode` is the type-5 monster hook), `VitalFlags`
  (0x10 regeneration, 0x100 abnormal), `AbnormalMask` (0 until the abnormal state slice).
- `Objects\PlayerCharacter.Vitals.cs`: CGObjPC::RegenerateHPMP (vf362), CalcRegen, ClampToMax
  (the GObjPC.cpp CLAMP log), WriteVitalInfo (vf310), SendVitalChange (vf313: every changed bit
  also to the client). The last HP / MP are taken after the load (CGObjChar::PostInitialize).
- `PlayerCharacter.Update`: the 4 s schedule regenerates; the dirty flags are sent and cleared at
  the end (CGObjChar::Update).

Test: `Vitals` (recover, consume, the dead, 0x3057 to the client only, the 4 s regeneration with
flags 0x10, penalty points, RegenHP off, CalcRegen's bounds, the CLAMP log).

Not there yet: the town guard's 2 % damage on penalty points (TakeDamage, slice c; such a player
only does not regenerate for now), the relation notices (NotifyRelations 2, the party member info
of Phase 5), the abnormal state levels in the vital info.

### Phase 4, core slice (b), step 1: NPC / monster objects and their spawn — done

- Refactor: the CGObjMobile / CGObjChar parts every character shares moved from `PlayerCharacter`
  to `CharacterObject`: `Movement` / `Move` / the speeds / parameter 140, UpdateSpeed (0x30D0),
  StopMove (abstract), MoveBy, WritePosition, `WriteCharState` (the CGObj + CGObjMobile +
  CGObjChar state chain) with `WriteBuffs`. The player's spawn data is unchanged (tests).
- `Objects\Npc\NpcObject.cs` (CGObjNPC): the InstanceCOS record, the 6 state bytes, the name /
  interaction / special flags, LoadRefParams, PostInitialize (CGObjMobile's), the 1.6 %
  regeneration, WriteVitalInfo (no MP), the type-5 monster vital mode, the spawn data
  (WriteToStream mode 2), StopMove, Update (movers, 4 s regeneration, vital flush).
- `Objects\Npc\MonsterObject.cs` (CGObjMob): rarity / class / type, rarity scale, the HP percent of
  the class, the scaled speeds, life times (auto monster 60 s, thief / hunter 20 s), the quest
  timers, the MaxContain regeneration (CLAMP line 737), the spawn data extras (special kind,
  rarity, the thief / hunter byte).
- `Objects\Npc\NpcNpcObject.cs` (CGObjNPCNPC): parameters and post initialisation; CGObj's update
  only; vital info one byte 0, no vital change.
- `Ai\SpawnKind.cs`: NestSpawnKind_GetFactor, the level narrowing of CGameWorld::SpawnObject.
- `Game.Npcs.cs`: SpawnMonster (CGameWorldMgr, sub_5F6EB0: RandomOffset, FitPlace, the cell and
  move checks, the unique notice 0x7808 / 0x0C05), SpawnObject (CGameWorld::vf06: the record with
  the factor HP / MP, the object by TypeID, the index, the hive of a nest, EnterWorld reason 1),
  UpdateNpcs (part of sub_413B30: update, removal at life state 3). `GameWorld` has the base
  IsUniqueSpawnMsgControlled / IsNoSpawnOverMaxLevel (false; data driven worlds: Phase 7).

Tests: `SpawnKinds`, `NpcSpawn` (a champion's HP / speeds / spawn data and 0x3015 to a player, the
regeneration, a town NPC, the removal with 0x3016, the auto monster's 60 s, a thief, SpawnMonster).

Not there yet: the tactics (FindForRef / AllocTactics / SetCmdSource: the AI), the skill block of
an NPC (default skills, item resistances), drops (CreateInventory / DropItems), the NPC town
interactions and shops (fan-out), the COS (Phase 6) and siege objects (Phase 7), the world timer
of a class 7 monster, the event handlers, CheckLastPlace / UpdateStates of NPCs (with the AI).
Next: step 2, the hives and nests (CGameAI's BuildWorldHives / CreateHives / StartHives, the
per-layer hive slots, the spawn passes and the 30 s player-count schedule).

### Phase 4, core slice (b), step 2: hives and nests (done)

- `Ai\HiveSlot.cs`: `NestSlot` (AI_NEST_SLOT: SetDelay, IncCount / DecCount, OnSpawnFailed) and
  `HiveSlot` (AI_HIVE_SLOT: the player history, the spawned count, the spawn rate, the spawn nest).
- `Ai\Nest.cs` (AI::CNest): LoadRefs ("Invalid Object Hatching Nest checked!!"), the place, Start
  (NPC nests spawn in layer 0), Spawn (the kept rarities, the party monster chance after a death,
  champion / giant by ChampionGenPercentage and GiantMonster_SpawnRatio with the +8C tactics, the
  angle, the special spawn table by weight), OnLeave, BindSlot / RestartSlot / SetSlotRate,
  GetPCCount ("Nest Region is invalid!!!" once).
- `Ai\Hive.cs` (AI::CAIHive): Init / SetRef (the SpawnSpeed clamp on the shared row) / CreateNest,
  Update (1 s step), SpawnNests, SpawnNestsOverwrite, OnNestLeave, GetSlotValue, OnSchedule and
  UpdateSpawnRate (the GS-1073 zero divisor answer kept).
- `Ai\SpecialSpawnTable.cs` (CManager_D6A9B4): the WINTER_EVENT_2009 snowman, weights, fixed damage,
  +20 value. Initialised in Game.Initialize after the frame time, as the original.
- `Ai\GameAI.cs` (CGameAI, hive part): Initialize (tick, tactics groups, world hives, start), Update
  (the hives in layers 1+, the 30 s schedule on the elapsed time cut to 0.2 s), BuildWorldHives /
  CreateHives / CreateHiveSlots / CreateInstanceHiveSlots, FindNest / FindNestInWorld / FindHive,
  OnSchedule, the tactics groups and FindForRef.
- Wiring: `Game.InitializeAI` from LoadInitialResources ("Failed to initialize Game AI" /
  "Successfully A.I. System Initialized !!!"); OnTimerAI runs `GameAI.Update`; a new layer gets its
  hive slots (`GameWorld.LayerInitializer`, CGameWorldLayer::vf04); SpawnObject looks up the tactics
  (FindForRef, "::SpwanNPCAt() can't find tactics!!") and the nest (FindNest) and the object keeps
  both (`NpcObject.TacticsRef` / `Nest`); a removed NPC releases its nest (CTactics::ReleaseNest).
- Port deviations: the hive slots of a layer are a new array when built (the original resizes a
  pooled layer's vector); slots for instance layers that exist when the AI starts are built then
  (the original builds those of its layer pool); FindForRef without a reference answers null for an
  empty group 0 (the original reads element 0).

Tests: `HivesAndNests` (the hive maps and indexes, the NPC nest in layer 0, the spawn steps and the
1 s gap, the champion nest, leaving and the overwrite restart, the spawn-rate history, the player
count of OnSchedule (a block counts a player twice, as the original), the tactics groups, a new
layer's slots, the special spawn table, the snowman). `NpcSpawn` now passes a tactics and checks
the missing-tactics log.

Not there yet: the tactics object and its update (CTactics, AllocTactics, CanAllocTactics, the
reserved deletes), the AI messages, squads, the AI navigation data and states (the death that sets
a nest's party-monster chance, AIState.cpp), the tactics leaving a nest on a field / dungeon
change. Next: slice (c), Formulae.cpp and the skill pipeline (0x7074).

### Phase 4, core slice (c): steps

The skill engine is ~11K lines of C++ (ZoeZoeRnd.cpp, GCharAutoCommandActor.cpp, sTargetHitResult.cpp,
GSkillObject.cpp, Formulae.cpp), so slice (c) runs in steps:
1. the formulae (Formulae.cpp) — done, below;
2. the auto command actor (GCharAutoCommandActor: the 0x7074 request, the command queue, tracing to
   the target, the answers) and the skill block's request / cast entry (OnRequest, UseSkill,
   PreEngage, the cast start);
3. the hit: the targets (SKILL_AREA), sSkillActorData::HitTargets / ApplyHitResult, the hit result
   data, the damage applied (HP, 0x3057), knock-down basics;
4. death and rewards: life state 2, experience and SP to the attackers (CalcExp / CalcSkillExp),
   level up, a dead monster's removal; the PK kills and the resurrection — done, below.

### Phase 4, core slice (c), step 1: the formulae (done)

- `Skills\Formulae.cs` (CFormulae, `Game.Formulae`): every formula of Formulae.cpp with the
  original float / double steps: attack points and powers, the physical / magical damage (against a
  character, an object with a fixed defence, a fixed damage), the level-reduced value, absorb, the
  random ranges and the value by type, the rates (level advantage, attack rate, level band / grade,
  experience level and bonus rates, strength / intelligence, resistance, attack type), the
  experience (CalcExp, CalcPCExp, CalcSkillExp, the level weight, level values), the cost and SP
  sums, the weapon values. `SkillAttackFlags`, `DamageFlags`, `FormulaDefence`, `FormulaFixedDamage`.
- `Objects\CharacterObject.Combat.cs`: the skill block's active parameter values
  (CGCharSkillBlock::FindParam; set by the buffs / passives of the fan-out), GetRefObjDword250,
  the experience kind factor (vf359), GetInventoryItem, GetJobState / GetMaxLevel (IGObj stubs 0),
  IsGoldPet (false until the COS). `MonsterObject.ExpKindFactor` (CGObjMob::vf359),
  `NpcObject.GetRefObjDword250` (the record's ExpToGive).
- `Objects\PlayerCharacter.Combat.cs`: the level row (m_dw1CB0, GUST_Mob_Exp), ExpRate / SpRate and
  UpdateExpRates (sub_4E30D0, run after InitParams on load as the original);
  `PlayerSkills.GetMaxMasteryLevel`; `ReferenceData.GetLevelData`;
  `RefMagicOptTables.GetDropGoldMin`.
- Deviations: the low-damage chat message goes to a nullsub in the original (nothing sent); the
  party level bonus waits for the parties (Phase 5); a missing parameter block the original
  dereferences reads 0; RandomByLevel at level 0 answers 0 (the original divides by zero).

Tests: `FormulaeStatic` (bands, grades, costs, SP sums), `FormulaeCombat` (local data: rates, exact
physical / magical / object / fixed damage with equal attack points, criticals, the minimum damage,
the level-reduced value with an active value, kind factors, experience and skill experience, level
rates, weights, level values, Exp_M sums).

### Phase 4, core slice (c), step 2a: the cast core and 0x7070 (done)

Step 2 is split: 2a the skill block's requests and casts, 2b the auto command actor and
navigator (0x7074, RefreshRange; the player's IsCasting then adds IsChainRunning).

- Design: the state of each character is its `SkillBlock` (`CharacterObject.SkillBlock`); the
  behaviour is the `SkillEngine` service of the game (`Game.SkillEngine`), which owns the action ID
  pool (g_SkillActionIDPool, `SkillActionIdPool.CreateInitialized`: 50000 IDs, growth 500000) and
  g_bLogDeadSkill. Objects keep no reference to the game.
- `Skills\SkillTargetBlock.cs` (sSkillPreEngageData Read / Write / Init), `Skills\SkillAction.cs`
  (sSkillActor / sSkillActorData, the holders and cast states, the move / flight / hawk blocks; the
  parameter keys from 0x20000000), `Skills\SkillHitResult.cs` (the hit result shapes and writers),
  `Skills\SkillBlock.cs` (the action slots, the list, the ended IDs, the overlap bits, FindBuff).
- `Skills\SkillEngine.cs`: OnRequest / UseSkillOnTarget / PreEngage ('fitp', 'nmf' + 'curl', the
  chain skills, EndBuffsByFlags 2, event 0, the command source's cast delay), Update (the 'skc' end
  of a moving caster, event 2, the ended IDs), UpdateCast, Stop / StopAll, EndBuffsByFlags,
  IsOverlappedBy, RemoveBuff / EndBuff / RemoveSkillParams, GetCastDelay, FindUsableSkill,
  GetBasicAttackSkillID, SendError / SendResult / SendCastStart / SendEndedActions (0xB070 / 0xB071
  / 0xB072).
- `Skills\SkillEngine.Handlers.cs`: SkillActionHandler (the macro and "ActionList empty!" lines with
  Disconnect(4)), kind 0 (CheckSkillPreEngageCondition), kind 1 (the flying attacks), kind 4 (the
  passives), EngageSkill (costs, move, 'pw', the linked / hitm / summon slots, 'onff').
- `Skills\SkillEngine.Checks.cs`: CheckSkillPreEngageCondition_2 (all bits), IsCastStoppedByState,
  CheckQuestSkillArea (monsters), Skill_CheckTargets, Skill_IsValidTarget, CheckPKRelation,
  Skill_CheckWeapon, CanApplyBuff, CheckPartyLink.
- `Objects\Player\CoolTimeBlock.cs` (was `Items\Consumables\ItemCoolTimes.cs`, now also the skill
  cool times: IsSkillReady, StartSkillCoolTime, the common / chain delays); `PlayerCharacter.CoolTimes`.
- `Objects\CharacterObject.Skills.cs`, `PlayerCharacter.Skills.cs`, `PlayerCharacter.Relations.cs`:
  the equipment type IDs and usability, CheckAttackable (the default and the player's rules), the
  relation masks, the teenage shard flag; `SetMotionState` is virtual on the character (slot 343);
  `HasMotionStateChange` (FindJob(1)); `LastAbnormal`; FindUsableSkill lets a riding or 'msch' 1
  transformed player use any skill.
- `Commands\SkillCommands.cs`: 0x7070 (OnSkillRequest, then state byte 13 cleared). The player update
  stops a moving caster (motion 8 / 16: UpdateCast; a cast of activity 2) and runs the skill block in
  UpdateStates (schedule 2).
- Not ported yet (each logs once "Not ported yet: ..."): the targets of an area, the hit, the
  teleport move, the ammunition and OnAttackPC (step 3); the buff kind 3, the parasites and links,
  the parameters / effects of EngageSkill, 'ssou', 'hntp', the Hwan cost, FinishKind4 (the buff
  fan-out); the riding target's COS and COS targets (Phase 6); siege objects and the siege weapon
  authority (Phase 7); the sleep caster of abnormal status 9, the skill objects of 'qest', the avatar
  'reqi' 14. The NPCs' skill block update comes with the monster AI casts.

Tests: `SkillTargetsAndIds` (the block read / write / Init, the ID pool), `SkillChecks` (overlaps,
the action kind), `SkillCastRequest` (local data: 0x3003 / 0x300D / 0x3004, an instant cast's
0xB070 and MP cost, a timed cast's 0xB071 after its casting time, a stopped cast).

### Phase 4, core slice (c), step 2b: the auto command actor and navigator, 0x7074 (done)

- `Skills\AutoCommand.cs` (sAutoCommand: kinds 1 attack / 2 pick up / 3 trace / 4 skill / 5 buff
  cancel, states Init / Approach / Execute / Wait / New, the ranges, the chain skill).
- `Skills\AutoCommandActor.cs` (CGCharAutoCommandActor, `CharacterObject.AutoCommands`): OnRequest
  (op 2 cancel, op 3 stop first, the riding / kind refusals, the 0x37 pre-engage check, the same
  skill or item refused), Push / RunInstant (an instant skill runs at once), Update every 30 ms with
  the handlers (attack, trace, skill with chains and the hawk, buff cancel), CheckTarget, IsInRange,
  the skill ranges ('ru', GET_CBRA / GET_WIRU, parameter 183), Stop / EndFirst, OnMotionChange
  (sitting ends the commands), Reject (OnCmd's 0x7074), the answers 0xB074 {result, count, [error]}.
  Server-made casts and moves go to the player's own command source (`PushCommand`, pumped next).
- `Skills\AutoNavigator.cs` (CGCharAutoNavigator, `CharacterObject.Navigator`): SetTarget (the
  target learns its chaser), Stop, Update every 100 ms (back off when too close, else 0x7021 by
  destination to the minimum range plus 0x704F {3} to run; more than 1000 away or out of the
  world's regions stops).
- `Commands\SkillCommands.cs`: 0x7074 (OnAutoCommandRequest: data left over after the request
  disconnects the player, Disconnect(4), as the original).
- Wiring: the player update runs the actor and the navigator when no database job holds the player
  (`Update(fElapsed, dwNow, Game?)`); `PlayerCharacter.IsCasting` adds IsChainRunning;
  ChangeMotion refuses while casting or 'msch' 1 transformed and tells the actor;
  `StopActions(SkillEngine, byValue)` stops the move, the actor, the navigator and the skill block
  (all callers and `Logout(SkillEngine, bSave)` pass the engine); a weapon equipped or removed
  refreshes the ranges.
- Deviations: RefreshRange marks the ranges and the next actor Update computes them (the equipment
  code has no game); the navigator keeps its target object to clear the chaser without the game.
- Not ported yet: the pick up (the ground items come with the drops), the siege structures and
  the siege worlds' ranges (Phase 7), the ride's 0x70C5 move (Phase 6), the suspect user packet log.

Test: `SkillAutoCommands` (local data: a cancel of nothing, an instant skill through the command
source, a trace queued, approached and walked with 0x7021 / 0x704F, a cancel, StopActions, sitting
ending the commands and the motion filter's refusal, an unknown skill's leftover data
disconnecting).

### Phase 4, core slice (c), step 3a: the hit and the damage (done)

Step 3 is split: 3a the hit of the listed targets and the damage taken, 3b the targets of a skill
area (SKILL_AREA::CollectTargets), the teleport move (CalcMoveDest), the ammunition and OnAttackPC.

- `Skills\SkillEngine.Hit.cs`: HitTargets (the damage kinds, the block / critical / 'ck' rolls,
  'cr', 'tcmd', the shield's own result (ShieldTakesHit), CalcSkillDamage with the second skill,
  'da', 'lfst', 'pdmg' / 'pdm2', 'atca' and the entry percent, the fixed damage monsters of the
  special spawn table, the monster class factor, 'ko' / 'kb' with KnockTarget / SetTargetMove and
  the target's StopActions, the threat with 'tant' / 'tnt2' / 'pwtt' / 'mwtt' / parameter 187, the
  death mark); ApplyHitResult ('dmgt', the shield's wall, a sitting target stands, TakeDamage, the
  target's cast / move / motion, state byte 0x13); CanKnockDown, GetMonsterClassFactor.
- `Skills\SkillRoll.cs` (CZoeZoeRnd, the biased rolls; `SkillBlock.Rnd` / `Roll`),
  `SkillHitResult.cs` (the target hit fields), `SkillData.HasStateEffect` / `PiercesShield`,
  `SkillBlock.BlockReturnBuff`.
- `Objects\CharacterObject.Damage.cs`: TakeDamage (slot 319) / TakeDamageDefault (317) / ApplyDamage
  (OffsetHPMP, the last attacker, the notice 0x3058 of hit kind 2, OnDamageDealt slot 322);
  `NpcObject` adds the damage map, `MonsterObject` the thief / hunter life time,
  `PlayerCharacter.Damage.cs` OnAttacked / OnDamageDealt / SetStateByte0D (the 20 s of combat).
- Not ported yet (each logs once): the death and the kill (step 4); the abnormal states of a hit
  and the statuses a hit ends, the defender's buffs, the damage returns / links / party split,
  the berserk rolls and the Hwan points (the fan-outs); the monsters' AI damage event; siege
  targets and TakeDamageInSiege (Phase 7); COS attackers and owners (Phase 6); the PK partners.

Tests: `SkillRolls` (the bias of a key), `SkillHitDamage` (local data: a monster hit with 0xB070's
hit result, the HP, the last attacker and damage map, the attacker's combat state; a 'kb' knock
back with its place 30 away and motion 16).

### Phase 4, core slice (c), step 3b: the area, the teleport move, the ammunition, the PK partners (done)

- `Skills\SkillEngine.Area.cs`: SKILL_AREA::CollectTargets (the main target, the party kind of
  flags 4 / 5, the player's last skill, 0x3006 for a bad kind) with the collectors of kinds 1
  (around the caster), 2 (around the target), 3 (a line, flag 0x40 to the place), 4 (a line to
  the target), 5 (the party), 6 (a chain, 'eshp'), 7 (a squad); the common cell search with the
  relation rule of the area flags (party 2, members 4, attackable 8, objects 0x10), the range
  tests (AreaDistanceRange, SkillArea_IsInLine) and AddTarget's falloff share;
  `IsAttackableTarget`, `IsPartyMember`.
- `CharacterObject.IsEnemy` / `IsEnemyDefault` (vf356) with the `MonsterObject` override (stone
  buff); `PlayerCharacter.IsHostileTo`.
- `SkillEngine.Handlers.cs`: CalcMoveDest ('tele' / 'tel2' / 'tel3', the range cut, the 'tel3'
  pull back, ResolveMove, the move result; a refused move ends the cast without a message, as
  the original); UseAmmunition (0x3201) and `PlayerCharacter.Ammo.cs` (GetAmmo, GetAmmoCount,
  AutoReloadMagazine, ReloadAmmo through a storage request of operation 0 or DelItem_EXT).
- `PlayerCharacter.Damage.cs`: the PK partner map +0x2030 (`PKPartners`, `SelfDefenceCount`),
  OnAttackPC, RefreshPartner, EraseFromPKPartners, SetPKState (state kind 7); OnAttacked and
  OnDamageDealt make the partners.
- Not ported yet: the parties of kinds 5 / 6 (Phase 5), the AI squads of kind 7 and the AI flag
  0x200 of IsEnemyDefault (AI fan-out), abnormal status 9 (the buff fan-out), the monster filter
  of the modified characters, the mercenaries (Phase 6), the 1 s countdown of the partners and
  the end of PK state 1 (step 4), SetPKState's COS owner state and timed jobs.

Tests: `SkillAreaTargets` (local data: an area around the caster takes the two near monsters and
not the far one, a count of 2, a 'tel2' move 40 away and one cut to 100), `SkillPKPartners`
(flag 0, the partner and PK state 1 with 0x30BF, self-defence, hostility, OnDamageDealt),
`SkillAmmunition` (the count, the reload of the next stack from slot 13 into slot 7).

### Phase 4, core slice (c), step 4: death, experience, PK kills, resurrection (done)

- 4a, death: `CharacterObject.Death.cs` (LifeStateTime, SetLifeState, the decay of DecayTime,
  OnDecayed, Die with the unique's event noted, DieDefault, OnDeath); TakeDamageDefault dies after
  a killing hit. `PlayerCharacter.Death.cs`: DieDefault (death point, ResetOnDie, commands and
  skills stopped, trade states left, backup, death notice 0x3011), OnDecayed (disconnect 4).
  NPCs and players decay in their updates.
- 4b, experience: `NpcObject.Death.cs` (OnDeath, DistributeExp by ascending game ID — the
  original's pointer-keyed order is the heap's —, GiveExpToPC with the party support monster's
  reached rate). `PlayerCharacter.Experience.cs`: GainKillExp (bonus, premium, ratio, event
  bonuses), OffsetExpPoint (drop rate, the cap of level 110, level up / one level down, skill
  points every 400, ratio log 0x17, 0x3056), SetLevel (log 0x16, stat points and InvestStatPoints,
  auto invest off above 19, heal and 0x3054, the level factor 1.02^(level-1) of 0x36 / 0x37,
  equipment parameters, stats), OffsetSkillPoint, InvestStatPoints, SetAutoInvest (0xB402).
- 4c, PK and resurrection: `PlayerCharacter.Murder.cs` (OnKill: murder count, 1200 points per two
  murders, daily murders, log 0x13 with LogBuilder.LogCharVersus; OnKillNPC by level grade;
  GainPCKillExp; GetAbnormalPvPValue; OffsetPKPenaltyPoint 0x30CD, OffsetTotalPK / ClearPK 0x30D3,
  OffsetDailyPK 0x30CE; the 1 s countdown of the partners, the end of PK state 1 and the combat
  seconds in OnTick1s). `PlayerCharacter.Death.cs`: OnDeath, ApplyDeathPenalty, Trijob / PK /
  siege death penalties, ApplyExpPenalty, GetDeathDropChance. `PlayerCharacter.Revive.cs`:
  ReturnToTown (mode 1 revives with body mode 2 for 6 s / 11 s; else the return point through a
  server move), GetReturnPoint (appointed gate), ResurrectWithRecovery, the player's SetBodyMode
  with its timed change (AJ_STATE_SLOT198). `Commands\DeathCommands.cs`: the resurrection
  request (slot 0x053: the client's 0x3053) with log 21 {2, 0}. OnDamageDealt / ApplyDamage take
  the game.
- Not ported yet: the drops (DropItems) and death event 30, the death item drop of a player, the
  party shares (Phase 5), the trade job experience and kills (Phase 6), the gold pet shares, the
  guild war kill and guild level parts (Phase 5), the siege / flag / arena PvP values and the
  siege resurrection wait (Phase 7), the murder penalty timed job, ReleaseRelations, the Hwan
  level bonuses of body mode 1, the abnormal states' clear on death / return, the default quests
  of new levels and the level up event (Phase 8), EngagePassiveSkills after a revive.

Tests: `ExperienceLevelUp` (a level and a half, skill points, stat points, 0x3054, 0x3056 with
and without the stat point WORD, a level down, auto invest 0xB402), `DeathAndKillExperience`
(a monster's kill gives the experience of the damage map, the decay, a player's death with
0x3011 and the dead state), `PlayerKillAndResurrection` (a murder: 0x30D3 / 0x30CD / 0x30CE, the
killer's experience, the victim's PvP value 3 and 0.4 % loss, resurrection refused above level
10, then 40 % HP and body mode 2 for 6 s, a murderer's monster kill lowering the point),
`PKPartnerCountdown` (19 s end PK state 1, 20 s drop the partner and the combat state).

### Phase 4 fan-out: AI, buffs / abnormal states, NPC interactions, drops (done)

Four subagents, each in its own worktree on top of step 4, merged by a 3-way merge. After the
merge the solution builds with 0 warnings and every test passes (17 new tests).

- AI (`Ai\Tactics`, `Ai\GameAI.Tactics.cs`, `Game.Ai.cs`, `NpcObject.Ai.cs`). Ported: AITactics,
  AITactics_ExtRoutine, the 16 AIState classes plus the SHYTAN spawn state, AISkill, CSquad /
  CSquadManager, AITimeManager, AIMsg, and the AI parts of GObjMob / GObjNPC / GObjChar.
  AttachTactics runs at spawn. Game.UpdateNpcs pumps each NPC's commands first
  (PumpNpcCommands; an unhandled one leaves). The NPC handlers are 0xB021 / 0xB024 / 0x30BF /
  0x3091. Event 2 (the damage event) is ported, and so is IsEnemyDefault flag 0x200 (tactics Dw90).
  - Not ported: the party aggro link (Phase 5); trader / thief carts, COS / pet / mercenary
    slots 18..20 and handlers 2..4 (Phase 6); siege handlers 5..7 (Phase 7); MoveInDungeon /
    AINavDataManager; the summon AI skills; the PICKITEM state; ShareDamageWithLink; the tactics
    pool (AITacticsCount / AITacticsReserve); the NPC handlers 0x7025 / 0x7034 / 0x7074.
  - Deviations: one tactics per object, no pool. Start keeps the pursuit range per tactics and
    does not write the shared RefTactics Dw7C. The 0x7022 warp carries {region, x, y, z}. NPCs
    are pumped after the players. LearnDefaultSkills runs in the spawn.
- Buffs and abnormal states (`Objects\Abnormal`, `SkillEngine.States / Buffs / BuffParams`,
  `SkillBlock.Buffs`, `SkillStatusResist`, `SkillParamStatus`). Ported:
  CGCharAbnormalStatusMgr (all of it, handlers 0..24, 0x30D2); the hit's abnormal states (burn /
  resist / level tables, status 24's end damage 0xB0BC); SKILL_STATUS_RESIST; kind 3 buffs
  (0xB0BD, 0xB072, hawk 0x30D1); kind 4 passives (EngagePassiveSkills at activation, at revive and
  on equipment changes via ReapplyItemBuffs); ApplyCharParams / ApplyEffects / AddParamStatus.
  TakeDamage carries the hit's AbnormalStatus. OnKill takes its PvP value. Death sets
  ClearPending; ReturnToTown clears all.
  - Not ported: links (lnks, 0xB0BE); parasites efr2 / efr3; the stone buff damage return;
    hitm taunt; pola / msch / mcap / resu; the defender answers of ApplyDefenderBuffs (dmgr, bldr,
    lkdr, abnb, returned hits); the OnHeal squad event; the player item resistances; GSkillObject
    traps; TJ_SkillKeeper / TJ_CharParamKeeper / TJ_CoolTimeKeeper and the saved cooldowns; cure
    potions (CureStatus is ready); siege / vehicle checks; the passive engage after LearnSkill.
- NPC interactions (`Commands\NpcCommands*.cs`, `StorageCommands.Chest / Shop`,
  `Objects\Relations`, `PlayerCharacter.Chest / Npc`, `ChestLoadJob`, `ShopGroup.Npc`).
  - Ported:
    - the 0x7045 select, with relation 0 observing (a selected NPC's 0x3057);
    - 0x7046 talk and 0x704B close, with TerminateMenuReq;
    - CGObjNPCNPC::Initialize with InitShop;
    - the 0x703C chest load (AQ job, 0x3047 / 0x3049 / 0x3048);
    - storage ops 1 / 2 / 3 / 0x0B / 0x0C (constants renamed: 0x0B withdraw and 0x0C deposit
      gold, as in the C++);
    - buying, ops 8 / 0x2B / 0x13;
    - the 0x7059 designate.
  - Not ported:
    - selling, ops 9 / 0x14;
    - buy back 0x7168 / op 0x22;
    - the gacha 0x7118 / 0x7119;
    - repair 0x703E / 0x703F;
    - teleports 0x705A / 0x751D and teleport job targets 4..6;
    - the guild chest ops 0x1D..0x21 (Phase 5) and the avatar ops 35 / 36;
    - the quest events of talk / close / chest (Phase 8).
- Drops and pick up (`Items\Ground\GroundItem.cs`, `Game.Items.cs`, `Items\Drops`,
  `*.Drops.cs`, `StorageCommands.Drops.cs`, `LogBuilder.Drops.cs`). Ported:
  - CGItem;
  - CGame AddItem / RemoveItem / UpdateItems (in the slow pass);
  - CRefDropData::GenerateMonsterDrops with every helper;
  - the monster's CreateInventory, CanDropItem and DropItems, including the unique killed
    notice 0x7808;
  - the pick up (op 6) and the auto pick up (HandlePickup);
  - the drop of an item (ops 7 / 0x17) and of gold (op 0x0A);
  - the player's death item drop;
  - item logs 30 / 31 / 34 / 114.
  - Not ported: the party's shared pick up (Phase 5); pet pick up and cart drops 0x11 / 0x12
    (Phase 6); quest item events 9 / 15 and the death event 30 (Phase 8); QB_IsBlocked;
    SetJobState after a dropped job suit.
  - Deviation: a ground item gets a new game ID when dropped. GroundItem.Release keeps the dropper
    for the pick up log.
- Merge fixes:
  - One 0.3 s NPC schedule in NpcObject.Update now calls SkillEngine.UpdateStates (the skill
    block, then the abnormal states). This replaces NpcObject.States.cs, which would have updated
    twice.
  - IsEnemyDefault keeps both the AI's flag 0x200 and the status 9 caster check.
  - The NPC tests ignore the "SkillSystem_Initialize: pAutoMob" assert, because the test reference
    data has no MOB_AUTOMOB row (as in the AI tests).
- Fixed from Phase 2: PlayerCharacter.CanChangeRegion (the base default is false; the player
  answers true, and the cart check of CGObjPC::CanChangeRegion is noted for Phase 6).
- To look at later:
  - the C# PlaceReason names 5 / 6 are swapped against their C++ use (the values are right);
  - the stall's FindStallTarget uses range 320 for every kind, where FindTarget ranges differ by
    kind.
- C++ oddities kept (documented in the XML docs):
  - InitItemOptions drops about 70 % of non-rare equipment draws.
  - Dropped gold never gets a pick owner.
  - An untradable item dropped by a player keeps pick owner -1 until it decays.
  - PickItem's unsigned MaxContain 0 check.
  - TerminateMenuReq clears talking only from state 5.
  - ReapplyItemBuffs removes 'real' with level and value swapped.
  - A kind 3 skill with no cast time engages one tick late.
  - SHYTAN's state answers ID 0.
  - Event 2 can make aggro negative.
  - GetDirectionSlot keeps the GS-1050 fix.

Audit (2026-12-26): about 1,050 C++ functions of Phases 1 .. 4 are not cited; the known
leftovers are listed above and in the audit report. The user chose to continue with Phase 5 and
run the audit again when the porting is finished.

## Phase 5: social

### Phase 5 plan: the party core first, then the fan-out

Parties, guilds, the training camp (academy) and the messenger live in the shard manager. The
game server keeps a local copy of each party and guild, sends jobs to the shard manager and
applies its notices. The C++ is about 14K lines: Party.cpp 2.5K, Guild.cpp 4.7K,
GuildMgrCommon / Vote / AssociationReputationMgr 1.2K, TrainingCamp.cpp 2.6K, MessengerMgr /
Messenger / WhisperManager / AsyncQuery_WhisperBlockingJob 1.4K, the trs_sm_* jobs of
Transaction.cpp 0.7K, and their request handlers in GObjPC_MsgHandler.cpp.

Core (Claude):
- (a) The shard jobs: `WaitResponse` takes the party query types 2 / 3 and becomes the base of
  the shard jobs (trs_sm_partyjob 0x7866 / 0xB866). The relay job results (0xB866, 0xB8F7,
  0xBB06, 0xBC14, 0xBC80: DWORD job ID, then COverlappedJobMgr::OnJobResult) reach the
  transaction manager. This is the base the fan-out builds on.
- (b) The party (`Social\Parties`): CParty, sPartyMember, CPartyManager. Its pieces:
  - the shard notices 0x3864;
  - the requests 0x7060 .. 0x7063 (create, leave, invite, kick);
  - party matching 0x7069 .. 0x706F;
  - the login rejoin and the logout leave;
  - the party chat;
  - the member info updates (NotifyRelations);
  - the shares: kill experience (DistributeExp / ShareKillExp and the GiveExpToPC rate), gold
    (ShareGold), the pick up of a member's item, and the picked item notice 0x3068.

Fan-out after the core (subagents, confirmed with the user):
- guild and alliance (Guild.cpp, GuildMgrCommon, trs_sm_guildjob, 0x38F5, the requests 0x70F0
  .. 0x7114, 0x7250 .. 0x725A, 0x70FF, 0x7501, the guild chest ops 0x1D .. 0x21, the guild and
  alliance chat, the guild name of the party member info, vote 0x3908);
- the training camp (TrainingCamp.cpp, trs_sm_trainingcampjob, 0x3C80, 0x7C85, the requests
  0x7470 .. 0x7483, wait response type 9) and the party call (0x7519 / 0x751A, CCallUserMgr,
  0x3833);
- the messenger and the whisper block (MessengerMgr, WhisperManager, trs_sm_messengerjob,
  AsyncQuery_WhisperBlockingJob, 0x3B07, the requests 0x7302 .. 0x730D).
### Phase 5, core (a) + (b): the shard jobs and the party (`Social\Parties`, `Trade\Transaction.cs`) — done

The shard jobs: `WaitResponse` takes its query types through `IWaitResponseQuery`
(`TransactionManager.RegisterQuery`); types 1 (trade), 2 and 3 (party invitations) are
registered. `PartyJob` (trs_sm_partyjob, 0x7866 / 0xB866) has the kinds 0, 2 and 10 .. 13. The
relay job results 0xB866 / 0xB8F7 / 0xBB06 / 0xBC14 / 0xBC80 reach `Transactions.OnJobResult`.

The party: `Party` (+ `Party.Shares.cs`), `PartyMember`, `PartyManager` (+ `.Matching.cs`),
`PartyJob`, `PlayerParty`, `PlayerCharacter.Party.cs`, `Commands\PartyCommands.cs` (0x7060 ..
0x7063, 0x7069 .. 0x706F), `Game.Parties.cs`. Wired into the rest:
- the login rejoin (`EnterWorld`, modes Move / MoveDirect) and the logout leave
  (`DisconnectPlayer`, mode 2 * (reason != 4) + 1);
- the party chat (0x3864 {7} to the shard manager);
- the member info (`NotifyRelations`);
- the kill experience (`NpcObject.DistributeExp` / `Party.ShareKillExp`, the GiveExpToPC party
  rate, the level-gap bonus in `Formulae.GetExpBonusRate`, state byte 0x0D in `OffsetExpPoint`);
- the gold (`ShareGold`), the pick-up rule and rotation (`CanPickItem`, `SelectPickReceiver`,
  the full receiver 0x18DA), the picked item notice 0x3068;
- the attack rules (`CanDamageByAbnormal`, `CheckAttackableDefault` 0x3022, plus
  `IsSelfDefenceTotal1` 0x3009);
- the hidden-target rules (`FindTarget`, `FindStallTarget`);
- the party area / chain targets (`SkillEngine.CollectParty` / `CollectChain`);
- the monster aggro link (`AiTactics.Act_547570`);
- the berserk bonus (`TickPartyBerserk`).

`CharacterObject.OnDeath` takes `ref uint dwResult`, as the original does: ShareKillExp writes
the member count there.

Deviations:
- `DistributeExp` sorts its shares: players by game ID, then parties by ID. The original walks a
  hash map, so its order is not fixed.
- `PlayerCharacter.LetsThrough` (CGCharSkillBlock::IsIncompatibleWith) returns "no hide buff":
  the detection actions are not ported.
- `PlayerSkills.GetTopMasteries` uses a stable sort by level, highest first.

Not there yet (logged once):
- the link buffs (CheckPartyLink, ShareDamageWithLink);
- the party events of the quests (RaisePartyEvent, the quest shares: Phase 8);
- the instance-world dungeon keys and CGameWorldMgr::Sub5F7400, GiveHwanPoints, the instance
  world request party list, the arena team check 0x2C28 (Phase 7);
- ShareTradeProfit / ShareTradeExp / ShareTrijobExp (Phase 6);
- the training camp's OnMemberMoved (fan-out);
- the guild name of the member info (fan-out);
- in `CheckAttackableDefault`, CheckTraderAgainstHunter (Phase 6) and IsHostileGuild (fan-out);
- the ReleaseRelations note in Murder.cs.

Tests: `GameServerTests.Party.cs` covers:
- the level refusal;
- the invitation 0x3080 and its refusal;
- the create job 0x7866 and its answer 0xB866 (0xB060 / 0xB067, 0x3065, the states);
- the party chat both ways;
- the gold share;
- the leave and its notice;
- the dismiss;
- the logout leave.

The command-table test now uses 0x70F0 as its pending opcode.
### Phase 5 fan-out: guild / alliance / vote, training camp / party call, messenger / whisper block — done

Three subagents worked in parallel worktrees at ec5db00. The three results were 3-way merged into
the main tree. The overlapping edits were resolved by hand, in the C++ order:
- the guild manager loads before the training camp manager (Game.cpp:3498);
- in SetLevel, the guild member level comes before the camp level change.

The "social, Phase 5" pending list is now empty. 0x725A (OnReleaseMercenariesReq, the COS
manager) moved to the Phase 6 list.

- **Guild** (`Social\Guilds`, `Social\Votes`, `Objects\PlayerCharacter.Guild.cs`,
  `Commands\GuildCommands.cs`, `Game.Guilds.cs`):
  - the requests 0x70F0 .. 0x70FD, 0x70FF, 0x7103 .. 0x7114, 0x7250 .. 0x7259 and 0x7501;
  - the notices 0x38F5 and 0x3908, the job trs_sm_guildjob (0xB8F7) and the wait-response
    types 5 / 6 / 10;
  - the guild and alliance chats, and the guild state in the spawn data;
  - the hostile guilds in the relation and attack rules;
  - the war kill and its versus log, the skill points gathered for the guild;
  - the GP item use, the guild level service condition and the siege weapon authority.
  `WaitResponse` carries a `GuildJob`.
- **Training camp and party call** (`Social\TrainingCamps`, `Social\CallUser`,
  `Objects\PlayerCharacter.TrainingCamp.cs`, `Commands\TrainingCampCommands.cs`,
  `Commands\CallUserCommands.cs`, `Game.TrainingCamps.cs`):
  - the requests 0x7470 .. 0x7478, 0x747A .. 0x747F, 0x7483, 0x7519 and 0x751A;
  - the notices 0x3C80, 0x7C85 and 0x3833, the job 0xBC80 and the wait-response type 9;
  - the camp chat, the login buffs (activation stops when the save-up buff has no record, as
    the C++ does at GObjPC.cpp:2865), the leave on logout and the honor points in the mall;
  - the char log kinds 103 / 104 / 106 / 107, and the teleport to a point with a layer
    (`TeleportMove.LayerID`).
- **Messenger and whisper block** (`Social\Messenger`, `Commands\MessengerCommands.cs`,
  `Game.Messenger.cs`, `Objects\PlayerCharacter.Messenger.cs`):
  - the requests 0x7302 .. 0x730D, the notice 0x3B07 and the job 0x7B06 / 0xBB06;
  - the memo load, the whisper block DB job (type 25) and the whisper check through the block
    list;
  - the logout at the end of disconnect, also for a player not in the world (GObjPC.cpp:2600);
  - the guild mail 0x730C, which uses the player's guild level and member list.

Deviations (each documented in the code's XML docs): a few null-safety checks where the C++
would crash; Logout clears `player.Messenger`; the camp and guild job unlocks use the
async-query state byte as the lock; `TrainingCampManager.Reload` logs Fatal instead of
calling exit(0).

Not there yet (logged once), for the re-audit:
- guild storage 0x7252 past its checks and the storage operations 0x1D .. 0x21;
- the master election (AQ_GuildQuery, 0x7105 answers 2);
- the crest jobs;
- guild points as a mall currency (mask 8 still 0x18C4);
- UseGuildItem;
- the association reputation and the guild-war state timer (Phase 7);
- the siege parts (Phase 7);
- the timed-job penalties of the guild and the camp, and the honor buff skill;
- the 60 s player tick (CGObjPC::OnTick60s: the camp buff notify and save);
- the guild name in the camp ranking board, and the cart check of the 0x3833 teleport (Phase 6);
- the whispers relayed by the shard manager (OnShardMsg_7025_Chat type 2, Phase 3 relays).

Also for the re-audit:
- check the order of EnterGuild in ActivatePlayer and of LeaveGuild in DisconnectPlayer against
  the C++;
- `FormulaeCombat` failed once in six runs: a monster's random drops can make its spawn fail
  and return null.

Tests: GameServerTests.Guild.cs, GameServerTests.TrainingCamp.cs, GameServerTests.Messenger.cs.
The command-table test now uses 0x70C5 (Phase 6). Solution: 0 errors, 0 warnings; all tests
pass.

## Phase 6: COS, pets, trade / thief / hunter jobs, timed jobs

### Phase 6 plan: the timed jobs and the COS core first, then the fan-out

The C++ is about 10.7K lines: GObjPC_COSManager 1.6K, GObjCOS_Pet 1.4K, TradeMgr 1.1K, TrijobMgr
1.0K, GObjCOS 0.8K, GItemCOSSummoner 0.5K, AsyncQuery_Trijob 0.4K, GObjCOS_Mercenary 0.3K, the
timed job framework about 1K and the TJ_* keepers about 2.3K.

Core (Claude):
- (a) The timed job framework: CTimedJob, CTimedJobManager(ForPC), AQ_TimedJob, the keeper
  factory, and the player's load, start, 1 s tick, PK state and save (part 0x100).
- (b) The COS core: CGObjCOS and the cart, CGObjPC_COSManager (summon, despawn, follow, ride,
  rename, the owner's commands 0x70C5), AQ_COSManipulator, CGItemCOSSummoner, and the COS call
  sites the earlier phases left (attackers / owners, cart checks, ride moves).

Fan-out after the core (subagents, confirmed with the user):
- the pets: CGObjCOS_Pet (gold / silk / summoned), the pet inventory, AQ_TimedJobForPet,
  CTimedJobManagerForPet and the pet keepers, BuffCharacterStatusForPet;
- the trade / thief / hunter jobs: TradeMgr, TrijobMgr, AsyncQuery_Trijob,
  TJ_SpecialTradeKeeper, the cart, the trade profit / experience shares, 0x70E1 .. 0x70E6;
- the mercenaries (ReleaseMercenaries 0x725A) and the TJ keepers (penalty, premium, skill, char
  param, cool time, composite, enter world group, open market ticket, none skill exp), with the
  penalty AddJob call sites (guild, camp, murder PK penalty 172800 s).

### Phase 6, core (a): the timed job framework (`Objects\TimedJobs`, `Game.TimedJobs.cs`) — done

- CTimedJob, CTimedJobManager and CTimedJobManagerForPC, AQ_TimedJob (query type 10).
- The keepers are made by `Game.TimedJobKeepers` (an instance, no static table). A category
  without a keeper yet keeps its record as it is and logs "Not ported yet" once.
- The player: load (Init), start in ActivatePlayer before the trijob state (GObjPC.cpp:2911),
  the 1 s tick (vf415 order), SetPKState, the save part 0x100, and Release. A failed insert logs
  "AQ Failed! Log out!! [AQType: 10]" and disconnects the player (4).
- The records come from the _TIMEDJOB table of the shard DB (TABLE_TIMEDJOB), as the C++
  does.

Deviation: the manager keeps its jobs in insertion order (the C++ std::set orders them by
address).

Test: GameServerTests.TimedJobs.cs.

### Phase 6, core (b): the COS core (`Objects\Cos`, `PlayerCharacter.Cos.cs`) — done

- CGObjCOS (CosObject): DieDefault -> ReleaseFromOwner(101, last attacker, ref ID, kind 1) and
  ClearCOSRecordID, Despawn -> Die, DropAllItems, CanSell (IsCOS and RefObjFlags bit 1).
- CGObjPC_COSManager (CosManager): Initialize / Release / RemoveAll, SpawnLoaded, summon, store
  (COS_STORE_DISTANCE 100), rename (COS_NAME_MAX 12), pet option, release, mount / dismount,
  StopRide, ride speed, owner state (PK 2, level cart refresh), the save queries, the record
  groups (State 6, CharName 7, HGP 9, PetOption 10), the mercenary / monster lists.
- AQ_COSManipulator (CosJob, query type 5): add new, delete, load, change state, update, HGP,
  rent time, naming. A failed query logs "AQ Failed! Log out!! [AQType: 5]" and disconnects (4).
- CGItemCOSSummoner use (ItemUse.Cos.cs) and the owner commands 0x70C5 / C6 / C7 / CB, 0x7116,
  0x7117, 0x7420 (CosCommands.cs).
- Call sites closed: the rider's moves / speed / stop, the cart region check (0x300C 0x0C01), the
  call-user teleport refusal with a cart, the tactics RiderOf, the player's WriteState ride ID,
  disconnect RemoveAll, enter-world SpawnLoaded.

Deviations:
- C# items have no game IDs: the COS entries and jobs keep the summoner item itself.
- The manager gets its owner when it is made (it is a member of the player).
- The vehicle / mercenary ADD_NEW answer passes no item (the original reads the item pointer as a
  game ID there).
- RefreshCartInventory writes an empty range, as the original does.

Left for the fan-out (each logs "Not ported yet" once where it is reached):
- SetJobState -> SendOwnerState(1) and SendTraderState 0x30E8 -> SendOwnerState(4): the job
  state setters belong to the trade jobs (no C# setter yet).
- The GM body-mode special command -> SetBodyModeAll (the GM special commands are not ported).
- The trader cart summon, the rent span, the summoner query block 0x10000, the mercenary
  penalty, the monster capsule, 0x70E1 .. 0x70E6 and 0x725A.
- A spawn test needs tactics 1001 in the test reference data.

Test: GameServerTests.Cos.cs.

### Phase 6 fan-out: pets, trade / thief / hunter jobs, mercenaries and the timed job keepers (done)

Three subagents, each in its own worktree on top of the Phase 6 core (local base commit 0c2bdbf),
merged by a 3-way merge. After the merge the solution builds with 0 warnings and every test
passes (new: Trijob, Pets, Mercenary, TimedJobKeepers).

- Pets (`Objects\Cos\PetObject*.cs`, `GoldPetObject`, `SilkPetObject`, `CosManager.Pets.cs`,
  `TimedJobManagerForPet`, `PetCompositeItemKeeper.cs`, `ItemUse.Pets.cs`,
  `PlayerCharacter.Pets.cs`). Ported: CGObjCOS_Pet (init, spawn data, save with the timed job
  part, the 1 s tick), the gold pet (hunger, HGP penalty, experience, level up / mutate, the
  kill and gold shares), the silk pet (28-slot inventory, rent end), the pet pick up (AI state,
  NPC command 0x034, storage op 0x11 / 0x1C, the party rotation), storage op 0x10, the COS owner
  in StorageUpdateJob / StorageSlotJob, the HGP potion, the silk pet's owner buffs, the pet
  timed jobs (CTimedJobManagerForPet, AQ_TimedJobForPet, CTJ_SkillKeeperForPet,
  CTJ_CompositeItemKeeperForPet, CBuffCharacterStatusForPet).
  - Not ported: pet HP / MP / cure potions and the revival item; ExtendPetRentTime; storage ops
    0x1A / 0x1B (ItemExchangeJob refuses trade contexts 3 / 4) and 0x12 / 0x13 / 0x14 for pets;
    quest event 9 of a pick (Phase 8); AI slot 18 pet actions, OnCSNM16 and the
    AutoCommandActor silk pet pick up.
  - Deviations: the pet's death passes its game ID (C++: this); no 6 s AJStateChanger after the
    gold pet's SetBodyMode(2); BackupByOwner posts brutal queries; the pick up state stops when
    its item is gone; a 0x1C pick that merges a stack goes through the slot updater (the C++
    AQ_SlotUpdater has no 0x1C case and may fail there: check in the re-audit).
- Trade / thief / hunter jobs (`TradeJobs\*`, `Game.Trijob.cs`, `Commands\TrijobCommands.cs`,
  `PlayerCharacter.Trijob.cs`, `PlayerCharacter.JobSuit.cs`, `Party.Trijob.cs`,
  `SpecialTradeKeeper.cs`). Ported: PC_TRIJOB_BLOCK, AQ_Trijob kinds 0..7 (type 13 failure
  disconnects), 0x70E1 .. 0x70E6, OffsetTrijobExp 0x30E6, SetJobState -> SendOwnerState(1),
  SendTraderState 0x30E8 -> SendOwnerState(4), UpdateTraderState, the trade scale and raiders,
  CGame::AddCaravan with the caravan update, the trader cart in AddCos, CTJ_SpecialTradeKeeper,
  the specialty pick up, the job kills / death penalty, CParty::ShareTrijobExp, the job suit
  checks / change 0x3041 / state 0x13 / the +2178 counter.
  - Not ported: the NPC talk end event 10 and the trader registration of an NPC with quotations;
    the quests that keep a trade job (Phase 8); the trader against hunter attack rule; the move to
    the nearest structure after a job suit change; cart storage ops 0x11 (cart part) / 0x12 /
    0x13 and the shop sale 9 / 0x14; the free battle team of job type 14 (Phase 7).
  - Deviations: AQ_Trijob kinds 0 / 5 run on connection 0 (C++: 1); TradeScale.MonFactor starts
    at 306; the job suit change sets the job state at once (InitJobState).
  - TradeScale.Load asserts when the config has no TRADESCALE / TRADE_MON_FACTOR rows, as the
    original.
- Mercenaries and the keepers (`Objects\Cos\SummonedCosObjects.cs`,
  `Ai\Tactics\AiTactics.Summoned.cs`, `Objects\TimedJobs\Keepers\*`,
  `Commands\TimedJobCommands.cs`). Ported: CGObjCOS_Summoned, the mercenary (guild bonus, 30 s
  rent end, death logs), the captured / follower / assaulter COS, 0x725A / 0x715F / 0x7160 /
  0x74BF, the mercenary summon penalty, the summon item's rent span, the keepers of categories
  0, 2, 3, 4, 5, 6, 9, 10, 11, 12 with the composite works, the saved cool times (0x3077), the
  skill keeper trigger, and the AddJob sites: the PK penalty, the guild kick / leave, the
  training camp penalties, the premium / char param / open market ticket items.
  - Not ported: the owner events 25 / 0x19 of a summoned death (Phase 8); mercenary AI actions
    13 / 10; siege handler 5 and the siege slots (Phase 7); the Hwan item and UseResurrection of
    a used item limit; skill items 1..3 and data streams 14 / 15 of UseMiscItem.
  - Deviations: the guild bonus key is the game ID; the 30 s mercenary schedule is an elapsed
    counter; DieAndNotifyOwner calls the character's DieDefault directly; 0x74BF passes the value
    only to a PremiumKeeper; cool times of 5 minutes or more start nothing without a game.
- Merge fixes:
  - PlayerCharacter.CollectSaveQueries now always collects the COS part
    (CGObjPC_COSManager::BackupDB with the mask as a byte), as CGObjPC::BackupDB does.
  - The pet composite keeper and buff derive from the player's CompositeItemKeeper /
    BuffCharacterStatus (the C++ hierarchy) instead of a second copy; category 0 of a pet is the
    new PetSkillKeeper (CTJ_SkillKeeperForPet).
  - SpawnCos: the pet kinds first (PetObject.Create), then the TID4 switch (cart, mercenary,
    captured, follower, assaulter).
- Still open for Phase 6 (the re-audit closes them): the GM body-mode command ->
  SetBodyModeAll (with the GM special commands); a COS spawn test (needs tactics 1001 in the
  test reference data).

Next: Phase 7.

## Phase 7: world features

### Phase 7 plan: the world classes and controllers first, then the fan-out

The C++ is about 35K lines: SiegeFortressCommon 5.0K, SiegeFortressMgr 3.4K, GameWorld_Siege
1.7K and the siege objects / AQ 1.5K; TriggeredActor 2.9K, GameTriggerAction / Condition / Event
2.8K, EventArg 1.7K; BattleArenaInfo* 3.1K; GameWorld 1.9K, WorldLayerObjContainer 1.0K,
DataDrivenGameWorld 1.0K, GameWorldContextEX 0.6K; the temple gates (GameSJ_*) 1.9K; the
event daemon and the server event middleman 2.6K.

Core (Claude):
- (a) The world classes and the world context controllers: CGameWorld's slots as a class
  hierarchy (default, data driven, instance, siege and flag bases), CWorldContextController
  with the forwarding slots and CDataDrivenWCC_NormalizeA, the object -> world -> controller
  path, and the earlier phases' call sites through the controller (IsEnemy, CheckAttackable,
  CanEnterJobMode, IsFreeForJobMode, Die, TakeDamage, the 1 s tick slot, the select).
- (b) The player's world context (GameWorldContextEX: the instance data, the return point, the
  save part 0x200), the layers and their object containers, the data driven worlds and the
  public instances, and the entry into an instance world (CreateEntry, GetEntryKind, the relay
  entry).

Fan-out after the core (subagents, confirmed with the user):
- the fortress siege: SiegeFortressCommon, SiegeFortressMgr, SiegeFortress, GameWorld_Siege,
  the siege structures and objects, AsyncQuery_Siege, the siege controller;
- the battle arena and capture the flag (BattleArenaInfo*, the arena and flag controllers,
  AIState_BATTLE) and the temples (GameSJ_* gates);
- the triggers and the server events: TriggeredActor, GameTrigger*, EventArg, the world entrance
  trigger, the event daemon, the event handlers, ServerEvent_Middleman.

The training camp was ported in Phase 5.

### Phase 7, core (a): the world context controllers (`World\Controllers`) — done

- CWorldContextController with the forwarding slots (Forward*), CDefaultWorldContextController (1),
  CInstanceWorldContextController (2), CDataDrivenWorldContextController and
  CDataDrivenWCC_NormalizeA (7, the NOTEXIST_PARTY_RESTRICTION_* flags; a failed Init logs "It has
  been failed to initialize World Context Controller (World : %s)").
- The siege (3), flag (4) and arena (5) controllers: the job mode refusal 0x18A2 is ported; their
  other own slots log "Not ported yet" once and keep the default rule (the fan-out fills them).
- The manager gives each world its controller (sub_5F5B60); EnterWorld logs "CGObj::EnterWorld
  Failed!!! at GetWorldContextController()" without one. A character reaches the controller of
  its world (CharacterObject.Controller).
- Routed through the controller: IsEnemy (3), CheckAttackable (5), CanEnterJobMode /
  CheckTrijobEquip (6), IsFreeForJobMode (7), the lawful target rule CallController8 (8),
  Despawn (9), TakeDamage (10), the 1 s tick (11), the select 0x7045 (13). The defaults keep
  the old bodies (CanEnterJobModeDefault, IsFreeForJobModeDefault, IsLawfulTargetDefault,
  Tick1sDefault, TakeDamageDefault).
- GameWorld is no longer sealed: its kind slots are virtual and GameWorldManager.CreateWorld is
  where a feature's world class goes.
- Deviations: a character outside any world uses a forwarding controller (the original
  asserts). Slot 4 (vf401 via vf414) has no caller and is not ported; slot 12 (the 60 s tick,
  vf417 quest event 14) waits for the player's 60 s tick.

### Phase 7, core (b), step 1: the player's instance world records — done

- GameWorldContextEX's records (PlayerCharacter.WorldContext.cs): AddInstanceData at the load
  (the active record: activated and its layer open), FindInstanceData, RemoveInstanceData,
  ReleaseInstanceData, FindLastEnteredInstanceData, and the save part 0x200 (region and position
  into the active record, dirty group 3).
- CGameWorldMgr::IsInstanceDataOpen; the layer keeps its open time (dw14 of 0xBC10).
- Test: GameServerTests.World.cs (WorldManager: controllers and the open check).

### Phase 7: the fan-out (revised)

The rest of core (b) (the data driven worlds, the box office, the public instances, the layer
object containers and the instance entry) is one feature with the temples that use it, so it
goes to the fan-out as its own agent. Four agents, each with its own world class and controller
slots (GameWorldManager.CreateWorld, the controller stubs in `World\Controllers`):
1. the fortress siege (SiegeFortressCommon, SiegeFortressMgr, SiegeFortress, GameWorld_Siege, the
   siege structures and objects, AsyncQuery_Siege, the siege controller's slots);
2. the instances: CDataDrivenGameWorld / CGameWorld_Normalize_A, the box office and its
   wickets, PublicInstance, WorldLayerObjContainer, the entry (CreateEntry, GetEntryKind,
   CreateRelayEntry, CreateInstanceWorld), the Qin-Shi and Roc worlds and the temples (GameSJ_*
   gates);
3. the battle arena and capture the flag (BattleArenaInfo*, CGameWorld_BattleArena /
   CGameWorld_Flag, the arena and flag controllers' slots, AIState_BATTLE);
4. the triggers and the server events (TriggeredActor, GameTrigger*, EventArg's event part, the
   world entrance trigger, the event daemon, the event handlers, ServerEvent_Middleman).

## Phase 7 fan-out (done)

The four agents (siege, instances, arena + flag, triggers + events) were merged in that order of
completion: instances, triggers, arena, siege. The server and the tests build with 0 warnings and
all 255 tests pass.

- **Instances:** data-driven worlds (NormalizeA) with LoadParams and CheckEnter, the Qin-Shi
  floor 5/6 and Roc top worlds, the box office and wickets, public instances, temple users,
  AQ_GameWorld and wait query 7, the shard messages 0x3C15 / 0x3C92 / 0x3CDE / 0x3CE8 / 0xBCE6 /
  0xBD1B, and the teleports 0x705A / 0x751D.
- **Triggers + events:** CEventHandlers and the object / layer / global tables, the event sites
  (2, 12, 22, 23, 28, 29, 30, 54, 0x10401), CGameTrigger with its events, conditions and actions,
  the triggered actors, the event daemons, and the server event middleman 0x34F2 / 0x3CF1.
- **Arena + flag:** CBattleArenaManager and the arena infos, CGameWorld_BattleArena, CFlagWorldManager
  and its match, CGameWorld_Flag, the free battle, the arena / flag controllers, and 0x74B2 /
  0x74D3 / 0x7516 / 0x34B1 / 0x34D2 / 0x74B7 / 0x74D1 / 0xB4B0 / 0xB4D0.
- **Siege:** CSiegeFortressMgr, CSiegeFortress with its queries (AQ_Siege), CGameWorld_Siege, the
  siege controller (attack rules, DieInSiege, TakeDamageInSiege, the resurrection wait), 0x705E,
  0x385F / 0x3542, and the guild refusals 0x4C71..0x4C77.

Merge decisions:
- `GameWorld.Manager` and `GameWorldManager.Game` were added by two agents; one copy kept.
- `GameWorld.Update(Game)` (CGameWorld::vf16) is the triggers version, which updates every layer.
  `SiegeGameWorld.Update` overrides it (no base call, as the original), so the siege's own 300 ms
  timer and `SiegeFortressManager.OnTimerWorlds` were removed.
- The new layer of 0x3C15 kind 1 fires trigger event 0x10101 {key, param +0, instance}.
- The arena / flag worlds' `IWorldEventHooks` and the triggers' event handlers both run at the
  event sites 2, 28, 29 and 30: the object's handlers first, then the world's hooks; a 3 from
  either stops, as CEventHandlers::Fire does.
- The arena / flag worlds' `Manager` properties are `ArenaManager` / `FlagManager`.
- GetAbnormalPvPValue: siege (6), then flag (2), then arena (2), the original's order.

Open for the re-audit:
- Turn `IWorldEventHooks` into real handlers registered on the event tables (the original adds
  them in CGameWorld_*::OnObjectEnter / CreateLayer); the order against other handlers is unchecked.
- Siege hooks noted by the other agents that the siege manager can now serve: wicket kind 8
  (CloseDungeon), the siege-world check of link teleports, the fortress tax on the teleport fee,
  the siege data of OnPlayerLeave, the free battle's running-siege refusal, the siege relation mask.
- CheckTeleportLink's item search was rebuilt from the disassembly; verify it.
- 0x7D1B, 0x34FE (schedule notice), the GameSJ_* schedule jobs, event zones, runtime teleports
  and portals, the Roc top manager, siege structures, ranks, quests and rewards.
- The arena state 0x13 timer byte in WriteState (AJStateChanger +0x10 unconfirmed).

## Phase 8 plan: quests

Sources: the quest engine in the root (QuestManager / GameServer_2.cpp: Quest::CQuestManager;
QuestGameServer.cpp: Quest::CGameServer; GObjPC_QuestManager.cpp: the player's quests;
AsyncQuery_QuestDataManager.cpp), Quest\ (QuestBase.cpp: CQuestBase and the 111 quest script
functions; BasicQuest.cpp: CBasicQuest, 103 slots, the quest registry; NormalEvent.cpp: CNormalEvent
and the 55 event script functions; MissionBase.cpp; QuestScriptUtil.h / QuestTemplates.h: the code
shapes the quest classes share) and about 190 quest / event objects (QNO_*, QTUTORIAL2_*, QSP_*,
QEV_*: 25K lines). The IGObj slots the quests call: 127 (GetQuestStatus, SaveQuestNow, ShowMenu, ...).

Decision (2026-12-28, the user): the quests live in a `Quests\` folder of SR_GameServer (namespace
`JmxVsro.GameServer.Quests`), not a separate library as "Target layout" said: the quest classes call
about 130 game functions, which a separate assembly would need as one big interface (or an exe /
library split). The content classes use only the quest base classes' API and the player's quest
members.

Layout:

    Quests\Engine\      QuestManager (Quest::CQuestManager + g_vecAutoQuest / g_vecEventObject /
                        g_vecGlobalEventID), QuestServer (Quest::CGameServer: timers, lookups),
                        QuestObject (CQuestBase), QuestRegistry (g_vecBasicQuest, sub_915470 ..)
    Quests\Scripting\   QuestScriptData (CQuestScriptData), QuestScriptHost (the two script states,
                        the loading), the quest / event script functions
    Quests\Basic\       BasicQuest (CBasicQuest) partials, QuestAType, missions, rewards
    Quests\Events\      NormalEvent (CNormalEvent), EventAType, SummonScrollEvent, the CGetHaveQuestID handler
    Quests\Content\     the quest and event classes, the shared shapes of QuestTemplates.h
    Objects\Player\PlayerQuestManager*.cs   CGObjPC_QuestManager (replaces PlayerQuests)
    Objects\PlayerCharacter.Quests.cs       the IGObj quest slots of the player
    Commands\QuestCommands.cs               0x70D4, 0x70D8, 0x70D9, 0x70DB, 0x70EA, 0x7515

Core (Claude):
- (a) the engine: the script states and their loading (QUEST_LIST / EVENT_LIST), the script data,
  the quest manager, the quest server, the registry and its initialization in InitializeGame, the
  quest timers in the game's update;
- (b) the player's quest manager (records, contents, event data, NPC blocks, event results, the
  instance dungeon infos, the stream, the save, the quest data job) and the quest requests;
- (c) the class skeletons: CQuestBase, CBasicQuest (every slot declared, RaiseEvent's dispatch),
  CNormalEvent, the missions, so the fan-out can fill bodies side by side.

Fan-out (4 agents, after the core; the user confirms first):
1. CBasicQuest's bodies, the missions and rewards (BasicQuest.cpp, MissionBase.cpp, the
   QuestScriptUtil.h helpers);
2. the quest and event script functions, CNormalEvent, SummonScrollEvent, QEVENT_GUIDE,
   CGetHaveQuestID, and the quest hooks the earlier phases left ("Phase 8" notes: 63 sites);
3. and 4. the quest classes, split by family, with the QuestTemplates.h shapes ported in the core
   or by agent 3 first (decided when the core is done).

### Phase 8 progress: core (a), the engine (2026-12-28)

Done: `Quests\Scripting\` (QuestScriptData with the block and the name lists, QuestScriptHost with
the two Lua states and the file loads, the 111 / 55 function tables in the original's order;
LuaInsertQuest, LuaInsertEvent, LuaSetRealTime, LuaNpcSpownCount and the folded return-0 ported,
the other functions note "Not ported yet" once), `Quests\Engine\` (QuestObject = CQuestBase,
QuestManager = Quest::CQuestManager and the IQuestEventSink of the object event handlers,
QuestServer = Quest::CGameServer with the timers and the simple slots, QuestRegistry =
QuestScripts_Initialize / LoadLists / InitializeAll), `Quests\Content\QuestContent.cs` (the
content lists, empty), placeholder `BasicQuest` / `QuestAType` and `NormalEvent` / `EventAType`.
Game.Quests.cs: the manager is initialized after the (unported) monitors and logs "Quest Manager
Successfully initialized"; UpdateSlow runs the quest timers. Tests: QuestEngine, QuestScriptLists
(528 quests of the local scripts).

Left to the fan-out (agent 2): the QuestServer slots 5, 7, 8, 18, 20, 26, 27, 29 .. 32, 34, 42 ..
50; CGetHaveQuestID (QuestContent.CreateEventHandler). Core (b) and (c) are next.

### Phase 8 progress: core (b), the player's quest manager and the quest requests (2026-12-28)

Done: `Objects\Player\QuestEntry.cs` (sQuestManagerData: the reference, the _CHARQUEST record, the
16 bytes of quest data as a span with QuestData1 / QuestData2, the volatile data as 23 object slots
(the quests keep their player event registrations there), the contents lines (sQuestContents), the
NPC marks, the time limit, both writers of the parts mask), `Objects\Player\PlayerQuestManager*.cs`
(CGObjPC_QuestManager: Init / AddAutoQuests / Clear / CollectUpdateQueries / WriteToStream, the
updates of slots 103 and 111 .. 114 with 0x30D5, PrepareQuestData / PrepareClosedQuestData /
SaveClearQuestNow, the achievement counts, SaveQuestNow, the accepted / completed quest IDs with the
party hooks, the requests 0x70D8 / 0x70D9 / 0x70DB, ResetQuestBlock, the NPC interaction blocks, the
event result and instance dungeon infos, Sub572340 = QuestKeepsJob), `Quests\Engine\QuestDataJob.cs`
(AQ_QuestDataManager, "exec _quest_manage op,CharID,QuestID"; the answer raises event 5 with the
operation), `Objects\PlayerCharacter.Quests.cs` (QEVENT_GUIDE in 0x3013, RefreshEventGuideData,
0x70EA, the composite item quest services 177 .. 180, slot 423, HasExInventoryQuest,
GetAchievementCountByName, FindQuestID), `Objects\PlayerCharacter.TalkMenu.cs` (the menu context
+0x2018, the talk menu items, ShowTalkMenu, ShowFirstTalkMenu, EnableTalkMenuItem, ShowMenu 0x30D4,
ShowRewardWindow 0x3514), the NPC's talk menu (`NpcNpcObject.Talk.cs`: SetTalkMenuTitle,
RegisterTalkMenuItem, the items shown at the selection, event 11; TerminateMenuReq's event 10),
`Commands\QuestCommands.cs` (0x70D4, 0x70D8, 0x70D9, 0x70DB, 0x70EA, 0x7515; OnCmd takes 0x70EA while
a database job holds the player, the fix of the C++). The placeholder `PlayerQuests` is gone. Wired:
the trijob leave (0x482E), the AP icon status, the party's AddMemberShares.

Deviations: a record whose quest the reference data does not have goes back to its table (the
original leaks it); a contents line with a value count above 3 writes 0 for the missing values (the
original reads past them); ShowFirstTalkMenu sends an empty selection (the original throws);
GetRecvQuestCount answers 0xFF before the load and after the release (no owner in the original).

Tests: PlayerQuestLoadAndStream, PlayerQuestUpdates, PlayerQuestRequests, PlayerQuestMenus; the test
games get test quest objects for their reference quests and QEVENT_GUIDE (UseTestQuests), as the
quest manager's start gives every listed quest its object.

Left to the fan-out (agent 2): the player's quest slots the scripts call (IGObj, about 127, most are
one-line wrappers of the members above), the RaiseEvent2 sites of the earlier phases ("Phase 8"
notes). Core (c), the class skeletons, is next.

### Phase 8 progress: core (c), the quest class skeletons (2026-12-28)

Done: `Quests\Basic\` (BasicQuest = CBasicQuest in three partials: the members with their offsets,
the constructor, RaiseEvent's dispatch of the 34 events, slots 3, 4, 13, 14, 15, 79 .. 82, 89 and
21 (event 2) ported; BasicQuest.Events.cs the handlers 21 .. 54, the nullsubs ported;
BasicQuest.Slots.cs slots 17, 19, 55 .. 102 and the shared helpers UpdateTutorialSpots /
UpdateHwanSpots / DropGatherQuest / CanStartTutorial2 / BuildMissions declared; QuestAType;
QuestData.cs: QuestCondition, QuestNpcList, QuestCatchMonster, BasicQuestData (the view of the 16
bytes of quest data), BasicQuestHandlerSlot (the 23 volatile slots), QuestMissionKind,
QuestScriptFunction; QuestMissions.cs: QuestMission (sQuestMissionHead) and the kinds 1, 2, 3, 4, 6,
8 .. 13; QuestReward.cs: sQuestReward and its items; MissionHandler.cs: CMissionBase with OnEvent's
dispatch and slots 20 / 21 ported, the eleven kinds declared, MissionHandlers (the static handlers,
stateless)), `Quests\Events\` (NormalEvent = CNormalEvent: the members, the dispatch, slots 3, 4, 16,
27 and the table helpers ported, NormalEvent.Slots.cs the rest declared; EventAType; EventReward /
EventRewardItem; SummonScrollEvent = CSummonScrollEvent: the dispatch, slots 3, 4, 25 and
GetRefObjID ported, the rest declared), `Quests\Engine\QuestLookups.cs` (g_mapRefObjQuestIDs,
g_mapRefObjEventIDs, g_mapRefObjItemQuestIDs, g_setQuestID7F4, g_setQuestIDD74, owned by the quest
manager), QuestObject.RegisterAtRefObj / RegisterAtItemObj. Every declared body notes "Not ported
yet" once and answers 0 (the defaults the placeholders had).

Types: the handlers take (Game, GameObject? obj, int nEvent, int nKind, object? other); the player
slots take the PlayerCharacter; NPC handlers are QuestEventRegistration (the script data's NPC
handler tables too, retyped from uint); code names are strings; the missions' code argument of
slots 2 / 3 is a bool (the original only tests the DWORD for 0).

Deviations: an unknown event asserts (BSAssertFail; the OutputDebugStringA text is the assert
text); slot 82 keeps the condition, NPC list and catch block objects (the original frees them and
keeps the pointers); slot 3 of an event without its player data registers and keeps nothing (the
original writes through the missing data); slots 3 of the events answer 1 / 0 (the original
answers the last registration's address).

Tests: QuestClassDispatch, QuestClassLookups.

Fan-out sizes (C++ lines): BasicQuest.cpp 5.1K + MissionBase.cpp + QuestScriptUtil.h 2.2K (agent
1); QuestBase.cpp 2.2K + NormalEvent.cpp 1.9K + SummonScrollEvent.cpp 0.5K + the IGObj slots and the
"Phase 8" notes (agent 2); the content 49.6K lines in 153 .cpp files with QuestTemplates.h 2.4K:
QEV 2.5K, QSP 2.5K, QTUTORIAL 3.3K, QNO_CH 2.2K, QNO_WC 3.0K, QNO_KT 1.0K, QNO_TRADE 0.2K, QNO_EU 8.6K,
QNO_TQ 6.9K, QNO_CA 3.2K, QNO_RM 4.2K.

### Phase 8 fan-out wave 1 (2026-12-28, merged)

Agent "qbasic": the CBasicQuest bodies (slots 17 .. 102, every OnEvent handler, UpdateTutorialSpots /
UpdateHwanSpots / DropGatherQuest / CanStartTutorial2 / BuildMissions / AddReward), the eleven
mission kinds (MissionHandler.cs, with the shared helpers and the MISSION_UPDATE_CONTENTS_FLAG
template), QuestScriptUtil.cs (the helpers of QuestScriptUtil.h up to the instance / catch / tomb /
Hwan part), Quests\Content\Templates\ (QuestTemplates: RemoveItems, AllBasicTalkMenu,
DropResetTakeItems, SetupGatherAtNpc, TradeOnEvent01, CheckRaiseAskData; AllBasicEventQuest, the
base of CQEV_ALL_BASIC_*) and one example content class, QEV_ALL_BASIC_12 (not registered yet: the
registry order comes with wave 2). Tests: QuestBasicMissions, QuestBasicTemplates.

Agent "qscript": the 111 quest script functions (QuestBase.cpp) and the 55 event script functions
(NormalEvent.cpp) (the Pending files deleted; Register turns a bad index or a missing player into a
Lua error), the COnDead / COnUpdate / COnLeaveWorld / COnEnterWorld / COnInstanceInvitaionAnswered /
COnEventZoneEntered / COnSetupQuest handlers, the CNormalEvent and CSummonScrollEvent bodies,
QEVENT_GUIDE (QuestEventGuide, first in QuestContent.CreateObjects), CGetHaveQuestID
(QuestContent.CreateEventHandler), the QuestServer slots 5, 7, 8, 18, 20, 26, 27, 29 .. 31, 34, 42,
43, 47 .. 50, the player quest slots 82 .. 210 (PlayerCharacter.QuestSlots*.cs, with PlayerSpots:
CGObjPC_SpotManager 0x30D6 / 0x30D7), and 24 of the 39 "Phase 8" hook sites (NPC talk, item pick by
the player and the pet, chest moves, the deaths, the party kill events, level up, enter world).
Tests: QuestScriptEvents; GameServerTests.Mercenary now checks the owner's event 0x19.

Merge: the two agents wrote the same slots; the qscript ones were kept (InquireSameItem,
SendQuestEventMessage, SendQuestNpcChat, TerminateMenu, GetQuestStatusByName, the spot slots,
PostTempleReputationSetReq, UpdateHwanLevel, GetGender and the QuestServer slots 7, 20, 27, 34, 43);
PlayerCharacter.QuestSlots.Basic.cs keeps QbForceBlockOperation, IsAccomplishedCollectionBookTheme2
and GetPartyType. BasicQuest's spot calls now reach the real spot manager. Build 0 / 0, all tests
passed.

Left (noted when called): SharePartyEvent / DistributePartyEvent (CGObjPC slots 424 / 425: a party
sharing experience and items raises nothing); QuestServer 32 CreateNPCByCodeName and 44 .. 46 (the
trap monster and event item tables are not loaded); player slots 87, 88, 95, 96, 148, 156, 169, 170,
172, 184, 192, 193, 207 .. 209; the hook sites FleaMarket / TradeManager event 0x21 (the traded item
list), the equip put-on event, CollectionBook, quest job 28 (Game.Messages, GameWorldManager),
EventDaemon / MonsterObject.WorldTimer (CQEV_PANDORA_BOX), SiegeFortressManager and
PlayerCharacter.Trade (quest blocks). For wave 2: QuestScriptUtil.h's instance / catch / tomb / Hwan
helpers and QuestTemplates.h's event-handler shapes (they need Game in GameEventHandler.Handle).

### Phase 8 fan-out wave 2: the quest content classes (2026-12-29, merged)

Agent "qcontA" (two helper agents of its own): Quests\Content\Events (QEV_ALL_BASIC_0 .. 10, the
Chins boxes, the Kisaeng events, QEV_WINTER_EVENT_2009, QEV_PANDORA_BOX_100LV, QEV_GUILD_SUPPORT),
Special (QSP_ALL_POTION_1 .. 3, the six QSP_*_EXINVENTORY_*), Tutorial (QTUTORIAL2_CH_1 .. 7,
QTUTORIAL2_EU_1 .. 7), China (QNO_CH_* without the Hwan quests), Westchina, Khotan, Trade; shapes
QEVChinsBox, QPotion5, QTradeSpecial, QTutorial2 / Step3 .. Step7, TutorialQuest,
TutorialEventQuest, QspExInventoryQuest; QuestScriptUtil.ContentA(.Special).cs; NPC slot 156
SetAvailableInteractionPerGObj. Test QuestContentContentA.

Agent "qcontB" (seven class agents of its own): Europe (QNO_EU_*), Taklamakan (QNO_TQ_*), Alexandria
(QNO_CA_*), Roc (QNO_RM_*) and every Hwan quest (QNO_CH_HWAN_*, QNO_EU_HWAN_*); shapes QHwan131 /
141 / 16 / 23 / 24, QArchemy, QMeetrocEct; QuestScriptUtil.ContentB.cs (instance, catch, timed
item, time bar, Hwan, tomb, talk helpers), Templates\QuestNamespace.cs (the per-quest namespace
globals NS::g_dwQuestID / g_pQuestServer / g_InstanceWorld as an object the quest owns, with the
handler factories) and QuestHandlers.Basic / .Hwan / .Instance.cs (the QUEST_ON_* handler shapes;
the handlers get the game when made, GameEventHandler.Handle is unchanged); MonsterObject slot 184
REH_OnTrapped, PlayerCharacter slot 171 SetCharacterState (kinds 13 / 15) and SetStateByte12.

Merge (by the lead): QuestScriptUtil's ShowMenu / InquireItem / DeleteItem / IsInProgress and
TwoNPCTalk were ported by both: one kept (IQuestTwoNpcTalk is the interface of the two-NPC
quests); QNO_EU_IVY_3 usings fixed; QEV_ALL_BASIC_11 (in QEV_ALL_BASIC_12.cpp, missed by both
waves) ported; QuestContent.CreateEvents (sub_9155B0, with the bFlagEvent and WINTER_EVENT_2009
tests) and CreateObjects (sub_915680, the 190 objects in the original's order) filled. Test
QuestContentRegistry: the 190 objects, their code names, slot 17 of every content object on the
test data throws nothing. Build 0 / 0, all tests pass.

Left (noted when called): QEV_PANDORA_BOX_100LV's box (CEventDaemonMgr::GenerateEventDaemon); the
Chins box equipment rewards 5 .. 8 (QuestServer 44 .. 46 GetRandomRowNameByKind); the monster talk
lines (QUEST_MOB_TALK, ChattingByProxy slot 169: BAEKRYOUNG_14 / 16 / 17); QUEST_ON_DEAD_TELEPORT /
QUEST_ON_DEAD_FOR_GENERAL4 and BAEKRYOUNG_17's white snake answer 9999 (QuestServer 32
CreateNPCByCodeName); SetCharacterState kinds other than 13 / 15; the events 12, 38, 39 and 40 the
tutorial classes handle are not raised anywhere yet. Re-audit cleanup: the per-group helpers repeat
small blocks (WorldInstanceOf in QuestScriptUtil.ContentB / HelpersHWAN / HelpersEAST / HelpersRM,
PayPage and EndTalk in HelpersEAST / HelpersEUR / HelpersTQB, HelpersEAST.RespawnCatchCos beside
SharedTQB.RespawnCatchCOS); QuestScriptUtil.PayAndTakeItems allocates a delegate per pay. Checked
decision: QNO_KT_ACCESSORY_3 / QNO_KT_SMITH_3 slot 22 is PlainTalk (sub_8A5CA0) as the binary's
vftable says (QuestScriptUtil.h), though the C++ port declares them with BASIC_QUEST_CLASS.

### "Not ported yet" cleanup (2026-12-29, merged, committed)

Base 7948057. The lead ported the quest event hooks in the main tree; four agents (siege, evdaemon, roctop, qengine) worked in worktrees JmxVsro-fanout\<area> and were merged with merge3.py (no conflicts). Build 0/0, all 298 tests pass.

- Fixes found on the live run: the four Hwan ghost quests used a wrong bring item (QNO_<CH|EU>_HWAN_<1|2>_50 for ITEM_QNO_<CH|EU>_HWAN_<1|2>_5_01; every C# code-name literal was then checked against the C++); SendStorageUpdate wrote no item for operation 0x0E (AddItem_EXT; the client asserted in MsgStreamBuffer.h) and missed 0x2A's DWORD 0, the sell event 0x15 and the buy event 0x27 (test StorageAddItemAnswer).
- Quest hooks (lead; every C++ RaiseEvent2 site outside Quest\ now has its C# counterpart): 0x26 teleport done (with the NPC ID), 0x0C equipment put on, 61 collection book, 14 (60 s tick, vf417), 24 (1 s tick), 27 LeaveWorld, the m_b24 event of OnCreateWorldResult, the wicket's layer event 24 (Fire, 3 keeps the player out), 0x21 stall sale / trade exchange, 10 NPC seen by a player (OnSeenBy was empty), RaiseUseItemEvent wired in the item use, SharePartyEvent / DistributePartyEvent / IsInShareRange / NextShareIndex and CGObjPC vf424 / vf425. Test QuestEventHooks.
- qengine: CreateNPCByCodeName (structures; the dead-teleport handlers and BAEKRYOUNG_17 work), PickTrapMonster / PickEventItem (ServerCommon ReferenceData.Picks.cs; the Chins box equipment rewards give items), ChattingByProxy (0x3026 {13, ID, text}), every SetCharacterState kind. Not ported: slot 170 ChattingByProxyArg (no caller).
- siege: the siege quests (SiegeFortressManager.Quests.cs: quest types, kill / damage maps, top attacker, OnQuestKill rewards), the quest damage of TakeDamageInSiege, ClearQuests at the siege end, SendKind25ToShardManager on a siege dungeon leave. Not ported: CSiegeFortressMgr::Clear (vf02).
- evdaemon: CEDA_ObjSpawner (monsters, items, the pandora box HP / skill), GenerateEventDaemon, QEV_PANDORA_BOX_100LV OnUseBox, the pandora / summoned mob dead handlers; Game.UpdateObjects now updates the event daemons (nothing did before).
- roctop: ROCTOP_WORLD_EVENT_HANDLERS (RocTopWorldEventHandlers.cs: the layer data, its OnUpdate handlers, the Roc / seal stone / soul handlers) and RocTopManager's helpers.

Left:
- DONE: the monster tick events (MonsterObject.OnScheduleTick: 60 s event 20, then 1 s event 31).
- DONE: the CGameSJ_Roc caller of RocTopManager Open / Close (Schedules\RocJob).
- ROCFRONT_WORLD_EVENT_HANDLERS (INS_ROC_FRONT), CFleaMarket::OnBought (no purchase context), timed job category 7, the item log operations without a case.
- Re-audit: the "Not ported yet" helpers that no longer have callers; RocTopGameWorld.LogUserCount logs Notify where the C++ logs 0.

### "Not ported" audit (2026-12-29, committed)

Removed the 14 note helpers that had no caller left (AiTactics.NoteNotPorted, DeathCommands / GmCommands.Note, CharacterObject.NoteOnce, CosObject.NoteNotPortedOnce, PlayerCharacter.NoteNpcPart, SkillEngine.NoteOnce, PlayerTrainingCamp.NoteOnce, GameTriggerAction.NoteNotPorted, BattleArenaManager / WorldContextController / GameWorld.NoteOnce, ItemUse.Pending, PlayerCommandTable.Pending, QuestNotes) and their test. Fixed the comments that said a ported part was not ported (buy back sale, item use effects, make stuff kinds 1 / 2, the 1 s tick order, relations, teleport town, siege dungeon parameters, hitm / pola, slot 12, quest slot list). Fixed LeaveTradeStates state 9: it asserted "EndOpenMarketSearch is not ported yet" instead of calling it. Kept the catch-all logs of unknown input (storage operation, item log operation, timed job category, siege NPC kind, transaction query type).

Real gaps the audit found (besides the "Left" list above):
- DONE: the game schedule jobs (Schedules\: GameScheduleExecutor, the twenty IGame_ScheduleJob classes, Game.Schedules with its InitializeGame step, the frame tick and the 0x34FE route; the _AddLogSchedule row; test "schedule jobs"). The siege OnSiegeStarted / OnSiegeEnded and the temple / Chin's tomb openings are shared with the shard manager's messages.
- DONE: the guild point payment (CheckPayment 0x18C4 / 0x18C5, ApplyUpdatePrice's SendGatheredSPChange(6, ...)).
- DONE: the token currencies 6 .. 10 (PlayerCharacter.Tokens.cs: GetTokens / Shop_GetTokenCount / PayWithTokens / ReleaseTokens; CheckPayment 0x184A / 0x184D, PayPrice, the token rows of an operation 0x2B result, the releases of SendStorageUpdate and the failed jobs; test "token stacks").
- DONE: the trade goods of an NPC shop (operation 0x13 into the cart): CalcBuyPrice / CheckBuy's cart value limit (0x1893), CheckBuyItem's HasCartAndJobState1 0x1860, level 20 0x184E, special trade quest 0x18B0, type 2 0x18AF / 0x18D1, cart distance 0x1865; OnItemBought's maker name, trader state and the special trade timed job.
- DONE: the shard manager messages (Game.ShardMessages.cs: 0x3122, 0x34BB, 0x38E9, 0x3C01, 0x7C00, 0x3C04, 0x3C90, 0x3CC3, 0x780B, 0xB11B, 0xB808; only 0x3C03's system clock stays skipped; test "shard manager relays and notices").
- DONE: CBuyBackList::Write / Read and CGObjPC::ReadMoveState: the 0x7802 packet's move state (mode, move, the 0x2030 values, the billing DWORD, the buy-back list) is read before the party of modes 2 / 3 (before, the party IDs were read from the move state).
- DONE: SelectObject's SELECT_BLOCKING_STATUS check.
- DONE: StorageOperation's motion 15 / stone buff and casting (slots 6 / 7) busy checks; the Pending storage handler is gone (every original operation has a handler).
- DONE: the package purchase of a player who left pays its guild points (PackageItemJob.OnPlayerGone).
- DONE: WriteState sends the trade-scale level and the state 0x13 job value; CalcValueByKind 1 uses the trade-scale level.
- DONE: CGCharSkillBlock::IsOwnGuildSiegeObject (SKILL_AREA_20) and the siege structure casters of UpdateSkillObject.
- DONE: CSuspectUserManager RegisterUser / UnregisterUser and the per-user message log.
- DONE: SetLevel's 0x6904 to the shard manager (+0x2300 = 1); the relations (8) were already sent.
- To check: NpcNpcObject's storages of OnStorageLoaded's COS target; AutoNavigator for the monsters' pick up.
- Not yet audited: about 200 other gap markers ("comes with ...", "(Phase N)", "no caller") that may be out of date too.

### Gap list, lead only (2026-12-29, uncommitted)

Base 6b1b395. That commit holds a cut-off Game.Players.cs (ends at "GameObje") and Objects/PlayerCharacter.cs (ends at "/// <remar"); the working copies are whole. Build 0/0, all tests pass.

- DONE (earlier part): FleaMarket.OnBought, PackageItemJob's COS holder, operation 10, the cart despawn, the Disconnect return point.
- DONE: the login in a running siege's world goes to the return point (EnterSiegeReturnPoint; an invalid one fails the login); the logout refusal (siege world while the siege runs, a guild at war; LogoutCommands.IsLogoutRefused); the stall owner's 0x3C15 close on a disconnect; the fortress notices 0x385F on entering (SendFortressNoticesOnEnter).
- DONE: the town guard (Game.CreateTownGuard, NPC_CH_SOLDIER_EM1): the 2 % damage of a player with PK penalty points outside a battle field, no combat state from its hits.
- DONE: the regen rates (RegenHP / RegenMP 0.8 standing, 8 sitting); the move refusals (stone, casting, abnormal 0xC1 / 0x4000) and the flag 1 buff end of a move; the item use refusals (stone 0x183E, quest block 8 0x185F); the transformation in the spawn data.
- DONE: enchant parameters 172 / 173 from the player's stats; the equip Str / Int check on the current stats; the return point designation at a gate (FindTargetObject); the trade of a summoned pet's item refused (InteractionAbuser.log); the teenage specialty purchase with a cart (PackageItem.CalcPrice); the chest save; the equip set / avatar set integrity check of the load.
- DONE: item log operations 141 / 143 (trade), 151 .. 153, 169 / 170 (open market expansion).
- DONE: monster AI event 13 on a block change, quest event 28 after 0xBC10, CanKnockDown of carts and vehicles, the siege resurrect scroll 6379, 0x7155's make-stuff end, the dropper name of a COS (GroundItem.DropToGround), the day change (PlayerCharacter.OnDayChanged clears the daily PK).
- Comments: the "(Phase N)" gap markers are checked; the ones left are history or section labels.
- Deviation kept: GameObject.Release leaves the record (no pool; DBTable.FreeRecord only counts).
- DONE: the player ticks (PlayerCharacter.Ticks.cs: 10 s avatar period end 0x3078 {3, slot}, 600 s local time 0x34BE); the logout countdown (0x7804 keeps the character for LogoutSeconds, 60 s with a trade item in the cart); the region change save (SetRegion: StorePosition, BackupPlayer Record, 0x3809) with the async query flag of the saves (commands wait while it is set, as in the original); hide detection (SkillBlock.IsIncompatibleWith, Dtt / Dttp); the attackable checks (silk pet 0x3006, body modes, 0x3020); the weapon skill of an 'msch' transform; the NPC state filter; PublicInstances.Clear on a shard manager close; OnEnteredWorld (two-handed weapon disarm, COS spawn, EnterGame event, relations) and the GM harmony skills; the item log default row; the collection book write failure disconnect.
- FIXED: selling part of a stack (StorageJob Sell / PetSell slot) disconnected the player.
- DONE: ROCFRONT_WORLD_EVENT_HANDLERS (RocFrontGameWorld, RocFrontWorldEventHandlers): the Tahomet Roc, its death teleport, the move to the gate. OnLeaveWorld / OnPartyStatusChanged hang on the layer's table, where nothing fires events 4 / 22 (also in the original): kept as they are.
- Checked, already done: timed job category 7, NpcNpcObject's storages, AutoNavigator's pick up, 0x3833's cart check, CheckTeleportLink, GM body mode.
- DONE: CSiegeFortressMgr::Clear (SiegeFortressManager.Clear, no caller); PlayerCharacter.MoveToOtherServer (UpdatePlace's inactive region branch, MovePlayer mode 3); BindOptionJob kind ALL checked (nothing posts it).
- FIXED (live run): a GM's pets were visible (SpawnCos now calls OnCreated, which copies the owner's body mode 3 / 4); the grab pet stood still (AutoCommandActor.PushCommand sends an NPC's 0x7021 / 0x704F to its tactics; test AiNpcPushCommand); the 0x30C8 COS spawn stream and the cart refresh overflowed 256 bytes with a full pet inventory (BSAssertFail, server crash): now SpawnWriter.StreamCapacity; the equip notice stream 0x1000.
- Checked, already done: the guild items. Every function of Guild.cpp, GuildMgrCommon.cpp, AssociationReputationMgr.cpp, GGuildChestOP.cpp and TrainingCamp.cpp has its C# port by name or address (OnJobAck B0FC / B0FD / B104 / B105 / B115 are the AckRequester cases, B250 / B251 RequestJob36, OnWarRemainingTimes the shard case 31, SendWarHostileRequest in RequestWarHostile, the crest logs the cases 38 .. 41, IsSaveUpBuffType2 inlined in OnGainExpInCamp); all 134 opcode / error constants and 30 of 31 log texts are in the C#. DONE: CountDonorBuffs' "Invalid TrainingCampMemberBuffData Ptr" check. The "comes with" markers: three left, none a gap.
- Log text audit (every LogPrintf / LogChar text of the C++ against the C#, 891 texts): DONE: CLogBuilder::FillCharLog's missing cases (20 / 101 the killer text, 21 the resurrecter, 82, 96, 97, 100, 211 / 212, 215 the gold pet death, 235 / 236 the fortress reward item, 243 the place; test "character log texts"); "Server Monitors are successfully initialized" at the start. The rest are null pointer, pool and allocation checks the C# cannot reach, texts built at run time, or Korean texts kept as \u escapes or translated.
- DONE (user: yes): the server window's menu as console commands (ServerFramework ServerApp.Console.cs: CustomDump slot 15, OnFrameCommand slot 16, a console reader thread): "dump" runs CGameServer::CustomDump (Game.DumpObjects, the port of CGObjFactory::Dump) and "reloadquests" the frame command (QuestManager.ResetScripts), both on the main process's loop (GameMainProcess.PostCommand); test "console commands and the object dump".
- Left: the display window (DisplayWindow.cpp, ShowGameServerDisplay; user: skip); ChattingByProxyArg (no caller). Next: Phase 9.
- "Not ported" text search (22 files): the six ServerCommon notes were out of date and now name their GameServer ports (Alliance -> GuildAlliance, GuildCommon.WriteGPHistoryList -> Guild, InstanceItem CreateRentInfo / CheckRentPeriod / CopyColumns / GetMagParamNumChecked / InitVariance, InstanceItemOptions SetFromRentItem / CheckPeriod -> RentInfo / InventoryItem, InstanceSiege SetStateColumn -> SiegeStructObject.SetState, TrainingCampCommon GetGraduateCount / GetRank / GetFirstWeekSecondsLeft -> TrainingCamp). Kept as deliberate, with their reason in the note: Nest slots 2 / 3 (do nothing), the NPC chat 0x7025 (undefined in the original), controller slot 4 and the siege vf402 (no caller). Outside the GameServer: GatewayServer (unused second IP set, monitor graph counters), BSLib DB table binding (no module uses it), NavMesh editor / simplifier parts (off in the server). The four test hits check that no note is logged.
