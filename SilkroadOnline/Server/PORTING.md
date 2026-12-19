# Porting SR_ShardManager and ServerCommon

Working notes for the port of the shard servers. When the port is done, the parts worth keeping
move into the root `README.md` and this file goes.

## Sources

| C++ (`E:\Work\C# Programs\Advanced SRO Tools\OpenVSRO`) | C# (`E:\Work\C# Programs\Advanced SRO Tools\OpenVSRO-C#`) |
|---|---|
| `SilkroadOnline\Server\ServerCommon` | `SilkroadOnline\Server\ServerCommon` (`OpenVSRO.ServerCommon`, library) |
| `SilkroadOnline\Server\SR_ShardManager` | `SilkroadOnline\Server\SR_ShardManager` (`OpenVSRO.ShardManager`, `SR_ShardManager.exe`) |
| `JMX_Library\BSLib\DB` | `JMX_Library\BSLib\DB` (already ported: `Database`, `DBQuery`, ODBC) |
| `JMX_ServerFramework` | `JMX_ServerFramework\ServerFramework` (already ported and refactored) |

The C++ is a faithful reconstruction of the original binaries (addresses in comments such as
`0x40c4f0`). Some original bugs are fixed there and marked "Not in the original (fix)"; others
are annotated `BUG(...)` with a card in `docs\original-bugs`. Port the behaviour the C++ has now.

The SR_ShardManager is built on the August 2011 framework: `FrameworkVersion.V2011_08`
(`ServerGlobals.Framework2011` is true). `JMX_FRAMEWORK_2011_08` blocks in the C++ apply.

## What must not change

- The wire protocol: opcodes, field order and sizes, massive messages, relays (0x6008 / 0xA008).
- The log lines: the same text and the same flags (`LogFlags.Notify` 0, `Warning` 0x1000000,
  `Fatal` 0x2000000, `FatalToFile` 0x2000001). Keep the original spelling, typos included.
- The SQL: the same tables, columns, procedures and parameters, in the same order.
- The states and the order of observable effects (what is sent, logged or written, and when).

Anything that differs on purpose (a fixed crash, a removed busy loop) is a documented deviation:
note it in your report with the C++ reference.

## How the C# is written

This is not a line-by-line port: write it the way the refactored modules are written
(`JMX_CommonServers\GlobalManager`, `AgentServer`, `GatewayServer`, `DownloadServer` are the
examples; read `GlobalManager` before you start).

- **Feature folders**, one topic per file: `Protocol\` (opcodes by name, message readers and
  builders), `Users\`, `Guilds\`, `Parties\`, `Jobs\` (DB jobs), `Gui\`, ... Big classes are
  `partial` with one file per topic (`ShardMainProcess.Users.cs`, `.Servers.cs`, ...).
- **Names**: C# names without the Hungarian prefixes. A C++ class `CInstancePC` becomes
  `InstancePC`, `CRefObjChar` -> `RefObjChar`, `CGuildManager` -> `GuildManager`. Members
  `m_dwJID` -> `Jid`, `m_strName` -> `Name`. Opcodes become named constants
  (`ShardOpcodes.SelectCharReq = 0x7001`), never bare numbers in handlers.
- **No static singletons** for new state: the C++ `GetSingleton_*` / `g_p*` objects become
  instances owned by the main process (or a `ShardServices` object it creates) and passed to
  the classes that need them. The framework's own statics (`ServerArch`, `ServerGlobals`,
  `NetEngine.Current`, `Log`) stay as they are.
- **Threads**: the main process thread owns the users, guilds, parties and the rest. DB work runs
  on the overlap task as `OverlapJobLocal` jobs (`SendOverlapJob`) and hands its result back in
  `OnComplete`; anything else that must run on the main thread uses `PostToProcess`. Never block
  the main thread on the DB unless the original does (startup loading does).
- **Handlers**: register with `HandlePacket`, `HandleRelayedPacket` or `HandleMassive`
  (`ServerProcessBase`) and keep each handler small; message parsing and building go into
  `Protocol\`. Relay answers with `SendRelayReply` / `SendRelayReplyMassive`; relays with
  `RelayMsgToBody` / `RelayMassiveMsgToBody`.
- **Performance**: `Dictionary` / `HashSet` where the order is never visible; `SortedDictionary`
  only where the iteration order reaches the wire or a log. No LINQ in per-message paths. Spans
  and `stackalloc` for fixed-size buffers. No per-tick allocations in timers.
- **Docs**: an XML `<summary>` on every type and on members whose purpose is not obvious; say
  what it does and, where it helps, the original function (`CGuildManager::Load, 0x4e1230`).
- **Nullable reference types are on**; the solution builds with **0 warnings**.

## Records and the shard DB (ServerCommon)

The C++ `CTableKeeper` / `CDBTable` / `RecordT.h` layer describes every table (name, columns
with their field groups, flags) and keeps record pools; records carry dirty bits per update
group, and `CDBRecord::Update` builds the `UPDATE` statement from the dirty groups. The C# keeps
the same tables, columns, groups and generated SQL, but as plain C# classes with a declarative
column list, not a byte-offset struct copy. Reference records (`_Ref*`) are read once at startup;
instance records are read and written through their table.

## Building and testing

- Build: `dotnet build "SilkroadOnline\Server\SR_ShardManager\SR_ShardManager.csproj"` from the
  C# root (it builds ServerCommon too). The whole solution `OpenVSRO.slnx` must also build.
- Unit tests go into `Tests\OpenVSRO.Tests` (one file per area, e.g. `ShardManagerTests.cs`),
  registered in its `Program.cs`. Test the pure parts: message readers and builders, record
  column lists and SQL generation, calculations.
- **Never** connect to a database, start a server module, or stop any process. Live servers run
  on this machine (`D:\Silkroad\VSRO_TestIn`); leave them alone.
- Do not edit files outside the folders you were given, except the registration points your
  brief names. If you need a change elsewhere, say so in your report.
