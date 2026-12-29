-- Reconstructed from OpenVSRO SR_ShardManager/AQScheduleJobs.cpp:480-510
-- and live SRO_VT_SHARD.{_Schedule, _RefScheduleDefine} schemas.
-- Returns {ScheduleIdx INT, ScheduleDefineIdx INT}.
-- Compatible with SQL Server 2008+.
USE [SRO_VT_SHARD]
GO

-- A procedure of that name that is already there stays: it may be Joymax's own.
IF OBJECT_ID(N'[dbo].[_InsertSchedule_AllShard]', N'P') IS NOT NULL
    SET NOEXEC ON;
GO

CREATE PROCEDURE [dbo].[_InsertSchedule_AllShard]
    @szDefineName       VARCHAR(124),
    @szStartDate        DATETIME,
    @szEndDate          DATETIME,
    @nMainType          INT,
    @nMainTypeData      INT,
    @btDayOfWeek        TINYINT,
    @btDays             TINYINT,
    @btWeeks            TINYINT,
    @btMonths           TINYINT,
    @btStartTimeHour    TINYINT,
    @btStartTimeMinute  TINYINT,
    @btStartTimeSecond  TINYINT,
    @nDurationSecond    INT,
    @nRepititionTerm    INT,
    @nMaintainTime      INT,
    @szDesc             VARCHAR(2000),
    @szParam            VARCHAR(256)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @nScheduleDefineIdx INT;
    SELECT @nScheduleDefineIdx = [ScheduleDefineIdx]
    FROM [dbo].[_RefScheduleDefine] WITH (NOLOCK)
    WHERE [ScheduleName] = @szDefineName;

    IF (@nScheduleDefineIdx IS NULL OR @nScheduleDefineIdx = 0)
    BEGIN
        INSERT INTO [dbo].[_RefScheduleDefine] ([ScheduleName], [Description])
        VALUES (@szDefineName, @szDesc);

        SET @nScheduleDefineIdx = CONVERT(INT, SCOPE_IDENTITY());
    END

    INSERT INTO [dbo].[_Schedule]
    (
        [ScheduleDefineIdx],
        [DateStart],
        [DateEnd],
        [MainInterval_Type],
        [MainInterval_TypeDate],
        [SubInterval_DayOfWeek],
        [SubInterval_Days],
        [SubInterval_Weeks],
        [SubInterval_Months],
        [SubInterval_StartTimeHour],
        [SubInterval_StartTimeMinute],
        [SubInterval_StartTimeSecond],
        [SubInterval_DurationSecond],
        [SubInterval_RepititionTerm],
        [SubInterval_MaintainTime],
        [Param],
        [Description]
    )
    VALUES
    (
        @nScheduleDefineIdx,
        @szStartDate,
        @szEndDate,
        @nMainType,
        @nMainTypeData,
        @btDayOfWeek,
        @btDays,
        @btWeeks,
        @btMonths,
        @btStartTimeHour,
        @btStartTimeMinute,
        @btStartTimeSecond,
        @nDurationSecond,
        @nRepititionTerm,
        @nMaintainTime,
        @szParam,
        @szDesc
    );

    DECLARE @nScheduleIdx INT;
    SET @nScheduleIdx = CONVERT(INT, SCOPE_IDENTITY());

    SELECT @nScheduleIdx, @nScheduleDefineIdx;
END
GO

SET NOEXEC OFF;
GO
