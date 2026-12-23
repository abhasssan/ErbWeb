/* ============================================================
   Run this after ngo_procurement_alter_34_project_access_target.sql.
   A new database created with ERB6_01_full_database.sql needs it too: run it there after alter_15 and alter_32 (like alter_32,
   it changes the indicator tables of alter_15, which the full script does not create).

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Tracked lines: activities followed in the tracking tools that have no budget line. For REPORTING ONLY: nothing here changes
   accounts, budget lines, budget amounts, committed or spent money, or documents.

   1. New table ProjectTrackedLines: a line of a project's tracker with its code (unique in the project), description, budget
      group path, an optional budget line of the same project (for reference only: its money is shown, never counted again),
      an optional target quantity and unit, and a note. Lines are switched off (IsActive = 0), never deleted.

   2. The tracking tables point at a budget line OR a tracked line, never both: a new column TrackedLineId next to BudgetLineId
      in ActivityTracking, ActivityWeeks, ActivityReportLines, ActivityFollowers, ActivityNotes, ActivityIssues and
      ActivitySnapshotLines, with a rule (CHECK) that at most one of the two is set (exactly one where a line is required).
      ActivityTracking gets its own key TrackingId (it was the budget line); ActivityWeeks and ActivityReportLines may now
      have no budget line. Their "one row per line" rules become two filtered unique indexes (one per kind of line).
      Existing rows keep their budget line and stay valid.

   3. Indicators can belong to a line (budget or tracked) or a budget group directly: new columns ProjectId, BudgetLineId,
      TrackedLineId, BudgetGroup/2/3, Frequency, CreatedById, CreatedAt. NodeId (the old LogFrame item) may now be empty.

   4. Migration of the manual LogFrame (the LogFrame editor is removed from the app; its tables stay): every LogFrame item
      that has indicators and was not migrated yet becomes a tracked line of its project, with the item's code and title,
      under the group it is linked to (alter_32), or with the budget line it is linked to, or else under the group
      "Indicators (migrated)". Its indicators (and so their actual values) now belong to that tracked line; the indicator
      keeps its NodeId. The LogFrame item is marked migrated (MigratedToTrackedLineId, MigratedAt) and not otherwise changed.
      The counts are printed at the end.

   Relations (foreign keys) added: 15
     ProjectTrackedLines: Project, BudgetLine, Unit, CreatedBy, UpdatedBy (5);
     TrackedLineId of ActivityTracking, ActivityWeeks, ActivityReportLines, ActivityFollowers, ActivityNotes, ActivityIssues (6);
     Indicators: Project, BudgetLine, TrackedLine, CreatedBy (4).
   The foreign keys of ActivityTracking, ActivityWeeks and ActivityReportLines to BudgetLines are dropped and added again
   (same name, same rule) so that the column can allow NULL.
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

IF COL_LENGTH(N'dbo.ActivityTracking', N'TrackingTarget') IS NULL OR OBJECT_ID(N'dbo.LogFrameActivityLinks', N'U') IS NULL
   OR OBJECT_ID(N'dbo.ActivityIssues', N'U') IS NULL OR OBJECT_ID(N'dbo.ActivitySnapshotLines', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_28 up to alter_34 first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------ 1. ProjectTrackedLines
IF OBJECT_ID(N'dbo.ProjectTrackedLines', N'U') IS NULL
CREATE TABLE dbo.ProjectTrackedLines (
    TrackedLineId   INT IDENTITY(1,1) CONSTRAINT PK_ProjectTrackedLines PRIMARY KEY,
    ProjectId       INT NOT NULL CONSTRAINT FK_ProjectTrackedLines_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId),
    Code            NVARCHAR(50)  NOT NULL,
    Description     NVARCHAR(300) NOT NULL,
    BudgetGroup     NVARCHAR(150) NOT NULL CONSTRAINT DF_ProjectTrackedLines_G1 DEFAULT N'',
    BudgetGroup2    NVARCHAR(150) NOT NULL CONSTRAINT DF_ProjectTrackedLines_G2 DEFAULT N'',
    BudgetGroup3    NVARCHAR(150) NOT NULL CONSTRAINT DF_ProjectTrackedLines_G3 DEFAULT N'',
    -- optional, for reference only (the app keeps it in the same project); its money is never counted again
    BudgetLineId    INT NULL CONSTRAINT FK_ProjectTrackedLines_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId),
    TargetQuantity  DECIMAL(18,2) NULL CONSTRAINT CK_ProjectTrackedLines_Target CHECK (TargetQuantity IS NULL OR TargetQuantity > 0),
    UnitId          INT NULL CONSTRAINT FK_ProjectTrackedLines_Unit FOREIGN KEY REFERENCES dbo.Units (UnitId),
    Note            NVARCHAR(1000) NULL,
    IsActive        BIT NOT NULL CONSTRAINT DF_ProjectTrackedLines_Active DEFAULT 1,
    MigratedFromNodeId INT NULL,   -- the LogFrame item it was made from (migration below); no relation, the item stays as it was
    CreatedById     INT NOT NULL CONSTRAINT FK_ProjectTrackedLines_CreatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
    CreatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_ProjectTrackedLines_At DEFAULT SYSDATETIME(),
    UpdatedById     INT NULL CONSTRAINT FK_ProjectTrackedLines_UpdatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
    UpdatedAt       DATETIME2(0) NULL,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT UQ_ProjectTrackedLines_Code UNIQUE (ProjectId, Code),
    CONSTRAINT CK_ProjectTrackedLines_Code CHECK (LEN(LTRIM(RTRIM(Code))) > 0),
    CONSTRAINT CK_ProjectTrackedLines_Description CHECK (LEN(LTRIM(RTRIM(Description))) > 0)
);
GO

-- ------------------------------------------------------------ 2. ActivityTracking: own key, budget line or tracked line
IF COL_LENGTH(N'dbo.ActivityTracking', N'TrackingId') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD TrackingId INT IDENTITY(1,1) NOT NULL;
GO
IF EXISTS (SELECT 1 FROM sys.key_constraints k JOIN sys.index_columns ic ON ic.object_id = k.parent_object_id AND ic.index_id = k.unique_index_id
           JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
           WHERE k.name = N'PK_ActivityTracking' AND c.name = N'BudgetLineId')
BEGIN
    BEGIN TRAN;
    ALTER TABLE dbo.ActivityTracking DROP CONSTRAINT FK_ActivityTracking_BudgetLine;
    ALTER TABLE dbo.ActivityTracking DROP CONSTRAINT PK_ActivityTracking;
    ALTER TABLE dbo.ActivityTracking ALTER COLUMN BudgetLineId INT NULL;
    ALTER TABLE dbo.ActivityTracking ADD CONSTRAINT PK_ActivityTracking PRIMARY KEY (TrackingId);
    ALTER TABLE dbo.ActivityTracking ADD CONSTRAINT FK_ActivityTracking_BudgetLine FOREIGN KEY (BudgetLineId)
        REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE;
    COMMIT;
END
GO
IF COL_LENGTH(N'dbo.ActivityTracking', N'TrackedLineId') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD TrackedLineId INT NULL
        CONSTRAINT FK_ActivityTracking_TrackedLine FOREIGN KEY REFERENCES dbo.ProjectTrackedLines (TrackedLineId);
GO
IF OBJECT_ID(N'dbo.CK_ActivityTracking_Line', N'C') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD CONSTRAINT CK_ActivityTracking_Line CHECK ((BudgetLineId IS NULL AND TrackedLineId IS NOT NULL) OR (BudgetLineId IS NOT NULL AND TrackedLineId IS NULL));
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ActivityTracking_BudgetLine' AND object_id = OBJECT_ID(N'dbo.ActivityTracking'))
    CREATE UNIQUE INDEX UX_ActivityTracking_BudgetLine ON dbo.ActivityTracking (BudgetLineId) WHERE BudgetLineId IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ActivityTracking_TrackedLine' AND object_id = OBJECT_ID(N'dbo.ActivityTracking'))
    CREATE UNIQUE INDEX UX_ActivityTracking_TrackedLine ON dbo.ActivityTracking (TrackedLineId) WHERE TrackedLineId IS NOT NULL;
GO

-- ------------------------------------------------------------ ActivityWeeks
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.ActivityWeeks') AND name = N'BudgetLineId' AND is_nullable = 0)
BEGIN
    BEGIN TRAN;
    ALTER TABLE dbo.ActivityWeeks DROP CONSTRAINT UQ_ActivityWeeks;
    ALTER TABLE dbo.ActivityWeeks DROP CONSTRAINT FK_ActivityWeeks_BudgetLine;
    ALTER TABLE dbo.ActivityWeeks ALTER COLUMN BudgetLineId INT NULL;
    ALTER TABLE dbo.ActivityWeeks ADD CONSTRAINT FK_ActivityWeeks_BudgetLine FOREIGN KEY (BudgetLineId)
        REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE;
    COMMIT;
END
GO
IF COL_LENGTH(N'dbo.ActivityWeeks', N'TrackedLineId') IS NULL
    ALTER TABLE dbo.ActivityWeeks ADD TrackedLineId INT NULL
        CONSTRAINT FK_ActivityWeeks_TrackedLine FOREIGN KEY REFERENCES dbo.ProjectTrackedLines (TrackedLineId);
GO
IF OBJECT_ID(N'dbo.CK_ActivityWeeks_Line', N'C') IS NULL
    ALTER TABLE dbo.ActivityWeeks ADD CONSTRAINT CK_ActivityWeeks_Line CHECK ((BudgetLineId IS NULL AND TrackedLineId IS NOT NULL) OR (BudgetLineId IS NOT NULL AND TrackedLineId IS NULL));
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ActivityWeeks_BudgetLine' AND object_id = OBJECT_ID(N'dbo.ActivityWeeks'))
    CREATE UNIQUE INDEX UX_ActivityWeeks_BudgetLine ON dbo.ActivityWeeks (BudgetLineId, WeekStart, IsBaseline) WHERE BudgetLineId IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ActivityWeeks_TrackedLine' AND object_id = OBJECT_ID(N'dbo.ActivityWeeks'))
    CREATE UNIQUE INDEX UX_ActivityWeeks_TrackedLine ON dbo.ActivityWeeks (TrackedLineId, WeekStart, IsBaseline) WHERE TrackedLineId IS NOT NULL;
GO

-- ------------------------------------------------------------ ActivityReportLines
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.ActivityReportLines') AND name = N'BudgetLineId' AND is_nullable = 0)
BEGIN
    BEGIN TRAN;
    ALTER TABLE dbo.ActivityReportLines DROP CONSTRAINT UQ_ActivityReportLines;
    ALTER TABLE dbo.ActivityReportLines DROP CONSTRAINT FK_ActivityReportLines_BudgetLine;
    ALTER TABLE dbo.ActivityReportLines ALTER COLUMN BudgetLineId INT NULL;
    ALTER TABLE dbo.ActivityReportLines ADD CONSTRAINT FK_ActivityReportLines_BudgetLine FOREIGN KEY (BudgetLineId)
        REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE;
    COMMIT;
END
GO
IF COL_LENGTH(N'dbo.ActivityReportLines', N'TrackedLineId') IS NULL
    ALTER TABLE dbo.ActivityReportLines ADD TrackedLineId INT NULL
        CONSTRAINT FK_ActivityReportLines_TrackedLine FOREIGN KEY REFERENCES dbo.ProjectTrackedLines (TrackedLineId);
GO
IF OBJECT_ID(N'dbo.CK_ActivityReportLines_Line', N'C') IS NULL
    ALTER TABLE dbo.ActivityReportLines ADD CONSTRAINT CK_ActivityReportLines_Line CHECK ((BudgetLineId IS NULL AND TrackedLineId IS NOT NULL) OR (BudgetLineId IS NOT NULL AND TrackedLineId IS NULL));
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ActivityReportLines_BudgetLine' AND object_id = OBJECT_ID(N'dbo.ActivityReportLines'))
    CREATE UNIQUE INDEX UX_ActivityReportLines_BudgetLine ON dbo.ActivityReportLines (ReportId, BudgetLineId) WHERE BudgetLineId IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ActivityReportLines_TrackedLine' AND object_id = OBJECT_ID(N'dbo.ActivityReportLines'))
    CREATE UNIQUE INDEX UX_ActivityReportLines_TrackedLine ON dbo.ActivityReportLines (ReportId, TrackedLineId) WHERE TrackedLineId IS NOT NULL;
GO

-- ------------------------------------------------------------ ActivityFollowers: a budget line, a tracked line or a group
IF COL_LENGTH(N'dbo.ActivityFollowers', N'TrackedLineId') IS NULL
BEGIN
    BEGIN TRAN;
    ALTER TABLE dbo.ActivityFollowers DROP CONSTRAINT CK_ActivityFollowers_Target;
    ALTER TABLE dbo.ActivityFollowers DROP CONSTRAINT UQ_ActivityFollowers;
    ALTER TABLE dbo.ActivityFollowers ADD TrackedLineId INT NULL
        CONSTRAINT FK_ActivityFollowers_TrackedLine FOREIGN KEY REFERENCES dbo.ProjectTrackedLines (TrackedLineId);
    COMMIT;
END
GO
IF OBJECT_ID(N'dbo.CK_ActivityFollowers_Target', N'C') IS NULL
    ALTER TABLE dbo.ActivityFollowers ADD CONSTRAINT CK_ActivityFollowers_Target CHECK (
        (BudgetLineId IS NOT NULL AND TrackedLineId IS NULL AND BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')
     OR (BudgetLineId IS NULL AND TrackedLineId IS NOT NULL AND BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')
     OR (BudgetLineId IS NULL AND TrackedLineId IS NULL AND (BudgetGroup <> N'' OR BudgetGroup2 <> N'' OR BudgetGroup3 <> N'')));
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ActivityFollowers_BudgetLine' AND object_id = OBJECT_ID(N'dbo.ActivityFollowers'))
    CREATE UNIQUE INDEX UX_ActivityFollowers_BudgetLine ON dbo.ActivityFollowers (ProjectId, UserId, BudgetLineId) WHERE BudgetLineId IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ActivityFollowers_TrackedLine' AND object_id = OBJECT_ID(N'dbo.ActivityFollowers'))
    CREATE UNIQUE INDEX UX_ActivityFollowers_TrackedLine ON dbo.ActivityFollowers (ProjectId, UserId, TrackedLineId) WHERE TrackedLineId IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ActivityFollowers_Group' AND object_id = OBJECT_ID(N'dbo.ActivityFollowers'))
    CREATE UNIQUE INDEX UX_ActivityFollowers_Group ON dbo.ActivityFollowers (ProjectId, UserId, BudgetGroup, BudgetGroup2, BudgetGroup3)
        WHERE BudgetLineId IS NULL AND TrackedLineId IS NULL;
GO

-- ------------------------------------------------------------ ActivityNotes
IF COL_LENGTH(N'dbo.ActivityNotes', N'TrackedLineId') IS NULL
BEGIN
    BEGIN TRAN;
    ALTER TABLE dbo.ActivityNotes DROP CONSTRAINT CK_ActivityNotes_Target;
    ALTER TABLE dbo.ActivityNotes ADD TrackedLineId INT NULL
        CONSTRAINT FK_ActivityNotes_TrackedLine FOREIGN KEY REFERENCES dbo.ProjectTrackedLines (TrackedLineId);
    COMMIT;
END
GO
IF OBJECT_ID(N'dbo.CK_ActivityNotes_Target', N'C') IS NULL
    ALTER TABLE dbo.ActivityNotes ADD CONSTRAINT CK_ActivityNotes_Target CHECK (
        (BudgetLineId IS NOT NULL AND TrackedLineId IS NULL AND BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')
     OR (BudgetLineId IS NULL AND TrackedLineId IS NOT NULL AND BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')
     OR (BudgetLineId IS NULL AND TrackedLineId IS NULL AND (BudgetGroup <> N'' OR BudgetGroup2 <> N'' OR BudgetGroup3 <> N'')));
GO

-- ------------------------------------------------------------ ActivityIssues: a budget line, a tracked line, a group or the whole project
IF COL_LENGTH(N'dbo.ActivityIssues', N'TrackedLineId') IS NULL
BEGIN
    BEGIN TRAN;
    ALTER TABLE dbo.ActivityIssues DROP CONSTRAINT CK_ActivityIssues_Target;
    ALTER TABLE dbo.ActivityIssues ADD TrackedLineId INT NULL
        CONSTRAINT FK_ActivityIssues_TrackedLine FOREIGN KEY REFERENCES dbo.ProjectTrackedLines (TrackedLineId);
    COMMIT;
END
GO
IF OBJECT_ID(N'dbo.CK_ActivityIssues_Target', N'C') IS NULL
    ALTER TABLE dbo.ActivityIssues ADD CONSTRAINT CK_ActivityIssues_Target CHECK (
        (BudgetLineId IS NULL OR TrackedLineId IS NULL)
        AND ((BudgetLineId IS NULL AND TrackedLineId IS NULL) OR (BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')));
GO

-- ------------------------------------------------------------ ActivitySnapshotLines (a copy: no relation, like BudgetLineId)
IF COL_LENGTH(N'dbo.ActivitySnapshotLines', N'TrackedLineId') IS NULL
    ALTER TABLE dbo.ActivitySnapshotLines ADD TrackedLineId INT NULL;
GO

-- ------------------------------------------------------------ 3. Indicators on a line or a group
IF COL_LENGTH(N'dbo.Indicators', N'TrackedLineId') IS NULL
BEGIN
    BEGIN TRAN;
    ALTER TABLE dbo.Indicators DROP CONSTRAINT FK_Indicators_Node;
    ALTER TABLE dbo.Indicators ALTER COLUMN NodeId INT NULL;
    ALTER TABLE dbo.Indicators ADD CONSTRAINT FK_Indicators_Node FOREIGN KEY (NodeId) REFERENCES dbo.LogFrameNodes (NodeId) ON DELETE CASCADE;
    ALTER TABLE dbo.Indicators ADD
        ProjectId     INT NULL CONSTRAINT FK_Indicators_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId),
        BudgetLineId  INT NULL CONSTRAINT FK_Indicators_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId),
        TrackedLineId INT NULL CONSTRAINT FK_Indicators_TrackedLine FOREIGN KEY REFERENCES dbo.ProjectTrackedLines (TrackedLineId),
        BudgetGroup   NVARCHAR(150) NOT NULL CONSTRAINT DF_Indicators_G1 DEFAULT N'',
        BudgetGroup2  NVARCHAR(150) NOT NULL CONSTRAINT DF_Indicators_G2 DEFAULT N'',
        BudgetGroup3  NVARCHAR(150) NOT NULL CONSTRAINT DF_Indicators_G3 DEFAULT N'',
        Frequency     VARCHAR(12) NULL CONSTRAINT CK_Indicators_Frequency CHECK (Frequency IN ('Weekly','Monthly','Quarterly','Yearly','Once')),
        CreatedById   INT NULL CONSTRAINT FK_Indicators_CreatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        CreatedAt     DATETIME2(0) NULL;
    COMMIT;
END
GO
IF OBJECT_ID(N'dbo.CK_Indicators_Owner', N'C') IS NULL
    ALTER TABLE dbo.Indicators ADD CONSTRAINT CK_Indicators_Owner CHECK (
        (NodeId IS NOT NULL OR ProjectId IS NOT NULL)
        AND (BudgetLineId IS NULL OR TrackedLineId IS NULL)
        AND (ProjectId IS NOT NULL OR (BudgetLineId IS NULL AND TrackedLineId IS NULL))
        AND ((BudgetLineId IS NULL AND TrackedLineId IS NULL) OR (BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')));
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Indicators_Project' AND object_id = OBJECT_ID(N'dbo.Indicators'))
    CREATE INDEX IX_Indicators_Project ON dbo.Indicators (ProjectId) WHERE ProjectId IS NOT NULL;
GO

-- ------------------------------------------------------------ 4. Migration of the manual LogFrame
IF COL_LENGTH(N'dbo.LogFrameNodes', N'MigratedToTrackedLineId') IS NULL
    ALTER TABLE dbo.LogFrameNodes ADD MigratedToTrackedLineId INT NULL, MigratedAt DATETIME2(0) NULL;
GO

DECLARE @before INT = (SELECT COUNT(*) FROM dbo.ProjectTrackedLines WHERE MigratedFromNodeId IS NOT NULL);
DECLARE @by INT = (SELECT MIN(u.UserId) FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId = u.RoleId WHERE r.RoleName = N'Administrator');
IF @by IS NULL SET @by = (SELECT MIN(UserId) FROM dbo.Users);

BEGIN TRAN;
DECLARE @todo TABLE (NodeId INT PRIMARY KEY, ProjectId INT, Code NVARCHAR(50), Title NVARCHAR(300),
                     G1 NVARCHAR(150), G2 NVARCHAR(150), G3 NVARCHAR(150), BudgetLineId INT NULL);
INSERT INTO @todo (NodeId, ProjectId, Code, Title, G1, G2, G3, BudgetLineId)
SELECT n.NodeId, n.ProjectId, LEFT(LTRIM(RTRIM(n.Code)), 50), LEFT(LTRIM(RTRIM(n.Title)), 300),
       COALESCE(g.BudgetGroup, LEFT(LTRIM(RTRIM(bl.BudgetGroup)), 150), N'Indicators (migrated)'),
       COALESCE(g.BudgetGroup2, CASE WHEN bl.BudgetLineId IS NULL THEN N'' ELSE LEFT(LTRIM(RTRIM(ISNULL(bl.BudgetGroup2, N''))), 150) END),
       COALESCE(g.BudgetGroup3, CASE WHEN bl.BudgetLineId IS NULL THEN N'' ELSE LEFT(LTRIM(RTRIM(ISNULL(bl.BudgetGroup3, N''))), 150) END),
       CASE WHEN g.LinkId IS NULL THEN bl.BudgetLineId END
FROM dbo.LogFrameNodes n
OUTER APPLY (SELECT TOP 1 k.LinkId, k.BudgetGroup, k.BudgetGroup2, k.BudgetGroup3 FROM dbo.LogFrameActivityLinks k
             WHERE k.LogFrameNodeId = n.NodeId AND k.BudgetLineId IS NULL ORDER BY k.LinkId) g
OUTER APPLY (SELECT TOP 1 b.BudgetLineId, b.BudgetGroup, b.BudgetGroup2, b.BudgetGroup3 FROM dbo.LogFrameActivityLinks k
             JOIN dbo.BudgetLines b ON b.BudgetLineId = k.BudgetLineId AND b.ProjectId = n.ProjectId
             WHERE k.LogFrameNodeId = n.NodeId ORDER BY k.LinkId) bl
WHERE n.MigratedToTrackedLineId IS NULL
  AND EXISTS (SELECT 1 FROM dbo.Indicators i WHERE i.NodeId = n.NodeId);

-- a code already used by a tracked line of the project gets the item's id added
UPDATE t SET Code = LEFT(t.Code, 40) + N'-LF' + CAST(t.NodeId AS NVARCHAR(10))
FROM @todo t WHERE EXISTS (SELECT 1 FROM dbo.ProjectTrackedLines x WHERE x.ProjectId = t.ProjectId AND x.Code = t.Code);
UPDATE @todo SET Code = N'LF' + CAST(NodeId AS NVARCHAR(10)) WHERE LEN(Code) = 0;
UPDATE @todo SET Title = Code WHERE LEN(Title) = 0;

INSERT INTO dbo.ProjectTrackedLines (ProjectId, Code, Description, BudgetGroup, BudgetGroup2, BudgetGroup3, BudgetLineId, Note,
                                     MigratedFromNodeId, CreatedById, CreatedAt)
SELECT ProjectId, Code, Title, G1, G2, G3, BudgetLineId, N'Migrated from the LogFrame item ' + Code + N'.', NodeId, @by, SYSDATETIME()
FROM @todo;

UPDATE i SET ProjectId = t.ProjectId, TrackedLineId = p.TrackedLineId
FROM dbo.Indicators i
JOIN @todo t ON t.NodeId = i.NodeId
JOIN dbo.ProjectTrackedLines p ON p.MigratedFromNodeId = t.NodeId;

UPDATE n SET MigratedToTrackedLineId = p.TrackedLineId, MigratedAt = SYSDATETIME()
FROM dbo.LogFrameNodes n
JOIN @todo t ON t.NodeId = n.NodeId
JOIN dbo.ProjectTrackedLines p ON p.MigratedFromNodeId = t.NodeId;
COMMIT;

-- the counts of the migration
SELECT
    (SELECT COUNT(*) FROM dbo.ProjectTrackedLines WHERE MigratedFromNodeId IS NOT NULL) - @before AS TrackedLinesMadeNow,
    (SELECT COUNT(*) FROM dbo.ProjectTrackedLines WHERE MigratedFromNodeId IS NOT NULL) AS TrackedLinesFromLogFrame,
    (SELECT COUNT(*) FROM dbo.Indicators WHERE TrackedLineId IS NOT NULL AND NodeId IS NOT NULL) AS IndicatorsMoved,
    (SELECT COUNT(*) FROM dbo.ProgressEntries e JOIN dbo.Indicators i ON i.IndicatorId = e.IndicatorId WHERE i.TrackedLineId IS NOT NULL AND i.NodeId IS NOT NULL) AS ActualsMoved,
    (SELECT COUNT(*) FROM dbo.LogFrameNodes WHERE MigratedToTrackedLineId IS NOT NULL) AS LogFrameItemsMarked,
    (SELECT COUNT(*) FROM dbo.LogFrameNodes n WHERE n.MigratedToTrackedLineId IS NULL
        AND EXISTS (SELECT 1 FROM dbo.Indicators i WHERE i.NodeId = n.NodeId)) AS ItemsWithIndicatorsLeft;
GO

-- quick check: expect 1 for each
SELECT
    (SELECT COUNT(*) FROM sys.tables WHERE name = N'ProjectTrackedLines') AS TrackedLinesTable,
    (SELECT CASE WHEN COL_LENGTH(N'dbo.ActivityTracking', N'TrackingId') IS NOT NULL AND COL_LENGTH(N'dbo.ActivityTracking', N'TrackedLineId') IS NOT NULL THEN 1 ELSE 0 END) AS TrackingKey,
    (SELECT COUNT(*) FROM sys.check_constraints WHERE name IN (N'CK_ActivityTracking_Line', N'CK_ActivityWeeks_Line', N'CK_ActivityReportLines_Line')) / 3 AS LineRules,
    (SELECT CASE WHEN COL_LENGTH(N'dbo.Indicators', N'TrackedLineId') IS NOT NULL THEN 1 ELSE 0 END) AS IndicatorTargets,
    (SELECT CASE WHEN COL_LENGTH(N'dbo.LogFrameNodes', N'MigratedToTrackedLineId') IS NOT NULL THEN 1 ELSE 0 END) AS MigrationMark;
GO
SET NOEXEC OFF;
GO
