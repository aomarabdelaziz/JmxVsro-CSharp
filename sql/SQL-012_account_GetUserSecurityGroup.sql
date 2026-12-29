-- Reconstructed from OpenVSRO GatewayServer/CertifyDB.cpp:460-466.
-- Returns {sec_primary TINYINT, sec_content TINYINT} (2 bytes).
-- Fallback (3, 3) matches CertifyDB.cpp:464-465 when no row exists.
-- Compatible with SQL Server 2008+.
USE [SRO_VT_ACCOUNT]
GO

-- A procedure of that name that is already there stays: it may be Joymax's own.
IF OBJECT_ID(N'[dbo].[_GetUserSecurityGroup]', N'P') IS NOT NULL
    SET NOEXEC ON;
GO

CREATE PROCEDURE [dbo].[_GetUserSecurityGroup]
    @szUserID   VARCHAR(25)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @sec_primary TINYINT;
    DECLARE @sec_content TINYINT;
    SET @sec_primary = 3;
    SET @sec_content = 3;

    SELECT @sec_primary = [sec_primary], @sec_content = [sec_content]
    FROM [dbo].[TB_User] WITH (NOLOCK)
    WHERE [StrUserID] = @szUserID;

    IF (@@ERROR <> 0 OR @@ROWCOUNT = 0)
    BEGIN
        SELECT CONVERT(TINYINT, 3), CONVERT(TINYINT, 3);
        RETURN;
    END

    SELECT @sec_primary, @sec_content;
END
GO

SET NOEXEC OFF;
GO
