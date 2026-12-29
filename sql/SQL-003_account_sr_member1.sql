-- SQL-003: sr_member1 for the punishment procedures.
-- Joymax's _RegisterPunishment and _UpdatePunishment (account database) read the account name from
-- sr_member1 (sr_code = JID, sr_id = account name), the member table of the official service, which no
-- vSRO or iSRO database ships. No official copy exists, so this is the one object here that is not
-- copied: a view over TB_User with only the two columns the procedures read. The procedures are untouched.
-- Run it on the account database (SRO_VT_ACCOUNT):
-- sqlcmd -d SRO_VT_ACCOUNT -i SQL-003_account_sr_member1.sql
SET NOCOUNT ON
GO
IF OBJECT_ID('dbo.sr_member1') IS NULL
	EXEC('CREATE VIEW dbo.sr_member1 AS SELECT JID AS sr_code, StrUserID AS sr_id FROM dbo.TB_User')
GO
