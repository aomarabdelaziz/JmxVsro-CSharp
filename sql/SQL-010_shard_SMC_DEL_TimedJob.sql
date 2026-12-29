-- Reconstructed from OpenVSRO SR_ShardManager/CharDataEditor.cpp:797
-- mirroring official SRO_VT_SHARD.dbo._SMC_EDIT_TRIJOB return convention
-- (-1: character not found, -2: delete failed, 1: ok).
-- Compatible with SQL Server 2008+.
USE [SRO_VT_SHARD]
GO

-- A procedure of that name that is already there stays: it may be Joymax's own.
IF OBJECT_ID(N'[dbo].[_SMC_DEL_TimedJob]', N'P') IS NOT NULL
    SET NOEXEC ON;
GO

CREATE PROCEDURE [dbo].[_SMC_DEL_TimedJob]
    @CharName   VARCHAR(64),
    @ID         INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @CharID INT;
    SELECT @CharID = [CharID]
    FROM [dbo].[_Char] WITH (NOLOCK)
    WHERE [CharName16] = @CharName;

    IF (@@ERROR <> 0 OR @@ROWCOUNT = 0 OR @CharID IS NULL)
    BEGIN
        SELECT -1;
        RETURN;
    END

    DELETE FROM [dbo].[_TimedJob]
    WHERE [ID] = @ID AND [CharID] = @CharID;

    IF (@@ERROR <> 0 OR @@ROWCOUNT = 0)
    BEGIN
        SELECT -2;
        RETURN;
    END

    SELECT 1;
END
GO

SET NOEXEC OFF;
GO
