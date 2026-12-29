-- SQL-007: FIX of Joymax's _ClearCOSInvItems (vSRO 1.188 SRO_VT_SHARD): SET NOCOUNT ON added.
-- When a pet or transport holds an item without its _ItemPool row, the UPDATE below touches no row and ODBC reports
-- SQL_NO_DATA (100) for the whole _DeleteCharCOS call. The GameServer takes that as a query error and logs the player
-- out, although the delete was committed.
-- This is the official vSRO text with that one line; only its comments (damaged in the official database) are rewritten.
-- Run it on the shard database (SRO_VT_SHARD): sqlcmd -d SRO_VT_SHARD -i SQL-007_shard_ClearCOSInvItems.sql
SET ANSI_NULLS OFF
GO
SET QUOTED_IDENTIFIER OFF
GO
ALTER PROCEDURE [dbo].[_ClearCOSInvItems]
@COSID		int
 AS
	SET NOCOUNT ON
	IF (NOT EXISTS(SELECT ID FROM _CharCOS WHERE ID = @COSID))
	BEGIN
		RETURN -1
	END
	-- Plain mounts have no inventory: leave before a statement without rows raises SQL_NO_DATA.
	IF (NOT EXISTS(SELECT TOP 1 ItemID FROM _InvCOS WHERE COSID = @COSID))
	BEGIN
		RETURN 1	-- not an error
	END
	IF (EXISTS (SELECT TOP 1 ItemID FROM _InvCOS WHERE COSID = @COSID AND ItemID <> 0))
	BEGIN
		-- return the items to the pool
		UPDATE _ItemPool SET InUse = 0 
		FROM _ItemPool AS pool join _InvCOS AS inv ON pool.ItemID = Inv.ItemID
		WHERE Inv.COSID = @COSID and Inv.ItemID <> 0
		
		----------------------------------------------------------  
		-- delete the rent data of the items
		----------------------------------------------------------  
		delete from _RentItemInfo where nItemDBID in (
			select I.ItemID 
			from _InvCOS as I join _RentItemInfo as R on R.nItemDBID = I.ItemID
			where I.COSID = @COSID
		)
		if (@@ERROR <> 0)
		begin
			return -6
		end
	END
	-- finally clear the inventory
	DELETE FROM _InvCOS where COSID = @COSID
	IF (@@ERROR <> 0)
	BEGIN
		RETURN -2
	END
	RETURN 1
GO
