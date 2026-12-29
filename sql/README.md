# Database scripts

Scripts for the official vSRO 1.188 databases. They fix database objects that the official
package ships broken or in the wrong database. The servers behave the same way with the original
binaries and with this rewrite. The file name says which database a script goes to (`shard` or
`account`). Each script can be run again on the same database.

Rules:

- A procedure Joymax made is copied byte for byte from the official vSRO package. Nothing is
  rewritten, with four exceptions: SQL-003 adds a view for a table that no official database has,
  and SQL-005, SQL-007 and SQL-008 change one line of an official procedure that fails as shipped
  (SQL-008: two declarations).
- SQL-009 to SQL-013 are not Joymax's: no database we know has these procedures. They are written
  from the code that calls them and the tables they use, and leave a procedure of that name alone
  when the database already has one.
- The scripts run on SQL Server 2008 and later (no `DROP ... IF EXISTS`).
- Data is added only when the official package is missing it; the starting value is written down.

| Script | Database | What it does |
|---|---|---|
| [SQL-001](SQL-001_shard_ExistsServiceOffRentItem.sql) | shard | Joymax's `_ExistsServiceOffRentItem`. The package ships it in the account database, but its body reads `_Items` and `_RefRentItem` of the shard database. The ShardManager calls it on the shard database at start-up, so the call fails and `InitGameWorld` asserts (and writes a minidump) on every start, and the rental check never runs. |
| [SQL-002](SQL-002_account_WriteOutResetPlayTime.sql) | account | The one row of `_WriteOutResetPlayTime` (`LatestResetTime = 1`, "never reset"). The table ships empty, so the GlobalManager asserts when the FarmManager links, resets every user's play time on every start instead of once a day, and its daily `update` changes no row. |
| [SQL-003](SQL-003_account_sr_member1.sql) | account | A view `sr_member1` (JID and account name over `TB_User`). `_RegisterPunishment` and `_UpdatePunishment` read the account name from it, and no vSRO database has it. Without it, an SMC punishment is recorded but never applied (no `_BlockedUser` row) and cannot be changed or lifted. |
| [SQL-005](SQL-005_shard_SMC_EDIT_TRIJOB.sql) | shard | `_SMC_EDIT_TRIJOB` with `SELECT @CharID = CharID` instead of `SELECT CharID`. As shipped, `@CharID` stays NULL, so every Trijob edit from the SMC fails (-2). |
| [SQL-007](SQL-007_shard_ClearCOSInvItems.sql) | shard | `_ClearCOSInvItems` with `SET NOCOUNT ON`. As shipped, deleting a pet or transport that holds an item without its `_ItemPool` row makes ODBC report `SQL_NO_DATA` for `_DeleteCharCOS`; the GameServer takes it as a query error and logs the player out, although the delete was committed. |
| [SQL-008](SQL-008_shard_DeleteGPHistory.sql) | shard | `_DeleteGPHistory` with `@CurCount` as `int` (and the count converted to `VARCHAR(10)`). As shipped, the GP history of a guild is counted into a `TINYINT`: a guild with more than 255 history rows makes the procedure fail with an arithmetic overflow, and the ShardManager and the GameServer assert and do not load the guild. History is only trimmed when a guild loads. |
| [SQL-009](SQL-009_shard_InsertSchedule_AllShard.sql) | shard | `_InsertSchedule_AllShard`, which the ShardManager calls to add a standard schedule from the SMC. Without it the schedule is not added. |
| [SQL-010](SQL-010_shard_SMC_DEL_TimedJob.sql) | shard | `_SMC_DEL_TimedJob`, the deletion of a timed job of a character from the SMC. |
| [SQL-011](SQL-011_shard_SMC_EDIT_GUILDNICK.sql) | shard | `_SMC_EDIT_GUILDNICK`, the change of a guild member's nickname from the SMC. |
| [SQL-012](SQL-012_account_GetUserSecurityGroup.sql) | account | `_GetUserSecurityGroup`, the security groups of an account, for the Yahoo login of the GatewayServer. Without it the server uses 3 and 3. |
| [SQL-013](SQL-013_account_CertifyTB_User_Portal.sql) | account | `_CertifyTB_User_Portal`, `_CertifyTB_User` without the password, for the login through Joymax's web page, which checks the password itself. |
