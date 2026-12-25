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
- **Lua 5.1.4, native.** `Script\VIETNAM\*.sct` are compiled Lua 5.1 chunks (`\x1bLuaQ`, 4-byte
  `size_t`, 8-byte numbers). No managed Lua (MoonSharp, NLua/KeraLua 5.4) loads them. The
  ThirdParty `lua-5.1` is built as `lua51.dll` (x64) with one change in `lundump.c`: read the
  string size with the width the chunk header names instead of rejecting a 4-byte `size_t`.
  C# calls it through `[LibraryImport]` (source-generated, no marshalling stubs at run time) and
  registers the script functions as `[UnmanagedCallersOnly]` function pointers.
- **One owner thread for the world.** As in the original, the main process thread owns every
  object, region and manager; no locks in game logic. DB work runs as overlap jobs and comes back
  in `OnComplete`; anything else uses `PostToProcess`.

## Target layout

```
JMX_Library\NavMesh        JmxVsro.NavMesh      regions, cells, navmesh, terrain height, collision
JMX_Library\Lua            JmxVsro.Lua          lua51.dll build + thin LibraryImport host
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
| 0 | Libraries | NavMesh port, Lua host (`lua51.dll` + bindings), EngineCommon math on `System.Numerics`, the parts of ServerCommon the GameServer needs that the ShardManager did not | unit tests: load real navmesh/region files read-only, find heights and paths; load `define.sct` in the Lua host |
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
