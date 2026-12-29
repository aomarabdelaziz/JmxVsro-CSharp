-- SQL-005: FIX of Joymax's _SMC_EDIT_TRIJOB (vSRO 1.188 SRO_VT_SHARD, created 2007-06-25).
-- The official text reads the CharID with "SELECT CharID FROM _Char ..." instead of "SELECT @CharID = CharID ...",
-- so @CharID stays NULL, the UPDATE never matches and every Trijob edit from the SMC fails (-2). This is the official
-- text with that one assignment added; nothing else changes. No official database has a correct copy (iSRO has none).
-- Run it on the shard database (SRO_VT_SHARD): sqlcmd -d SRO_VT_SHARD -i SQL-005_shard_SMC_EDIT_TRIJOB.sql
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER OFF
GO
IF OBJECT_ID('dbo._SMC_EDIT_TRIJOB', 'P') IS NOT NULL DROP PROCEDURE [dbo].[_SMC_EDIT_TRIJOB]
GO

CREATE PROCEDURE [dbo]._SMC_EDIT_TRIJOB
	@CharName	VARCHAR(64),
	@JobType	TINYINT,
	@JobLvl		TINYINT,
	@JobExp	INT,
	@Contribution	INT,
	@Reward	INT
AS
	DECLARE @CharID INT
	SELECT @CharID = CharID FROM _Char WITH (NOLOCK) WHERE CharName16 = @CharName
	IF (@@ERROR <> 0 OR @@ROWCOUNT = 0)
	BEGIN
		SELECT -1
		RETURN
	END

	UPDATE _CharTrijob SET JobType =@JobType, [Level] = @JobLvl, [Exp] =@JobExp, Contribution = @Contribution, Reward = @Reward 
	WHERE CharID = @CharID
	IF (@@ERROR <> 0 OR @@ROWCOUNT = 0)
	BEGIN
		SELECT -2
		RETURN
	END

	SELECT 1

GO
