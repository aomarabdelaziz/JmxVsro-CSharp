-- SQL-002: _WriteOutResetPlayTime gets the one row the GlobalManager reads.
-- Joymax's table (2006-12-20) ships empty, and no official copy has the row. LatestResetTime = 1 means
-- "never reset": the first start resets play times once (as with the empty table) and the daily update
-- keeps the time from then on. Run it on the account database (SRO_VT_ACCOUNT):
-- sqlcmd -d SRO_VT_ACCOUNT -i SQL-002_account_WriteOutResetPlayTime.sql
SET NOCOUNT ON
IF NOT EXISTS (SELECT * FROM _WriteOutResetPlayTime)
	INSERT INTO _WriteOutResetPlayTime (LatestResetTime) VALUES (1)
GO
