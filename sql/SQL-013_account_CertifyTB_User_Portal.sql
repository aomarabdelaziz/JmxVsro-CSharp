-- Reconstructed from OpenVSRO GatewayServer/CertifyDB.cpp:54-60,513-524
-- mirroring official SRO_VT_ACCOUNT.dbo._CertifyTB_User (no local password check;
-- caller verifies password via Joymax CGI first).
-- Returns CERTIFY_TB_ROW (7 bytes): {byResult TINYINT, dwJID INT, sec_primary TINYINT, sec_content TINYINT}.
--   0 = ok, 1 = account not found, 3 = blocked (_BlockedUser Type = 1).
-- Compatible with SQL Server 2008+.
USE [SRO_VT_ACCOUNT]
GO

-- A procedure of that name that is already there stays: it may be Joymax's own.
IF OBJECT_ID(N'[dbo].[_CertifyTB_User_Portal]', N'P') IS NOT NULL
    SET NOEXEC ON;
GO

CREATE PROCEDURE [dbo].[_CertifyTB_User_Portal]
    @szUserID   VARCHAR(25)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @nUserJID    INT;
    DECLARE @sec_primary TINYINT;
    DECLARE @sec_content TINYINT;
    SET @nUserJID    = 0;
    SET @sec_primary = 0;
    SET @sec_content = 0;

    SELECT @nUserJID = [JID], @sec_primary = [sec_primary], @sec_content = [sec_content]
    FROM [dbo].[TB_User] WITH (NOLOCK)
    WHERE [StrUserID] = @szUserID;

    IF (@nUserJID = 0 OR @nUserJID IS NULL OR @@ERROR <> 0 OR @@ROWCOUNT = 0)
    BEGIN
        SELECT CONVERT(TINYINT, 1), CONVERT(INT, 0), CONVERT(TINYINT, 0), CONVERT(TINYINT, 0);
        RETURN;
    END

    IF EXISTS
    (
        SELECT 1
        FROM [dbo].[_BlockedUser] WITH (NOLOCK)
        WHERE [UserJID] = @nUserJID
          AND [Type] = 1
          AND GETDATE() BETWEEN [timeBegin] AND [timeEnd]
    )
    BEGIN
        SELECT CONVERT(TINYINT, 3), @nUserJID, CONVERT(TINYINT, 0), CONVERT(TINYINT, 0);
        RETURN;
    END

    SELECT CONVERT(TINYINT, 0), @nUserJID, @sec_primary, @sec_content;
END
GO

SET NOEXEC OFF;
GO
