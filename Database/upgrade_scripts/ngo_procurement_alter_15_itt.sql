/* ============================================================
   Indicator Tracking Tool (ITT): LogFrame items, indicators and progress entries.
   The projects are the existing dbo.Projects.

   Run it on an existing ERB6 database, and also once after ERB6_01_full_database.sql
   on a new database (that script does not include these three tables yet).
   It does not depend on alter_14.

   IMPORTANT: the script works on the database named in the USE line below.
   To use it on another database, change ERB6 there to that name.

   Only adds three tables. No existing table or data is changed.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.Projects', N'U') IS NULL OR COL_LENGTH(N'dbo.Projects', N'ProjectId') IS NULL
BEGIN
    RAISERROR(N'The Projects table was not found. Check the database name in the USE line. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

BEGIN TRANSACTION;

-- Goal (1), Outcome (2), Output (3), Activity (4)
IF OBJECT_ID(N'dbo.LogFrameNodes', N'U') IS NULL
    CREATE TABLE dbo.LogFrameNodes (
        NodeId      INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_LogFrameNodes PRIMARY KEY,
        ProjectId   INT NOT NULL,
        ParentId    INT NULL,
        [Level]     INT NOT NULL,
        Code        NVARCHAR(20)  NOT NULL,
        Title       NVARCHAR(300) NOT NULL,
        CONSTRAINT UQ_LFN_IdProject UNIQUE (NodeId, ProjectId),       -- used by FK_LFN_Parent
        CONSTRAINT UQ_LFN_Code UNIQUE (ProjectId, Code),
        CONSTRAINT CK_LFN_Level CHECK ([Level] BETWEEN 1 AND 4),
        -- no cascade: a project with a LogFrame cannot be deleted by accident
        CONSTRAINT FK_LFN_Project FOREIGN KEY (ProjectId) REFERENCES dbo.Projects (ProjectId),
        -- the parent must belong to the same project
        CONSTRAINT FK_LFN_Parent FOREIGN KEY (ParentId, ProjectId) REFERENCES dbo.LogFrameNodes (NodeId, ProjectId),
        INDEX IX_LFN_Parent (ParentId)
    );

IF OBJECT_ID(N'dbo.Indicators', N'U') IS NULL
    CREATE TABLE dbo.Indicators (
        IndicatorId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Indicators PRIMARY KEY,
        NodeId      INT NOT NULL CONSTRAINT FK_Indicators_Node REFERENCES dbo.LogFrameNodes (NodeId) ON DELETE CASCADE,
        Name        NVARCHAR(250) NOT NULL,
        Unit        NVARCHAR(50)  NOT NULL,
        Baseline    DECIMAL(18,2) NOT NULL,
        Target      DECIMAL(18,2) NOT NULL,
        INDEX IX_Indicators_Node (NodeId)
    );

IF OBJECT_ID(N'dbo.ProgressEntries', N'U') IS NULL
    CREATE TABLE dbo.ProgressEntries (
        EntryId         INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ProgressEntries PRIMARY KEY,
        IndicatorId     INT NOT NULL CONSTRAINT FK_ProgressEntries_Indicator REFERENCES dbo.Indicators (IndicatorId) ON DELETE CASCADE,
        ReportingPeriod NVARCHAR(20)  NOT NULL,        -- e.g. 2026-Q4
        ActualValue     DECIMAL(18,2) NOT NULL,
        Notes           NVARCHAR(MAX) NULL,
        RecordedAt      DATETIME2     NOT NULL CONSTRAINT DF_ProgressEntries_RecordedAt DEFAULT SYSUTCDATETIME(),   -- UTC
        INDEX IX_ProgressEntries_Indicator (IndicatorId)
    );

COMMIT TRANSACTION;
GO

SELECT CASE WHEN OBJECT_ID(N'dbo.LogFrameNodes', N'U') IS NOT NULL
             AND OBJECT_ID(N'dbo.Indicators', N'U') IS NOT NULL
             AND OBJECT_ID(N'dbo.ProgressEntries', N'U') IS NOT NULL
            THEN N'SUCCESS' ELSE N'NOT COMPLETE' END AS Result;
GO

SET NOEXEC OFF;
GO
