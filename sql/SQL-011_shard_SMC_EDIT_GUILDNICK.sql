-- Reconstructed from OpenVSRO SR_ShardManager/CharDataEditor.cpp:819
-- mirroring official SRO_VT_SHARD.dbo._SMC_EDIT_GUILDGOLD return convention
-- (-1: guild not found, -2: member not found/update failed, 1: ok).
-- Compatible with SQL Server 2008+.
USE [SRO_VT_SHARD]
GO

-- A procedure of that name that is already there stays: it may be Joymax's own.
IF OBJECT_ID(N'[dbo].[_SMC_EDIT_GUILDNICK]', N'P') IS NOT NULL
    SET NOEXEC ON;
GO

CREATE PROCEDURE [dbo].[_SMC_EDIT_GUILDNICK]
    @GuildName  VARCHAR(64),
    @CharName   VARCHAR(64),
    @Nickname   VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @GuildID INT;
    SELECT @GuildID = [ID]
    FROM [dbo].[_Guild] WITH (NOLOCK)
    WHERE [Name] = @GuildName;

    IF (@@ERROR <> 0 OR @@ROWCOUNT = 0 OR @GuildID IS NULL)
    BEGIN
        SELECT -1;
        RETURN;
    END

    UPDATE [dbo].[_GuildMember]
    SET [Nickname] = @Nickname
    WHERE [GuildID] = @GuildID AND [CharName] = @CharName;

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
