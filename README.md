# JmxVsro

## Screenshots

| | |
|---|---|
| **Certification Portal**<br>![Certification Portal](docs/screenshots/CertificationPortal.png) | **GlobalManager**<br>![GlobalManager](docs/screenshots/GlobalManager.png) |
| **MachineManager**<br>![MachineManager](docs/screenshots/MachineManager.png) | **MachineManager_2** (instance)<br>![MachineManager_2](docs/screenshots/MachineManager_2.png) |
| **GatewayServer**<br>![GatewayServer](docs/screenshots/GatewayServer.png) | **DownloadServer**<br>![DownloadServer](docs/screenshots/DownloadServer.png) |
| **FarmManager**<br>![FarmManager](docs/screenshots/FarmManager.png) | **SR_ShardManager**<br>![SR_ShardManager](docs/screenshots/SR_ShardManager.png) |
| **AgentServer**<br>![AgentServer](docs/screenshots/AgentServer.png) | **AgentServer_2** (instance)<br>![AgentServer_2](docs/screenshots/AgentServer_2.png) |

**SR_GameServer:** the C# port is in progress. Until it is done, the original SR_GameServer.exe
runs alongside the C# modules.

More about them: [docs/screenshots](docs/screenshots/README.md).

JmxVsro is a C# (.NET 10) port of the OpenVSRO server modules (namespaces `JmxVsro.*`). The C++
sources are in `..\OpenVSRO`. The folder layout follows the C++ tree:

| Project | C++ counterpart | Contents |
|---|---|---|
| `JMX_Library/BSNet` | `JMX_Library\BSNet` (+ parts of BSLib) | network engine: sessions, socket streams, packet security (Blowfish, count/CRC, key exchange), file transfer, task queues |
| `JMX_Library/BSLib` | `JMX_Library\BSLib\DB` | ODBC database layer (`Database`, `DBQuery`) through odbc32.dll |
| `JMX_ServerFramework/ServerFramework` | `JMX_ServerFramework\ServerFramework` | server application, main/overlap processes, certification architecture, server cords, relays, massive messages, Server.cfg, patch file transfer |
| `JMX_ServerFramework/ServerGui` | | the window of a server module (`--gui`) in WPF: the framework life cycle with the window as log receiver, log, engine counters, architecture, module pages |
| `JMX_CommonServers/DownloadServer` | `JMX_CommonServers\DownloadServer` | DownloadServer module |
| `JMX_CommonServers/FarmManager` | `JMX_CommonServers\FarmManager` | FarmManager module (UDP ping echo) |
| `JMX_CommonServers/GlobalManager` | `JMX_CommonServers\GlobalManager` | GlobalManager module: content users, service manager (SMC), punishments, billing, silk history |
| `JMX_CommonServers/MachineManager` | `JMX_CommonServers\MachineManager` | MachineManager module: starts and stops the server modules of a machine, processor and memory counters (PDH) |
| `JMX_CommonServers/GatewayServer` | `JMX_CommonServers\GatewayServer` | GatewayServer module: client version check and patching, shard list, notices, account certification (30 certifier processes), captcha (IBUV), hand-over to the AgentServer |
| `JMX_CommonServers/AgentServer` | `JMX_CommonServers\AgentServer` | AgentServer module: login tokens, client login, packet relays between clients and the game server, XTrap, traffic filter |
| `JMX_CommonServers/Tools/ServiceManager/SMC` | `JMX_CommonServers\Tools\ServiceManager` (SMC and its Plugins) | the service manager console (WinForms) with its plugins built in |
| `Tools/CertificationServer` | `tools\CertificationServer` (Rust) | the certification and billing server: `CertificationServer.exe` (console) and `CertificationPortal.exe` (WPF portal: cluster topology, sessions, billing, configuration, database) |
| `Tools/SroUi` | | the first Avalonia version of the theme; no program uses it anymore (kept for reference, can be removed) |
| `Tools/SroUi.Wpf` | | the Silkroad theme of PK2 Studio in WPF and the shared controls (frames, chart, topology, tables, log view, dialogs) of the portal and the module windows (WPF is part of the Windows Desktop runtime: no UI libraries next to the programs) |
| `Tests/JmxVsro.Tests` | | console self-test |

Ported modules so far: **DownloadServer**, **FarmManager**, **GlobalManager**, **MachineManager**, **GatewayServer**, **AgentServer**, the **SMC** console, and the **CertificationServer** with its portal.

## Build and run

```bat
dotnet build JmxVsro.slnx -c Release
dotnet run --project Tests\JmxVsro.Tests -c Release
```

The self-test returns 0 when every test passes. It covers Blowfish, messages, Server.cfg
parsing, massive messages, the private address ranges and an engine loopback. It also checks
GlobalManager helpers (wildcard match, SQL quoting, SMC records and dates) and the MachineManager
helpers (single-instance check, module path, PDH counters) and the GatewayServer helpers
(addresses, privileged ranges, login record handles, captcha failure counts, certification
parsing, login failure answers) and the AgentServer helpers (tokens, traffic filter, client
filter, 0x220A session lists, error codes) and the SMC (ServiceManager.cfg, colour codes,
CAS helpers and items, the architecture of 0xB002 and 0x2005). A smoke test creates and paints
every SMC plugin page without a connection. The loopback runs
the full security mode 3 handshake (key exchange), sends messages both ways and transfers a file. A
separate test checks the UDP ping echo.

To run DownloadServer, put `Server.cfg` next to `DownloadServer.exe`. The vSRO `Server.cfg`
works, and `Server.cfg.example` shows the lines the module reads. Start the exe. It runs as a
console application, and Ctrl+C stops it.

## Behaviour kept from the C++ version

- The wire protocol is unchanged: packet header, Blowfish, count and CRC bytes, the
  0x5000/0x9000 handshake with key exchange, and massive messages (0x600D).
- All opcodes, the certification flow (0x2001/0x6003/0xA003), server cords, state broadcasts
  (0x2005/0x6005), relays (0x6008/0xA008) and overlap jobs (0x6009/0xA009) work as in the C++
  code.
- The log lines and their levels are the same, and fatal lines go to `<date>_FatalLog.txt`.
  Startup errors go to `StartupError_<module>.txt`.
- The session close reasons and the CLOSED event parameters match.
- DownloadServer: USER_LIMIT counts accepted clients only, which is the C++ rewrite's fix of
  DL-002. Before the C++ version's fix, 0x6305 with no files made the fetch assert; here it logs
  "nothing to fetch".
- `PublicIP` in Server.cfg overrides the reported address, as in the C++ rewrite.

## Deliberate differences

- **Console mode only.** There is no server window, no monitor graphs and no
  ServerFrameworkRes.dll. Log lines go to the coloured console.
- **Managed I/O.** Sockets use .NET async I/O instead of IOCP/AcceptEx/TransmitFile. The garbage
  collector replaces the message pools and reference counts.
- **Disconnect completion.** The original completed DisconnectEx. Here the receive loop does
  that job: it keeps running after an error on an accepted socket until the socket is shut down,
  then closes the session with reason 6.
- **Handler failures.** The C++ code caught a fault in a message handler with SEH and dropped
  the session silently. Here the exception is logged ("msg handler failed ...") and the session
  is closed with reason 1.
- There is no crash dump or crash report upload, and no SO_CONNECT_TIME check of half-open
  connections.
- On non-Windows systems, named semaphores are not available, so the single-instance check is
  skipped there.
- **Public IP detection.** Adapters that are not up and 169.254.x.x link-local addresses are
  ignored. When the machine has only private addresses, the one on the adapter with the default
  gateway is used. The C++ code took the last private address, which can be a Hyper-V or VPN
  adapter. When certification fails, a second log line shows the module name and IP that were
  sent, so a wrong address is easy to spot. `PublicIP` in Server.cfg still overrides the
  detected address.
- **Message buffers (BSNet).** A `Msg` allocated a 4 KB buffer, whatever the packet's size. Its
  buffer now starts at 128 bytes and grows as the message is written (`Capacity` is still the
  4 KB limit, or the size of `AllocLargeBuffer`); a received packet gets a buffer of its size on
  the wire plus 8 spare bytes. The wire buffers `SendMsg` encodes into come from a pool and go
  back once they are in the socket's send buffer. A relay benchmark (50 encrypted loopback
  sessions, 100,000 small packets, each relayed back in a new message as the AgentServer does):
  17 KB of garbage per packet before, 0.9 KB after, about 115 garbage collections before and 5
  after, about 12% less CPU and 10% more packets a second.
- **Send pump and file streaming (BSNet).** One send loop per socket sends the buffer until it
  is empty, and moves to the thread pool after 16 sends that completed at once. An earlier version
  started each send from the previous one's completion. With a fast client (LAN, loopback) the
  sends completed at once, the calls nested once per 4 KB block, and serving large files
  overflowed the stack and killed the process. Each file block's buffer comes from a pool, and
  memory-mapped files are read and written straight from the view. Before, every block was copied
  through a new array. A load test (200–500 clients, ~1.2 GB/s over loopback) showed the effect:
  garbage went from ~2.4 GB/s to ~15 MB/s, time paused in GC from ~50% to under 1%, CPU from
  ~5.5 to ~3.7 cores, and private memory at 500 clients from 178 MB to 99 MB.
- In the certification reply, cords are listed in collection order. The C++ code listed them in
  pointer-set order. The receiving side does not depend on the order.
- Fixes taken over from the C++ OpenVSRO (github.com/OpenVSRO/OpenVSRO, up to `e404152d`):
  - The modules on the 2007 / 2008 framework (FarmManager, DownloadServer, MachineManager,
    GatewayServer) also write "`<module>` is initialized successfully", or "`<module>` failed to
    initialize its local data", to the fatal log (551a208a). The 2011 framework always did.
  - GlobalManager: the play time reset is checked once when the FarmManager connects, whatever
    the order of the cord list (cf7aafb0). An address dropped from `SK_gamebang_ip` keeps its
    capacity while it has users, and the daily visits roll over at the first login of the day,
    not at the midnight reset (0537cacb).
  - SMC: the ServerEvent log reads the event ID as a DWORD, as the ShardManager sends it; before,
    every row after the first was misread (0914499c). IPBlock's address field shows `0.0.0.0`
    (2ce66b83).
  - Up to `8e96735a` (2026-12-29):
    - One server framework for every module: the switches between the 2007, 2008 and 2011
      versions are gone (see [One framework](#one-framework)).
    - A server stops on a request of another process, `ServerUI` in Server.cfg chooses window or
      console, and the console takes `status`, `servers` and `quit`.
    - Messages a real client never sends are refused: a list of allowed opcodes per module, only
      login packets before the login (AgentServer), only 0x7001 / 0x7007 / 0x7450 from the
      character selection, no local session events from the network, and the game server's
      message filter ignores the direction bits of an opcode.
    - GatewayServer: `IBUVEnabled 0` turns the captcha off.
    - Game server: short cool times survive a skill level change, a teleport and a new login; the
      guild chest needs the guild lock when its load ends; a berserk request of an unknown kind
      is refused; the siege quest kill counts for the top attacker (GS-2332); the event daemon
      job is written as it is read (GS-872).
    - Package items with a silk price beside another price are logged (SM-020). The SMC's account
      query has its phone column (GM-006) and the user query by ID answers 0xB410 (GM-008).
    - `objectstring.ifo` may repeat a zone ID. The SMC's ModulePatch logs as the original.
    - The database scripts of `sql/` (`SQL-001` to `SQL-013`, see [sql/README.md](sql/README.md)).
  - Already in the port: the Blowfish padding of short inputs (a41ea718), the SMC index files
    loading past their first row (6969fb97) and the Replace.Certification database schema
    (a41a9ea1).

## Refactoring the modules

The modules are being reworked one by one from a line-by-line port into readable, modular C#.
The wire protocol, opcodes, log lines and states stay the same. **DownloadServer**,
**MachineManager**, **FarmManager**, **GlobalManager**, **AgentServer** and **GatewayServer** are
done (the GatewayServer's certification handlers and captcha generator moved into folders but
kept their ported code), and so are the shared **BSNet** engine and **ServerFramework** (see
[ServerFramework and BSNet layout](#serverframework-and-bsnet-layout)).

The shared framework got small additions that the refactored modules use. The ported modules
keep working unchanged:

| Addition | Purpose |
|---|---|
| `HandlePacket`, `HandleRelayedPacket`, `HandleMassive` (ServerProcessBase) | register a handler that takes only what it needs (`Msg`, `Msg` + relay ID, or `MassiveMsg`) instead of the four-argument C++ signature |
| `CanAcceptSession(sessionId)` (ServerProcessMain) | a hook to refuse an accepted session before its handshake, so modules no longer re-read the CONNECTED event |
| `Log.Notify`, `Log.Warning`, `Log.Fatal` and the `*Flags` constants | named log levels instead of `Log.Printf(0x2000000, ...)` |
| `PostToProcess(action)` (ServerProcessBase) | runs an action on the process's own thread (internal message 0x20F0, never on the wire). Slow work runs on a worker and hands its result back this way, so the main thread is never blocked |
| `RequestPatchDataIfGlobalManager(cord, peer)` (ServerProcessMain) | the patch data reset of the modules that serve patch files (DownloadServer, FarmManager): when the cord to the GlobalManager comes up, the data is dropped and asked for again with 0x6306. It was copied in both modules |

### DownloadServer layout

| File | Role |
|---|---|
| `Program.cs` | entry point: console, or the window with `--gui` |
| `DownloadServerApp.cs` | the module: engine settings, task registration, going in service |
| `DownloadServerOptions.cs` | the Server.cfg settings (`USER_LIMIT`) as a typed record |
| `DownloadServerMainProcess.cs` | the main process: session limit, patch relay, patch done |
| `DownloadServerStatus.cs` | a read-only snapshot for the window |
| `Clients/ClientSessionLimiter.cs` | counts accepted sessions and enforces the limit (no engine needed, unit tested) |
| `Patches/PatchMessages.cs` | the opcodes, readers and builders of 0x6305 / 0xA305 / 0x6306 / 0xA306 / 0x6308 / 0xA309 (unit tested) |
| `Gui/DownloadsPage.cs` | the Downloads page; it reads only the status snapshot |

Behaviour changes of the refactor, all outside the wire protocol:

- Accepted sessions are always counted, so the window shows the client count without a
  `USER_LIMIT` as well. The limit is enforced only with one.
- `USER_LIMIT` is read when the tasks are registered, so it applies from the first accepted
  session. The original applied it only after the 0x200C step, a moment after the listener was up.
- A patch relay that cannot start (a path too long, or the engine refuses the file) is logged
  as `cannot start patch relay : ...`. The original ignored it.

### MachineManager layout

| File | Role |
|---|---|
| `Program.cs` | entry point: console, or the window with `--gui` |
| `MachineManagerApp.cs` | the module: engine settings, task registration, going in service, the counters' lifetime |
| `MachineManagerOptions.cs` | the Server.cfg settings (`ShutdownProcessTimeout`) as a typed record |
| `MachineManagerMainProcess.cs` | the main process: the 0x6301 / 0x6302 / 0x6304 handlers only |
| `Processes/ModuleProcessManager.cs` | finds, starts and stops module programs (path, semaphore check, WM_CLOSE, terminate) |
| `Processes/ModuleOperationQueue.cs` | runs start and stop operations one at a time on a worker thread |
| `Performance/PerformanceSampler.cs` | the PDH counters with their last 20 samples |
| `Performance/SystemLoadMeter.cs` | the window's own load meter |
| `Protocol/MachineMessages.cs` | the opcodes, error codes and answers |
| `Interop/NativeMethods.cs` | the Windows functions (source-generated `LibraryImport`, Unicode entry points) |
| `Gui/MachinePage.cs` | the Machine page |

Behaviour changes of the refactor, all outside the wire protocol:

- **The main thread no longer waits for a module to stop.** The original stopped a module on its
  main thread: up to twice `ShutdownProcessTimeout` (30 s by default) without handling any
  other message, the GlobalManager's 0x6304 polls included. Start and stop now run on a worker,
  one at a time and in the order requested, and the answer is sent when they finish. A live test
  answered a 0x6304 sent right behind a 0x6302 at once, and the 0x6302 two seconds later.
- The module window's Start and Stop go through the same queue, so they cannot overlap with a
  GlobalManager request.
- The running check only opens the module's semaphore. The original created it for a moment,
  so a module that started at that moment could exit as "already running".
- The PDH counters are added with their English names (`PdhAddEnglishCounter`), so they also
  work on a non-English Windows. The original sent zeros there.
- `ShutdownProcessTimeout` is read once at start instead of on every stop.
- The window reads the process list once per refresh. Before, it read it once per module:
  with 10 modules about 45 ms of CPU a second, now about 6 ms.

### FarmManager layout

| File | Role |
|---|---|
| `Program.cs` | entry point: console, or the window with `--gui` |
| `FarmManagerApp.cs` | the module: engine settings, task registration, going in service |
| `FarmManagerMainProcess.cs` | the main process: the UDP ping service and the patch data reset |
| `FarmOverview.cs` | a snapshot of the farm, its shards and its modules with their routes |
| `Gui/FarmPage.cs` | the Farm page; it reads only the snapshot and the ping counters |

Changes of the refactor, all outside the wire protocol. Most are in the UDP ping service
(`BSNet/UdpPing.cs`), which the GatewayServer uses as well:

- **A ping allocates nothing.** The original allocated two address objects per ping, cleared
  its 4 KB buffer before every receive, and asked for the local time on every answer. A
  benchmark of 200,000 pings over loopback: 217 bytes of garbage per ping before, 0 after (no
  garbage collection during the run). Throughput stays about 43,000 pings a second, bound by the
  socket calls.
- **An oversized datagram no longer stops the service.** A datagram above 4 KB ended the receive
  thread for good, and the clients' pings went unanswered from then on. It is ignored now, like
  an ICMP "port unreachable" was before. Other unexpected socket errors still end the thread.
- A request shorter than 16 bytes is still answered with zeros for its missing timestamp
  bytes, as before.
- The window's last client and time are built only when the window reads them.

### AgentServer layout

| File | Role |
|---|---|
| `Program.cs`, `AgentServerApp.cs` | entry point; the module: engine settings, task registration, XTrap start, the traffic filter report |
| `AgentMainProcess.cs` | the client filter, the user → game server relay (every client packet), relay failures, lost cords and sessions, the XTrap pass |
| `AgentMainProcess.Login.cs` | the login: the GatewayServer's token, the client's 0x6103, the GlobalManager and game server answers |
| `AgentMainProcess.Relay.cs` | the game server → client relays (0x2209, 0x220A, 0x220F / 0x220E) |
| `AgentMainProcess.Management.cs` | kicks, moves to another body, bans, billing notices |
| `Protocol/AgentProtocol.cs` | the opcodes, login errors, the client filter rules, answers |
| `Tokens/LoginTokenStore.cs` | the login tokens (10 s, used up by the first attempt) |
| `Users/AgentUser.cs`, `AgentUserRegistry.cs` | the users by session with an index by JID, the traffic filter |
| `XTrap/XTrapModule.cs` | XTrap4Server.dll, an object of the main process instead of static state |
| `Gui/AgentPage.cs` | the Agent page |

Changes of the refactor, all outside the wire protocol:

- Users are found by session in a hash map (every client packet does that) and by JID in an
  index (bans and billing notices scanned all users before).
- The window rebuilds its user list only after a login, logout or move, and shows the packets
  relayed to the clients.
- The traffic filter is read when the tasks are registered (its report is still logged after the
  certification). The Korean log texts are decoded once. An XTrap answer is copied on the stack.
- A replay of five client scenarios (wrong content, unknown token, a game packet and an XTrap
  answer before the login, a server opcode from a client) against the build before the refactor
  and after it gave the same answers, the same closed sessions and the same server log.

### GatewayServer layout

| File | Role |
|---|---|
| `Program.cs`, `GatewayServerApp.cs` | entry point; the module: engine settings, the databases, module versions, the captcha settings |
| `GatewayMainProcess.cs` | life cycle, the UDP ping service, relay failures and sessions |
| `GatewayMainProcess.Client.cs` | version check, shard list, notices, FarmManagers, the login request |
| `GatewayMainProcess.Login.cs` | the answers along a login (GlobalManager, validation, AgentServer hand-over) |
| `GatewayMainProcess.Captcha.cs` | the captcha image and the typed code |
| `GatewayMainProcess.Servers.cs` | shard user counts, module versions, notice reload, patch preparation, shard service types |
| `Protocol/GatewayProtocol.cs` | the opcodes, the refusal codes of the version check and the login, the answers |
| `Certification/` | the login record (`CertifyParam`), the 30 certifier processes, the certification handler of every division |
| `Captcha/`, `Shards/`, `Notices/`, `Data/` | the captcha process, the shard list, the notices, the shared data and the privileged addresses |
| `Gui/GatewayPage.cs` | the Gateway page |

Changes of the refactor, all outside the wire protocol:

- **Privileged addresses are kept as ranges** (sorted, merged, binary search). The original put
  every address of every _PrivilegedIP range into a set. With a /16 and a /12 range (1.1 million
  addresses) the set kept 21 MB; the ranges keep a few bytes, and a million lookups take 8 ms
  instead of 41 ms.
- The refusal codes have names (`VersionRefusal`, `LoginRefusal`); the always-false
  "client requests blocked" switch of the original is gone.
- A replay of eight client requests (version checks, shard list, notices, FarmManagers, a login
  to an unknown shard, a captcha answer without a captcha) against the build before the refactor
  and after it gave the same answers and the same server log.
- The certification handlers (`CertifyDB`), the certifier jobs and the captcha process moved into
  folders but keep their ported code for now.

### GlobalManager layout

| File | Role |
|---|---|
| `Program.cs` | entry point: console, or the window with `--gui` |
| `GlobalManagerApp.cs` | the module: task registration, opening the databases, the startup sequence |
| `GlobalManagerOptions.cs` | the Server.cfg settings (per-address limit, DB connections, validation policies) |
| `GlobalManagerMainProcess.cs` | the main process: life cycle, handler table, cords, the shared helpers |
| `GlobalManagerMainProcess.Users.cs` | logins, logouts, login checks, failed validations |
| `GlobalManagerMainProcess.Shards.cs` | character names and changes, punishment queries, broadcasts, module versions, silk history |
| `GlobalManagerMainProcess.Billing.cs` | billing requests |
| `GlobalManagerMainProcess.Timers.cs` | the periodic work and the daily play time reset |
| `Protocol/GlobalOpcodes.cs` | the opcodes by name |
| `Users/ContentUserRegistry.cs`, `ContentUser.cs`, `FranchiseAddressQuery.cs` | the logged-in users, the per-address limits, the franchise addresses |
| `Punishments/PunishmentManager.cs` | the account blocks |
| `Validation/ValidationFailureTracker.cs` | the counts of failed logins, IBUV and MOTP checks |
| `Billing/` | `IBillingManager` with the dummy and the standard billing server (connection, protocol, packet, the Alphega libraries) |
| `Jobs/` | the database jobs by topic (characters, shards and web silk, play time); `Jobs/Smc/` the jobs of the SMC (module versions and patches, queries, punishments, articles, the audit log) |
| `Slave/GlobalManagerSlave.cs`, `SilkQueries.cs`, `IPCountryTable.cs` | the slave thread: silk history, IP statistics with its country table, the silk poll |
| `Data/GmDB.cs`, `Util/GmUtil.cs` | the database connections and shared helpers |
| `Gui/UsersPage.cs`, `Gui/ServicePage.cs` | the window pages |
| `Smc/ServiceManager.cs` + `.Login` / `.Bodies` / `.Shards` / `.Users` / `.Admin` / `.Patch` | the SMC side: the requests of the service manager consoles, split by topic. It gets the main process passed in |
| `Smc/SmcTypes.cs` | SMC consoles, relay contexts, the patch state, the SMC account record |

Behaviour changes of the refactor, all outside the wire protocol:

- **Shard user counts are kept up to date** as users log in and out. The original counted every
  online user again every second for the GatewayServers' 0x6105. A benchmark with 30,000 users
  and 10 shards: about 0.012 ms per tick instead of 1.4 ms.
- **Addresses without users are dropped.** The original kept an entry for every client address
  it had ever seen, so its memory grew with every new address. After 200,000 logins and logouts
  from different addresses the benchmark kept 17.9 MB instead of 52 MB. The window's "Addresses"
  count now means addresses in use. Logins and logouts are also about twice as fast (hash maps
  instead of sorted maps).
- **The slave thread sleeps** until a job arrives or the silk poll is due. The original woke it
  up every millisecond. Idle, the GlobalManager's thread wake-ups went from about 88 to 21 a
  second and its CPU use halved (0.47% to 0.23% of a core). The two silk poll queries are decoded
  once instead of on every poll.
- **Billing server packets are handled on the main thread.** The original handled them on the
  billing library's worker, which changed users and sent relays at the same time as the main
  thread did.
- The log line about a user in an unknown shard is written once at login, not once a second.
  The shard counts are written into the certification data from the start (0 until the first
  login).
- Lists whose order the peers see (the SMC user query, the billing user list, the IP statistics)
  keep the original order. The unused `OverlapJobCustomLoginJob` (never created in the original
  either) is gone.
- **The SMC side (phase 2)** got its dependencies passed in (the main process with the users
  and punishments); the static bridge `GlobalManagerMainProcess.Current` of phase 1 is gone. The
  relayed requests carry a `RelayContext` (SMC, body, value) instead of an unnamed parameter
  struct, and the patch upload and preparation are objects of their own. A replay of 28 SMC
  requests against the original port and the refactored build gave the same answers, byte for
  byte.
- The module window reads the SMC consoles and the patch state as copies taken under a lock.
  Before, it copied the service manager's maps while the main thread could change them.
- The IP country table belongs to the slave thread and finds an address with hash lookups
  instead of sorted maps. The unused CAS chat code (never called in the original) is gone.
- The SMC's own database calls (login, security descriptions, SMC accounts, shard service
  types) still run on the main thread, as in the original. Moving them off it needs the
  database connections to be safe for that first.

### ServerFramework and BSNet layout

The shared engine (`JMX_Library/BSNet`) and server framework
(`JMX_ServerFramework/ServerFramework`) are split by topic. Namespaces did not change.

| Folder / file | Role |
|---|---|
| `BSNet/Engine/NetEngine.cs` + `.Connections` / `.Sessions` | the engine: setup and tasks; connect, listen, keep-alive targets; operations on a session by ID |
| `BSNet/Engine/KeepAliveList.cs`, `Maintainer.cs`, `NetEngineConfig.cs` | the connections kept up, the housekeeping worker, the settings |
| `BSNet/Stream/SockStream.cs` + `.Handshake` / `.Send` / `.Receive` / `.Files` | one TCP stream: setup and close; the 0x5000 handshake (client and server side in separate methods); encoding, queue and send pump; framing and decoding; file streaming |
| `BSNet/Sessions/` | `Session`, `SessionTable`, `IdPool` |
| `BSNet/Tasks/` | `ProcessTask`, `MsgQueue`, `ServiceObject`, and `TaskRegistry` (the tasks of an engine) |
| `BSNet/NetEngineLog.cs` | the log receiver and `LogFlags` (`Notify`, `Warning`, `Fatal`, `FatalToFile`), shared by the engine and the framework |
| `ServerFramework/App/` | `ServerApp` (life cycle) + `.Run` (startup, single instance, control loop), `Log` and the control queue, `ServerGlobals`, `ServerConfig`, `PublicAddress` |
| `ServerFramework/Architecture/` | `ServerArchitecture` (the certified architecture: records, indexes, route table, notify targets) + `.Routes`; `ServerArch` (the process's architecture and its operations) + `.Cords` / `.Certification`; the packed records; `CertData` |
| `ServerFramework/Process/` | `ServerProcessBase` + `.Timers` / `.Relay`, `ServerProcessOverlap`, `ServerProcessMain` + `.Certification` / `.Status` / `.Sessions` / `.Massive` / `.Files`, `MsgHandlerTable`, the overlap jobs |
| `ServerFramework/Protocol/` | `FrameworkOpcodes` (every framework opcode by name, with `RelayResult` and `ServerState`), `FrameworkMessages` (the messages built in more than one place), `MassiveMsg` |
| `ServerFramework/Files/` | `FileTransMgr`, `ModuleVersion` |

Changes, all outside the wire protocol:

- **The architecture is one object.** `ServerArchitecture.Build` links the records of the
  certification answer, builds the indexes and the route table and finds the notify targets.
  `ServerArch.Current` is the one in use (null before certification). This replaces ten public
  static lists and maps that any code could change. The lists (`ServerArch.Bodies`, `.Shards`,
  ...) are now read-only. `NotifyBodies` and `NotifySessions` throw before certification instead
  of silently collecting entries. The window reads `Current` once, so it always sees one
  consistent architecture. The route table is a depth-first search with a visited set; it picks
  the same routes as before.
- **Handlers by opcode** use a two-level table: 256 entries per opcode range that has handlers,
  instead of a 65,536-entry array per process (256–512 KB each).
- The framework handlers have names instead of `OnMsg_6008`-style ones, and the packet and
  massive versions of the relay handlers share their code. Modules override typed hooks:
  `OnSessionCreated(sessionId, role)` and `OnSessionLost(sessionId, reason)` replace the
  four-argument event handlers, so the GatewayServer no longer reads the event's bytes itself.
- When a cord is lost, its relays are taken out of the job table first and then failed, so
  `OnRelayFailed` no longer runs while the table is locked.
- **Log lines go to the control loop as text.** Before, each line was packed into a network
  message (encoded to the system code page and decoded again). Lines now keep characters outside
  the code page in the window and on the console. The fatal log file is still written in the
  code page.
- **Each engine has its own task registry.** Before, one process-wide registry was shared by
  every engine, so a test client and a server in one process could see each other's tasks.
- **Fewer allocations per packet.** Queued packets are structs. Message fields are written
  straight into the buffer (strings too, with no temporary array). A received packet gets a
  buffer of exactly its size. The key exchange makes no arrays. A relay benchmark (50 sessions,
  100,000 small packets with Blowfish and count/CRC, Release builds of the engine before and
  after) went from 896 to 696 bytes allocated per relayed packet, with the same throughput and
  CPU time.
- **Fix:** file blocks are sent in pooled arrays, and their count and CRC header bytes were left
  as the array held them. They are now zero, as in the original. A block whose read fails gives
  its array back.
- At idle, with the same certification topology, the GatewayServer's private memory went from
  22.5 to 14.6 MB, the GlobalManager's from 13.9 to 13.1 MB and the DownloadServer's from 12.2 to
  11.7 MB. Idle CPU stayed at the timer resolution (about 1–2 ms a second).
- A replay against the builds before and after this refactor gave the same answers and the same
  log lines for all six modules: SMC requests to the GlobalManager, client scenarios for the
  AgentServer and the GatewayServer, and the startup and certification of the DownloadServer,
  MachineManager and FarmManager.
- Not reworked yet: `ServerConfig` (the Server.cfg tokenizer), `FileTransMgr`, `ModuleVersion`,
  `CertData`, `MassiveMsg` and the database layer (`BSLib`). They only moved into folders.

## One framework

The original modules were built on different versions of the framework (2007 for the FarmManager,
2008 for the DownloadServer, MachineManager and GatewayServer, 2011 for the others). The C++ rewrite
now uses the newest one for every module, and so does the port: `ServerGlobals.FrameworkVersion`,
`Framework2007` and `Framework2011` are gone. For the older modules this means that

- the single-instance semaphore of every module is `Global\<name>`;
- every log line follows the 2011 rules (names, colours, the fatal log);
- a second session for a cord, and the bodies of a closed cord, are handled in the same way in the
  FarmManager as in the other modules (FM-001 and FM-002 no longer apply).

The FarmManager's UDP ping echo keeps its port 15850 (15851 is the port of the others).

**Stopping a server.** Every server listens to the event `Global\OpenVSRO.Stop.<process ID>`
(`ServerStop`), the name the C++ rewrite uses, so the MachineManager of either side can stop the
servers of the other. In a console, `quit`, `exit` or `stop` does the same as Ctrl+C.

**Window or console.** `ServerUI "window"` or `ServerUI "console"` in the `common` block or the
module's block of Server.cfg. `--gui` / `-window` on the command line come first. The default is
still the console (the C++ servers open their window by default).

## GlobalManager

GlobalManager runs with security mode 3. It has two tasks: the main process (`CGlobalManagerMainProcess`) and the slave
(0x01000014), which loads the silk history. The service manager (`ServiceManagerProcess`) answers
the SMC.

Configuration:

- `Server.cfg`: see `Server.cfg.example`. The module block can set `MaxUserForNonePCBangIP`,
  `AccountDBConfig`, `SilkDBConfig` and the user validation keys (`AutomatedPunisher`,
  `Login`/`IBUV`/`MOTP` + `FailureTolerance`, `FailureBlockTimeMin`, `PunishmentGuide`,
  `PunishmentDescription`).
- `billing.ini`: see `billing.ini.example`. Without the file the dummy billing manager is used.
  Type 1 (standard billing) loads the 32-bit COM DLLs AlphegaNet.dll and AlphegaTimer.dll, so it
  only works in an x86 build (`dotnet build -r win-x86`). In an x64 build the load fails and is
  logged.
- The division database comes from the certification data. ODBC is used through odbc32.dll, so
  the module runs on Windows only.

Differences from the original:

- **SQL quoting.** Texts from the SMC and the other servers go into the SQL text with their
  quotes doubled. The original inserted most of them as they were, so a quote broke the
  statement (or changed it).
- **Account DB password.** For division 2 the original inserted a password compiled into the
  binary after `PWD=;` of `AccountDBConfig`. That password is not part of the source. Here it is
  empty, so put the full connection string in `AccountDBConfig`.
- **Relay contexts.** The original passed a pointer to the relay parameter as the relay's
  context. Here the parameter is kept in a table, and the context is its handle.
- **Asserts.** Where the original asserted and then went on with a NULL pointer (an SMC request
  without login, an answer without context), the request is dropped.
- **Timers.** The process timer table is locked, because GlobalManager registers its punishment
  timer from the overlap task.
- The monitor graph counters are not ported.

## MachineManager

MachineManager runs with security mode 3. Put it in the folder of the
server executables: it starts a module as `<its own directory>\<module name>.exe`, with that
directory as the current directory.

- 0x6301 {module ID} (re)starts a module, and 0x6302 stops it. The answers are 0xA301 / 0xA302
  {1} or {2, error}: 1 unknown module, 2 the process failed (or is not running), 3 not certified
  yet.
- A module counts as running when its single-instance semaphore exists, as `<name>` or
  `Global\<name>`. The original looked at the first only and did not see the 2011 modules.
- Stopping sets the module's stop event and waits up to 120 s for the exit (or
  `ShutdownProcessTimeout` ms, when Server.cfg has it). A server without the event, such as an
  original one, gets WM_CLOSE to its window (class and title = module name) and 15 s. A process
  that has not exited by then is terminated (MM-003 of the C++ rewrite).
- A module starts in its own console window.
- 0x6304 answers {1, processor (value, min, max, mean), memory (value, min, max, mean)} from PDH
  (`\Processor(_Total)\% Processor Time`, `\Memory\Committed Bytes`, the last 20 samples). The
  values are read as 64-bit (`PDH_FMT_LARGE`) and limited to the int range of the 0x6304 fields
  (MM-006). The original read them as 32-bit, so committed bytes above 2 GB came back as
  -2147483648. The counters are added by their English names, so they work on every Windows
  language (the original used the localized names and sent zeros on a non-English Windows).

## GatewayServer

GatewayServer runs with security mode 3 (engine flags 0x13, 100 pending
accepts). It is the server the game client logs in through:

- 0x6100 checks the client version against `_ModuleVersion` and `LastFullVersion_<module>` and
  sends a patch (download server address, port, latest version, files) when needed. 0x6101
  sends the farms and shards, 0x6104 the notices (`_GetArticleData`), 0x6106 the FarmManager
  addresses.
- 0x6102 (login) is certified by one of 30 certifier processes (round-robin), each with its own
  ODBC connection. The handler depends on the division (`_CertifyTB_User`, `_CertifyUser`, or the
  Yahoo / Joymax web logins of the publishers that used them). Then the login goes through the
  GlobalManager (0x6200 / 0xA203) to an AgentServer of the shard.
- Accounts the GlobalManager marks for it get a captcha (IBUV): the IBUV process keeps
  `IBUVQueueReserveCount` images ready, the client gets 0x2322 and answers with 0x6323.
  With `IBUVEnabled 0` no login gets one, and neither `ImageTrans.dll` nor `IBUVCharacterSet` is
  needed.
- A client may send only 0x6100, 0x6101, 0x6102, 0x6104, 0x6106 and 0x6323. Another opcode closes
  its session (logged with `[Whitelist]`).

Configuration: see `Server.cfg.example`. `IBUVCharacterSet` is required. The 64-bit
`ImageTrans.dll` that comes with it must be next to `GatewayServer.exe` or in the working directory.

Differences from the original:

- **64-bit.** `GatewayServer.exe` is a 64-bit program and loads the 64-bit `ImageTrans.dll` of the
  C++ rewrite (`Native\ImageTrans.dll`, from its release v0.0.36). It is copied next to the exe on
  build and publish. The original vSRO DLL is 32-bit and does not load. The images are the same in
  size, format and look. A 32-bit build (`-r win-x86`) still works with the original DLL.
- **Login contexts.** The original passed the address of a login record as the context of its
  relays and captcha requests. Here a record gets a handle, and an answer that arrives after the
  record was released is dropped. Before, it used freed memory.
- **Records released.** A login whose relay of the grant request (0x6200) fails now gets
  0xA102 {2, 6}. The original only logged it, and the client waited. A record left behind by a
  wrong-password answer that keeps the session open, or by a session lost while it waited for
  its captcha answer, is released.
- **SQL quoting.** The account name and the typed password go into the SQL text with their
  quotes doubled, as in the C++ rewrite.
- **Passwords stay out of the log.** A database error writes the failed query to the log. The
  login queries contain the typed password, so their text is left out (`DBQuery.HideQueryText`).
  The C++ rewrite logs them.
- **_CertifyUser key and account DB password.** The original compiled both into its binary, and
  neither is part of the source. The publisher key comes from `CertifyUserKey` in Server.cfg
  (letters and digits). The division 2 account DB password is empty.
- **Web certification.** The Yahoo and Joymax logins use HttpClient instead of WinINet. Their
  log lines carry the account name only, not the password. The URLs are those of the original,
  and those services no longer exist.
- **Captcha.** Codes use `Random.Shared`. The client's answer is decoded with code page 1258, as
  in the original. The block count of an address can expire after `IBUVFailureIPExpirySeconds`,
  as in the C++ rewrite. The original's second privileged address set, which no query fills, is
  not ported.
- Failed asserts are logged. The original's missing-`IBUVCharacterSet` message box is not shown:
  the text goes to the log. The monitor graph counters are not ported.

## AgentServer

AgentServer runs with security mode 2 (engine flags 0x13, 100
pending accepts). It is the server a game client plays through:

- 0x6203 (relayed from the GatewayServer) stores a login token and answers 0xA203 with its ID.
  The token is used up by the first 0x6103 login and dropped after 10 s.
- 0x6103 checks the token (address, account and password, case-sensitive), registers the user
  and logs it in at the GlobalManager (0x6201 / 0xA201) and the game server (0x6204 / 0xA204).
- A user's packets go to its target body with the JID appended. The game server reaches the
  clients with 0x2209, 0x220A and 0x220F + 0x220E. 0x6207 / 0x6208 move a user to another body.
- While in service, a session without a server cord may send only the login packets and plain
  client opcodes. The optional traffic filter (`traffic_filter_*` in Server.cfg) closes users
  that send too much.
- Before its login a client may send the login packets only. In the character selection only the
  lobby messages (0x7001, 0x7007, 0x7450) reach the shard manager.
- XTrap: off. `AgentServer.exe` is 64-bit and cannot load the 32-bit `XTrap4Server.dll`, so
  XTrap is deactivated at the start (logged) and the server runs on. The code stays: a 32-bit
  build (`-r win-x86`) reads `XTrap4Server.dll` and `map1.cs3` / `map2.cs3` from the working
  directory or the folder of the exe and challenges every user (0x2113) every three minutes.

Configuration: see `Server.cfg.example`.

Differences from the original:

- **64-bit, no XTrap.** `AgentServer.exe` was an x86 launcher for the 32-bit `XTrap4Server.dll`.
  That held it to 2 GB of address space, and with 800 players in one town it ran out of memory
  (`OutOfMemoryException` in the 0x220A relay, the game server cord dropped). It is 64-bit now
  and XTrap is dropped. The assembly stays AnyCPU.
- **XTrap detection is a Server.cfg option, off by default.** By default the AgentServer behaves
  like the patched AgentServer.exe of the vSRO files: XTrap starts and challenges the clients,
  but its results are ignored and refused client packets are not reported. With
  `xtrap_detection service_on` in the AgentServer block it behaves like the original Joymax
  AgentServer: a user XTrap reports is logged ("[For Xtrap] Hack Detect!!") and disconnected, and
  refused client packets are reported ("WARNING!! A SUSPECT DETECTED!!!"). The C++ rewrite makes
  this a build option (`AGENT_XTRAP_DETECTION_OFF`); an earlier C# build defaulted to the
  original and disconnected the players of a client without XTrap. The action for a detected
  user is reconstructed (see the C++ rewrite's README).
- **Login IP check is a Server.cfg option, on by default.** A client must connect to the
  AgentServer from the address it logged in from at the Gateway (the address in its token), as
  in the original. `login_ip_check off` in the AgentServer block (or an instance block such as
  `AgentServer_2`) drops that comparison. That is for tests only: a client on a server PC that
  has several addresses reaches a second AgentServer from another of the PC's addresses, and
  is refused (C9 in the client). Players with one address always pass the check.
- **Deactivated XTrap.** Without the DLL the session start, the challenges and the answers are
  skipped. The original called the missing procedures and crashed on the first login.
- **Move request contexts.** The original passed the address of a move request (0x6207) as the
  relay context. Here a handle is used, and an answer without a request is dropped.
- **Short packets.** A 0x220A whose session list is longer than the packet is dropped (the
  original read outside the packet). A client packet that fills the message buffer gets a
  larger buffer before the JID is appended.
- AS-005 of the C++ rewrite: a login without a peer address is refused with {2, 3}.
- The monitor graphs (UserCount, TokenCount, MsgSentCount, MsgSentBytes) are not ported. The
  sent-message counters are kept in `AgentMainProcess.MsgSentCount` / `MsgSentBytes`.

## SMC (ServiceManager console)

`JMX_CommonServers/Tools/ServiceManager/SMC` is the service manager console: a WinForms program
that logs in at the division manager (the GlobalManager of `ServiceManager.cfg`) and shows one
tab per tool. The protocol is the original's: login 0x7001 / 0xB001, architecture 0xB002,
states 0x2005, user counts 0x7204 / 0xB204, keep-alive 0x2002, massive messages 0x600D, and
0x7203 / 0xB203 to reach a shard manager or another body.

To run it, copy `ServiceManager.cfg` from the vSRO SMC folder (or `ServiceManager.cfg.example`)
next to `SMC.exe` or into the working folder. Plugins that read game reference data
(`SR_GameRefData\*.txt`) or write files (`SMC_ServerControl.cfg`, `SMC_Punishment.cfg`,
`ConcurrentUser_[date].txt`) use the working folder, as the original did, so start SMC from a
folder that has them (the vSRO SMC folder works).

The plugins are built in. A tab is shown when the user's security group has
`SMC_Plugin_<name>`, as the original loaded `SMPlugins\<name>.dll`:

| Plugin | What it does |
|---|---|
| CAS | Customer Assistance Service: GM call waiting list, taking charge and processing, direct GM calls with a chat dialog, search, GM call search, statistics |
| ConcurrentUserLog | the concurrent user log of the division DB per shard, per hour, day, week or month |
| IPBlock | the page of the original, which is a shell (it sends nothing) |
| ModulePatch | module versions and patch files: compress, upload and register patches |
| Notice | the notices ("articles") the GatewayServer shows at login |
| Security | console users and security groups |
| ServerControl | the server architecture as figures: states, response times, cords, machine load; launch, shutdown and service start/stop; shard service type, name and user limit; alarm window |
| SR_Notice | game notices of a shard |
| SR_Scheduler | the shard schedules |
| SR_Statistics | game statistics |
| SR_UserData | a user's account, characters, items, skills and masteries, guild, training camp, quests, pets, trijob ranking and siege fortresses (read only) |
| SR_UserEdit | edits a character's position, name, stats, PK, timed jobs, occupation and nick, items and gold, guild, guild items and member nicks, training camp and members |
| SR_UserLog | SM, game, siege and server event logs, item history |
| SR_UserPunishment | user list and punishments, punishment mails |
| UserControl | the users logged in to the game, and a ban |
| UserStatistics | user count graphs |

`SR_UserBlock.dll` of the vSRO SMC folder has no source in OpenVSRO and is not ported.

Differences from the original:

- **One program.** The plugins are compiled into `SMC.exe` instead of loaded from
  `SMPlugins\*.dll`. The original refused to start without the argument `1`
  (SMCUpdater.exe passes it); the port starts without it.
- **x86 launcher.** `VerData.dll` (ModulePatch) and `MailSender.dll` (SR_UserPunishment) are
  32-bit DLLs, so `SMC.exe` is an x86 launcher. The assembly stays AnyCPU. Without `VerData.dll`
  ModulePatch fails to start and the console goes on without its tab, as the original did with
  a plugin whose creation failed.
- **0xB203.** Every plugin reads a relayed answer from its start (the original's plugins shared
  one read position). As in the original, the console then logs it as unhandled.
- **ServerControl.**
  - The automatic service start (`ApplyAutoStartService 1`) is checked by the view's 500 ms
    timer instead of while painting.
  - During the shutdown waits (4 s after the agent servers, 60 s for the game servers to save)
    the console keeps handling messages; the right-click menus are off, as the original
    filtered right clicks.
  - A body state the original has no icon for (8, closed) is drawn with the offline icon (the
    original read past its icon table).
  - `SMC_ServerControl.cfg` keeps the original's binary layout (version 2), so the vSRO file
    can be used.
- **CAS.** Texts longer than the original's record fields are cut to them.
- **SR_UserData.**
  - The C++ `LoadRefDataIndex` lacks the braces of its `if (!bFound)` test and stops after
    the first file part, so the reference data never loaded; the port loads it as intended.
  - Pages that did not check for an unknown shard log "Cannot found shard : %d" instead of
    crashing.
  - After a failed reference data load the original reloaded on every row of an answer; the
    port retries once per answer or page action.
  - The fixes of the C++ rewrite are kept: popup menus act only on a chosen command, a failed
    skill lookup leaves an empty text, pet experience is 64-bit, "Query By NickName" comes
    back on with the answer, and a new user query drops the earlier rows.
  - Dialogs the plugin never creates are not ported; buttons that have no handler in the
    original ("Query By JID", the copy buttons, the siege fortress introduction) are shown
    and do nothing.
- **SR_UserEdit.**
  - The C++ `LoadRefDataList` lacks braces and returns after the first file name, so
    ItemData, CharacterData and SkillData never loaded; the port loads every listed file.
  - As in the original, a failed reference data load is retried (and logged) on every later
    lookup, which can make item lists slow when a file is missing.
  - A broken reference row fails its file instead of the original's assertion dialog.
  - Char Pos., Occupation and Guild refuse an unknown shard with a warning (the original
    crashed). A creator name longer than 16 bytes is cut (the original crashed).
  - The client InstallPath is read from the 32-bit registry view without writing to the
    registry (the original created and deleted a test key). Reading gmwpfort.dat stops at its
    end.
  - Guild Member Nick and TrainingCampMember drop the earlier rows on a new query.
  - Kept from the original: the item picker keeps item IDs as 16-bit values, and a cooldown
    timed job other than 100 is stored and removed as job 200.
  - Dialogs the plugin never creates (BatchProcess, collection book, expert info, security
    option, the old occupation page) are not ported.
- **SR_UserLog.** The cash log page is not ported: the original never shows it.
- **SR_UserPunishment.** The unused CSV template list is not ported.

## CertificationServer and the Certification Portal

`Tools/CertificationServer` ports `tools\CertificationServer` of the C++ repository (written in
Rust there, a drop-in for the community tool Replace.Certification.exe). It reads the same
`Certification.xml`, certifies the GlobalManager and the MachineManagers, hands out the
certification tables, and serves the billing pages the game servers call.

| Project | Output | Contents |
|---|---|---|
| `Core` | `JmxVsro.Certification.dll` | configuration, certification tables and packed records, module sessions (BSNet security), massive messages, billing pages, silk hash key, ODBC client, logging, the host |
| `Server` | `CertificationServer.exe` | console server, same arguments as the Rust tool |
| `Portal` | `CertificationPortal.exe` | the same server with a portal UI in the Silkroad theme of PK2 Studio |

```bat
CertificationServer.exe                       (Config\Certification.xml next to the exe)
CertificationServer.exe D:\srv\Config\Certification.xml
CertificationServer.exe <config> --check      (load the tables, print a summary, exit)

CertificationPortal.exe [Certification.xml] [--no-start]
CertificationPortal.exe --demo                (sample topology, no database, 127.0.0.1 on a free port)
```

The configuration is looked up as in the Rust tool: the path given, then
`<exe dir>\Config\Certification.xml`, `<exe dir>\Certification.xml`, then the same two in the
current directory. `Tools\CertificationServer\Certification.example.xml` is copied to
`Config\` of both programs. Log lines have the NLog layout of Replace.Certification; Warn and
above also go to `<exe dir>\logs\<logger>_<date>.log`.

The portal has five pages (Ctrl+1 to Ctrl+5):

- **Cluster control.** A live chart (bodies running, cords established, sessions, one sample a
  second for four minutes). The server bodies are drawn as a tree from the certification body
  (each body under its certifier), with the cords coloured by state. Click a node for its
  machine, place, state and cord, and to launch its module: *Browse* chooses the executable
  (and arguments), *Start*, *Stop* (window asked to close, the process ended after 5 s) and
  *Hide*/*Show* its window. *Start all* starts the chosen executables parents first, two
  seconds apart; *Stop all* and *Hide all* act only on processes the portal started. *Start
  SMC* starts the ServiceManager console in its own folder; its location and arguments (default
  `1`, which the vSRO SMC.exe needs) are chosen the first time or with *Setting ▸ SMC location*. A module
  that already runs is shown as "running, not started here" and left alone. The log is below
  (search, level filter). F5 reloads the certification tables, F fits the graph.
- **Sessions.** Connected modules (identification, certified body, packets), bodies and cords.
- **Billing.** Address, account database, silk hash key, white lists and counters; buttons
  that call `billing_serverstate.asp` and `billing_silkdatacall.asp?JID=` from this machine;
  the last 500 requests.
- **Configuration.** An editor of `Certification.xml`: connection strings with a connection
  test, ODBC drivers (with the list of installed ones), billing address, white lists, silk
  hash key source or key, module name, security mode, listen override. Saving keeps the
  file's comments and the elements the editor does not know; *Save & restart* restarts the
  server with it.
- **Database.** The nine tables of `SRO_CERTIFICATION` with every column, read-only.

Portal settings (window, launch executables per body, automatic start) are in
`%AppData%\JmxVsro\CertificationPortal\settings.json` (taken over from `%AppData%\OpenVSRO\...` once, if only that one exists). Closing the portal stops the server
and shows hidden module windows again; the modules keep running.

The self-test covers the configuration (also saving), the connection string conversion, the
record sizes and offsets, certification and status answers, massive messages, the session
security against module-signed packets, the billing answers, the silk key extraction from a
PE image, and a loopback with both security modes: identification, certification, rejection,
status update and query, relayed shard updates, broken and unknown clients, and the billing
pages over HTTP.

Differences from the Rust tool:

- **Database access.** The connection strings stay in ADO.NET form; they are turned into ODBC
  strings for the SQL Server ODBC driver (`.` and `(local)` use shared memory, a named
  instance is resolved by the driver, TrustServerCertificate is on unless the string says
  otherwise). The driver is the newest installed one ("ODBC Driver 18 for SQL Server", 17, ...
  "SQL Server") or the one of the new elements `CertificationOdbcDriver` and
  `Billing/OdbcDriver`. The ODBC client is a small layer over odbc32.dll (no packages).
- **Security constants.** `Security@Mode="Basic"` uses the CRC seed table BSNet already has;
  `ConstantsSource` is read and not needed. The silk hash key is still read from your
  `SR_GameServer.exe` (checked by its SHA-256) or given as `SilkHashKey`; it is not in the
  source.
- **Crash reports.** `CrashReportDsn` is read and ignored; no reports are sent.
- **Strings.** Text in packets and records uses the system ANSI code page like the other
  ported modules (the Rust tool used Latin-1).
- **Reload.** The portal (F5) can read the certification tables again while running: modules
  certified afterwards get the new tables, the states of the bodies and cords that are still
  there are kept, and open sessions stay. The console server reads them once, like the Rust
  tool.
- **Body and cord states.** The GlobalManager reports only its own state to the certification
  server; the other modules report theirs to the GlobalManager. Every 2 seconds the server asks
  each certified GlobalManager for the states of all bodies and cords with the framework's status
  query (0x6005, answered with 0x2005) and keeps them. The certification body and its own cords
  keep the states the server gives them (its cord to a certified module is established while the
  module is connected). Only changed states are logged.
- **Colours and words.** The graph keeps the vSRO colours of the SMC: Blue (shown as Running,
  service on) blue, Gray (Standby: up, service off) a darker blue so it differs from offline,
  waiting states yellow, Red (Error) red, the others dark grey. The tables show both words,
  e.g. "Running · Blue". The Bodies counter counts Running and Standby.
- **Theme.** The portal is dark only (the Silkroad theme has no light variant).

## Module windows (`--gui`)

A server module can run in a window instead of the console:

```bat
DownloadServer.exe            console, as before (the default; MachineManager and the SMC start it so)
DownloadServer.exe --gui      the module window
```

`--console` forces the console. The window is the same framework life cycle as the console mode:
the same Server.cfg, certification, log lines and shut-down (the console's Ctrl+C is *Server ▸ Shut
down* or closing the window, after a confirmation). The console the exe was started with is
released, so only the window stays. It shows:

- **Header:** the module's state in the words of the portal (Running · Blue, Standby · Gray, ...),
  its body, the certification server, the public address and the sessions of the network engine.
- **Cluster:** like the portal's cluster control. The engine counters (sessions, open files, file
  users) as a chart, one sample a second; the bodies of the certification answer as a tree (each
  under its certifier) with this module highlighted, the cords coloured by state, zoom and Fit, and
  a card with machine, place, state and cords when a node is clicked; below a splitter the log lines with the original levels (notify, warnning, fatal), a search and a level
  filter. Startup errors (the console's message lines) are shown as fatal lines and notes. When a
  start step fails the framework ends without a reason (the console shows nothing either); the
  window adds a line that names the certification server it could not reach.
- **Architecture:** the bodies and cords of the certification answer with the states this module
  knows.
- **Module pages:** the DownloadServer adds **Downloads**: user limit and clients, sessions, the
  last patch relay, the fetch queue and folder, open files, the file cache, and the patch files
  the GlobalManager handed over. The FarmManager adds **Farm**: its farm and division, the shards of
  the farm (user limit, current users, shard manager), the modules of the farm with their states
  and cords, and the UDP ping echo service of the clients (port, state, pings answered, last
  client; the counters are not in the original). The MachineManager adds **Machine**: the machine and its
  addresses, the module folder and shutdown timeout, a CPU and memory chart measured by the window
  (the counters reported to the GlobalManager with 0x6304 are shown as they were last collected;
  the window does not collect them), and the modules of this machine with their state, process and
  executable. A selected module can be started or stopped with the MachineManager's own start
  (0x6301) and stop (0x6302) code; stopping asks first. Running processes are found by their exe
  name (the semaphore check of 0x6301 would create the semaphore for a moment). The GlobalManager adds **Users**: the content users of the
  division (online, addresses, per-address limit, visits, last login), the shards with their user
  counts, and the online users (JID, account, shard, address, MAC, login, play time, AgentServer) with
  a search; and **Service**: the SMC consoles logged in, the patch upload and delivery, the billing
  manager, and the punishments. The GatewayServer adds **Gateway**: the clients (sessions, captcha, captcha
  sessions waiting, failed and blocked addresses, privileged addresses, the oldest patchable client
  versions), the shard list the clients get (service type, ready, users, AgentServers up), the
  DownloadServers and FarmManagers clients are sent to, and the notices shown at login. Its window
  runs in the process of the GatewayServer like the rest of it. The AgentServer adds **Agent**: users, sessions, the login tokens of
  the GatewayServer waiting (10 s timeout), the traffic filter, XTrap, its shard and the shard's
  modules, and the users it relays (session, JID, account, address, MAC, home and current target
  body, login result, security groups) with a search.

The window is in `JMX_ServerFramework/ServerGui` (WPF, with the theme and controls of
`Tools/SroUi.Wpf`, the theme of the certification portal). A module adds pages by
implementing `IModulePage`. WPF has no letter spacing and no box shadows: the spaced capital labels
get thin spaces between their letters, and the rings around the buttons are extra borders.
Every ported module has the window: DownloadServer, FarmManager, MachineManager, GlobalManager,
GatewayServer and AgentServer.

## One exe per program (`publish.cmd`)

A normal build (`dotnet build`, the `bin` folders) writes each program as a small launcher with its
`.dll`, `.runtimeconfig.json` and `.deps.json` and the JmxVsro DLLs next to it: the launcher needs
the runtimeconfig to find .NET. For deployment, `publish.cmd` publishes every program as one exe
(framework-dependent single file) into `Release\<Program>\`:

```bat
publish.cmd                 every program
publish.cmd GatewayServer   one program
```

The exe carries its runtimeconfig, deps file and the JmxVsro DLLs inside; next to it there is
only the `Server.cfg.example` (or the portal's `Config\Certification.example.xml`). The machine needs
the .NET 10 Desktop Runtime (it includes .NET, WPF and WinForms). The
GatewayServer also has its 64-bit `ImageTrans.dll` next to it. The SMC is published as a 32-bit program
(it loads the 32-bit VerData.dll and MailSender.dll, which stay in your server folder as before). The certification
portal is a WPF program like the module windows: nothing but its exe and its example config.

`deploy.ps1` does the same and copies the exes into a server folder (default
`D:\Silkroad\VSRO_TestIn\SilkroadModules-C#`): it removes the files of older multi-file builds
there (`<Program>.dll`, runtimeconfig, deps, `JmxVsro.*.dll` / `OpenVSRO.*.dll`), keeps your configs and the native
DLLs (a 32-bit `ImageTrans.dll` becomes `ImageTrans.x86.dll` beside the new one), copies an example config only when the real one is missing, and skips a program that is
running from that folder. Options: `-Target`, `-Programs`, `-SkipBuild`, `-NoClean`, `-WhatIf`.

## Several instances of a module

Several copies of a module can run on one PC, each as its own "machine" of the certification
database: one IP address per machine, as in the multi-module setups of the vSRO files. With the C#
modules this needs neither ForceBindIP nor hex-edited exes.

1. Add the extra addresses to the network adapter (they do not have to exist in the LAN), and add
   the machines and server bodies to SRO_CERTIFICATION (one ServerMachine per address, its
   MachineManager, the AgentServer / SR_GameServer bodies with their ports).
2. Copy the exe under a name with a suffix: `AgentServer_2.exe`, `MachineManager_2.exe`. The
   copy is the same program; it still introduces itself as `AgentServer` to the certification
   server.
3. Give the copy its own block in the same Server.cfg, named like the exe:

   ```
   AgentServer_2
   {
   	Certification "192.168.1.121",15882
   	BindIP        "192.168.2.121"
   }
   MachineManager_2
   {
   	Certification "192.168.1.121",15880
   	BindIP        "192.168.2.121"
   }
   ```

What the instance name (the exe name) changes:

- **Its Server.cfg block**: an instance reads the block named like its exe when there is one,
  otherwise the module's block. The `Common` block is read by every instance.
- **The single-instance lock** is named after the exe, so `AgentServer.exe` and
  `AgentServer_2.exe` can run at the same time (a second `AgentServer_2.exe` still cannot).
- **The window and console title** show the instance name.
- **MachineManager_2** starts and stops `AgentServer_2.exe` when the SMC asks for "AgentServer",
  if that copy exists in its folder; otherwise the module itself.

`BindIP` makes the listener and every outgoing connection of the instance use that address (the
certification server and the other servers recognise a server by the address it connects from),
and it is the address reported to the certification server unless `PublicIP` says otherwise.
Without `BindIP` nothing changes: any address, chosen by the system.

`deploy.ps1` replaces the instance copies it finds in the target folder (`AgentServer_*.exe`)
along with the exe. `SR_GameServer` is not ported yet: its copies still need ForceBindIP and the
hex-edited exe.
