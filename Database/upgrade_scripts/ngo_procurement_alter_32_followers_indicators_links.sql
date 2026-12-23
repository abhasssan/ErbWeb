/* ============================================================
   Run this after ngo_procurement_alter_31_activity_snapshots.sql. It also needs ngo_procurement_alter_15_itt.sql
   (the LogFrame tables), which ERB6_01_full_database.sql does not include: on a new database run alter_15 first, then this.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Links between the LogFrame of Indicator tracking and the activities of the Activity tracker.
   It is for REPORTING ONLY: it never changes accounts, budget amounts or documents.
   It only ADDS one table and one column. No existing row is changed or deleted.
   - LogFrameActivityLinks: a LogFrame item (goal, outcome, output or activity) linked to a budget line (BudgetLineId set,
     the groups empty) or to a budget group given by its path (the group levels down to the one linked, "" below it),
     the same rule as ActivityFollowers. The lines under a linked group take its link.
     Deleting the LogFrame item or the budget line deletes its links. The item's project is part of the relation,
     so a link always stays in the project of its item.
   - ActivitySnapshotLines.IndicatorProgress: in a frozen month, the progress of the indicators linked to the row
     (latest actual against the target), as text.
   Followers updating their lines and Indicator tracking following the Roles page need no database change.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.LogFrameNodes', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_15_itt.sql first (the LogFrame tables). Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO
IF OBJECT_ID(N'dbo.ActivityFollowers', N'U') IS NULL OR OBJECT_ID(N'dbo.ActivitySnapshotLines', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_28 up to alter_31 first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------ LogFrame items linked to budget lines and groups
IF OBJECT_ID(N'dbo.LogFrameActivityLinks', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LogFrameActivityLinks (
        LinkId          INT IDENTITY(1,1) CONSTRAINT PK_LogFrameActivityLinks PRIMARY KEY,
        ProjectId       INT NOT NULL,
        LogFrameNodeId  INT NOT NULL,
        BudgetLineId    INT NULL CONSTRAINT FK_LogFrameActivityLinks_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
        BudgetGroup     NVARCHAR(150) NOT NULL CONSTRAINT DF_LogFrameActivityLinks_G1 DEFAULT N'',
        BudgetGroup2    NVARCHAR(150) NOT NULL CONSTRAINT DF_LogFrameActivityLinks_G2 DEFAULT N'',
        BudgetGroup3    NVARCHAR(150) NOT NULL CONSTRAINT DF_LogFrameActivityLinks_G3 DEFAULT N'',
        CreatedById     INT NOT NULL CONSTRAINT FK_LogFrameActivityLinks_User FOREIGN KEY REFERENCES dbo.Users (UserId),
        CreatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_LogFrameActivityLinks_At DEFAULT SYSDATETIME(),
        -- the item and its project together (UQ_LFN_IdProject): the link stays in the item's project
        CONSTRAINT FK_LogFrameActivityLinks_Node FOREIGN KEY (LogFrameNodeId, ProjectId)
            REFERENCES dbo.LogFrameNodes (NodeId, ProjectId) ON DELETE CASCADE,
        CONSTRAINT CK_LogFrameActivityLinks_Target CHECK (
            (BudgetLineId IS NOT NULL AND BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')
         OR (BudgetLineId IS NULL AND (BudgetGroup <> N'' OR BudgetGroup2 <> N'' OR BudgetGroup3 <> N''))),
        CONSTRAINT UQ_LogFrameActivityLinks UNIQUE (LogFrameNodeId, BudgetLineId, BudgetGroup, BudgetGroup2, BudgetGroup3)
    );
    CREATE INDEX IX_LogFrameActivityLinks_Project ON dbo.LogFrameActivityLinks (ProjectId);
    CREATE INDEX IX_LogFrameActivityLinks_Line ON dbo.LogFrameActivityLinks (BudgetLineId) WHERE BudgetLineId IS NOT NULL;
END
GO

-- ------------------------------------------------------------ indicator progress in the frozen months
IF COL_LENGTH(N'dbo.ActivitySnapshotLines', N'IndicatorProgress') IS NULL
    ALTER TABLE dbo.ActivitySnapshotLines ADD IndicatorProgress NVARCHAR(1000) NULL;
GO

SET NOEXEC OFF;
GO

-- Quick check: expect 1, 3 and 1
SELECT (SELECT COUNT(*) FROM sys.tables WHERE name = N'LogFrameActivityLinks') AS LinksTable,
       (SELECT COUNT(*) FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'dbo.LogFrameActivityLinks')) AS LinkRelations,
       (SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.ActivitySnapshotLines') AND name = N'IndicatorProgress') AS SnapshotColumn;
GO
