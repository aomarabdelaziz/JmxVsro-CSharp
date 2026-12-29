-- SQL-008: FIX of Joymax's _DeleteGPHistory (vSRO 1.188 SRO_VT_SHARD): @CurCount is an int.
-- The ShardManager and the GameServer call it for every guild they load, to trim the guild's GP
-- history to 100 rows. As shipped, the row count goes into a TINYINT: a guild with more than 255
-- history rows makes the procedure fail with an arithmetic overflow, the server takes that as a
-- query error, asserts and the guild does not load. History is only trimmed when a guild loads,
-- so an active guild can reach that count during one long uptime.
-- This is the official vSRO text with @CurCount as int and the count converted to VARCHAR(10)
-- (VARCHAR(4) overflows the same way above 9999 rows); only its comments (damaged in the official
-- database) are rewritten.
-- Run it on the shard database (SRO_VT_SHARD): sqlcmd -d SRO_VT_SHARD -i SQL-008_shard_DeleteGPHistory.sql
ALTER PROCEDURE [dbo].[_DeleteGPHistory]
	@GuildID	int

AS
	IF( NOT EXISTS( SELECT ID FROM _Guild WHERE ID = @GuildID ) )
	BEGIN
		RETURN -1
	END

	DECLARE @DeleteLimitSize TINYINT
	-- at most 100 rows
	SET @DeleteLimitSize = 100

	DECLARE @CurCount INT
	SELECT @CurCount = COUNT( ID ) FROM _GPHistory WHERE GuildID = @GuildID
	IF( 0 = @CurCount )
	BEGIN
		RETURN -2
	END

	-- more rows than the limit: delete the difference
	IF( @DeleteLimitSize < @CurCount )
	BEGIN
		DECLARE @DYNAMIC_QUERY NVARCHAR( 1024 )
		SET @DYNAMIC_QUERY = N'DELETE _GPHistory WHERE ID IN ( SELECT TOP ' + CONVERT( VARCHAR( 10 ), @CurCount - @DeleteLimitSize  ) + ' ID FROM _GPHistory WHERE GuildID = @GuildID )'

		BEGIN TRAN

		EXEC sp_executesql @DYNAMIC_QUERY, N'@GuildID int', @GuildID
		IF( 0 = @@ROWCOUNT OR 0 <> @@ERROR )
		BEGIN
			ROLLBACK TRAN
			RETURN -3
		END

		COMMIT TRAN
		RETURN @CurCount - @DeleteLimitSize
	END

	RETURN 0
GO
