/* ============================================================
   Run this after ngo_procurement_alter_30_activity_issues.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Activity tracking, step 4: the dashboard, monthly snapshots (the donor's DIP in Excel) and weekly reminders.
   It is for REPORTING ONLY: it never changes accounts, budget amounts or documents.
   It only ADDS three new tables, one index and page ticks. No existing row or column is changed or deleted.
   - ActivitySnapshots: a month of a project frozen by someone who may edit the tracker. A frozen month is never changed.
     Freezing a month again (with a reason) keeps the old copy: it becomes an older version (IsCurrent = 0) and the new copy
     gets the next Version number. Only one version of a month is current (index UX_ActivitySnapshots_Current).
   - ActivitySnapshotLines: the copy of every budget line and every group row (output, activity, sub-activity) of the project at
     the time of freezing: code, description, target, achieved, money, the latest purchase request and order, status, followers,
     the reviewed report narratives of the month, open issues and the planned and done weeks of the month.
     BudgetLineId has no relation on purpose: the copy stays when a budget line is deleted later.
   - ActivityProjectSettings: per project, whether reports are weekly or monthly and whether reminders are sent.
     A project without a row reports weekly with reminders on.
   - UX_WorkflowNotices_Reminder: reminders go to the existing WorkflowNotices table (alter_27) with DocType 'RM';
     this index makes sure a person gets each kind of reminder at most once a week.
   The page ticks of the two new pages (Activity dashboard, Monthly snapshots) are inserted for the built-in roles when the snapshot
   table is created, so running the script again never brings back a tick an administrator removed.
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

IF OBJECT_ID(N'dbo.ActivityIssues', N'U') IS NULL OR OBJECT_ID(N'dbo.ActivityReports', N'U') IS NULL
   OR OBJECT_ID(N'dbo.WorkflowNotices', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_27 up to alter_30 first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------ monthly snapshots
IF OBJECT_ID(N'dbo.ActivitySnapshots', N'U') IS NULL
BEGIN
    BEGIN TRAN;

    CREATE TABLE dbo.ActivitySnapshots (
        SnapshotId   INT IDENTITY(1,1) CONSTRAINT PK_ActivitySnapshots PRIMARY KEY,
        ProjectId    INT NOT NULL CONSTRAINT FK_ActivitySnapshots_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
        [Month]      DATE NOT NULL CONSTRAINT CK_ActivitySnapshots_Month CHECK (DAY([Month]) = 1),   -- the first day of the month
        Version      INT NOT NULL CONSTRAINT DF_ActivitySnapshots_Version DEFAULT 1 CONSTRAINT CK_ActivitySnapshots_Version CHECK (Version >= 1),
        IsCurrent    BIT NOT NULL CONSTRAINT DF_ActivitySnapshots_IsCurrent DEFAULT 1,
        FrozenById   INT NOT NULL CONSTRAINT FK_ActivitySnapshots_FrozenBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        FrozenAt     DATETIME2(0) NOT NULL CONSTRAINT DF_ActivitySnapshots_FrozenAt DEFAULT SYSDATETIME(),
        Note         NVARCHAR(1000) NULL,
        Reason       NVARCHAR(500) NULL,   -- why the month was frozen again (version 2 and later)
        CONSTRAINT UQ_ActivitySnapshots_Version UNIQUE (ProjectId, [Month], Version),
        CONSTRAINT CK_ActivitySnapshots_Reason CHECK (Version = 1 OR (Reason IS NOT NULL AND LEN(LTRIM(RTRIM(Reason))) > 0))
    );
    CREATE UNIQUE INDEX UX_ActivitySnapshots_Current ON dbo.ActivitySnapshots (ProjectId, [Month]) WHERE IsCurrent = 1;

    -- Page ticks of the two new pages, View only (the same as Services/AppPages.cs). Freezing a month needs Edit on the Activity tracker.
    INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
    SELECT r.RoleId, p.PageKey, 0
    FROM (VALUES (N'Finance Officer'), (N'Project Manager'), (N'Budget Approver'), (N'Admin Manager'),
                 (N'Procurement Officer'), (N'Staff'), (N'Store Keeper')) AS v(RoleName)
    JOIN dbo.Roles r ON r.RoleName = v.RoleName
    CROSS JOIN (VALUES (N'activity-dashboard'), (N'activity-snapshots')) AS p(PageKey)
    WHERE NOT EXISTS (SELECT 1 FROM dbo.RolePageAccess a WHERE a.RoleId = r.RoleId AND a.PageKey = p.PageKey);

    COMMIT;
END
GO

IF OBJECT_ID(N'dbo.ActivitySnapshotLines', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ActivitySnapshotLines (
        SnapshotLineId  INT IDENTITY(1,1) CONSTRAINT PK_ActivitySnapshotLines PRIMARY KEY,
        SnapshotId      INT NOT NULL CONSTRAINT FK_ActivitySnapshotLines_Snapshot FOREIGN KEY REFERENCES dbo.ActivitySnapshots (SnapshotId) ON DELETE CASCADE,
        SortOrder       INT NOT NULL,
        RowLevel        TINYINT NOT NULL CONSTRAINT CK_ActivitySnapshotLines_Level CHECK (RowLevel BETWEEN 0 AND 3),   -- 0 = budget line, 1-3 = group level
        Depth           TINYINT NOT NULL CONSTRAINT DF_ActivitySnapshotLines_Depth DEFAULT 0,
        BudgetLineId    INT NULL,                       -- no relation: the copy stays when the line is deleted
        Code            NVARCHAR(50) NOT NULL CONSTRAINT DF_ActivitySnapshotLines_Code DEFAULT N'',
        Title           NVARCHAR(300) NOT NULL CONSTRAINT DF_ActivitySnapshotLines_Title DEFAULT N'',
        SubActivity     NVARCHAR(300) NOT NULL CONSTRAINT DF_ActivitySnapshotLines_Sub DEFAULT N'',
        Currency        NVARCHAR(10) NOT NULL CONSTRAINT DF_ActivitySnapshotLines_Currency DEFAULT N'',   -- 'mixed' for a group of several currencies
        Target          DECIMAL(18,3) NULL,
        Unit            NVARCHAR(30) NULL,
        Achieved        DECIMAL(18,3) NULL,
        Approved        DECIMAL(18,2) NULL,             -- NULL for a group of several currencies
        Committed       DECIMAL(18,2) NULL,
        Spent           DECIMAL(18,2) NULL,
        Stage           VARCHAR(20) NULL,
        PrNumber        NVARCHAR(30) NULL,              -- the latest purchase request of the line
        PrDate          DATE NULL,
        PrAmount        DECIMAL(18,2) NULL,
        PrStatus        NVARCHAR(60) NULL,
        PrMore          INT NOT NULL CONSTRAINT DF_ActivitySnapshotLines_PrMore DEFAULT 0,   -- the other requests of the line
        PoNumber        NVARCHAR(30) NULL,              -- the latest purchase order of the line
        PoDate          DATE NULL,
        PoAmount        DECIMAL(18,2) NULL,
        PoStatus        NVARCHAR(60) NULL,
        PoMore          INT NOT NULL CONSTRAINT DF_ActivitySnapshotLines_PoMore DEFAULT 0,
        Status          VARCHAR(20) NOT NULL,
        StatusReason    NVARCHAR(500) NULL,
        AtRisk          BIT NOT NULL CONSTRAINT DF_ActivitySnapshotLines_AtRisk DEFAULT 0,
        Followers       NVARCHAR(1000) NULL,
        Narratives      NVARCHAR(MAX) NULL,             -- the reviewed report narratives of the month, joined
        OpenIssues      INT NOT NULL CONSTRAINT DF_ActivitySnapshotLines_Issues DEFAULT 0,
        IssueTitles     NVARCHAR(2000) NULL,
        PlannedWeeks    VARCHAR(200) NULL,              -- the planned weeks of the month: week starts, yyyy-MM-dd, comma separated
        DoneWeeks       VARCHAR(200) NULL,              -- the weeks of the month something was done
        OutOfPlan       NVARCHAR(500) NULL              -- why the line is listed under "Activities out of plan"
    );
    CREATE INDEX IX_ActivitySnapshotLines_Snapshot ON dbo.ActivitySnapshotLines (SnapshotId, SortOrder);
END
GO

-- ------------------------------------------------------------ reporting settings per project
IF OBJECT_ID(N'dbo.ActivityProjectSettings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ActivityProjectSettings (
        ProjectId     INT NOT NULL CONSTRAINT PK_ActivityProjectSettings PRIMARY KEY
                      CONSTRAINT FK_ActivityProjectSettings_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
        ReportPeriod  VARCHAR(5) NOT NULL CONSTRAINT DF_ActivityProjectSettings_Period DEFAULT 'Week'
                      CONSTRAINT CK_ActivityProjectSettings_Period CHECK (ReportPeriod IN ('Week','Month')),
        RemindersOn   BIT NOT NULL CONSTRAINT DF_ActivityProjectSettings_Reminders DEFAULT 1,
        UpdatedById   INT NULL CONSTRAINT FK_ActivityProjectSettings_User FOREIGN KEY REFERENCES dbo.Users (UserId),
        UpdatedAt     DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityProjectSettings_At DEFAULT SYSDATETIME()
    );
END
GO

-- ------------------------------------------------------------ one reminder of each kind a week
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_WorkflowNotices_Reminder' AND object_id = OBJECT_ID(N'dbo.WorkflowNotices'))
    CREATE UNIQUE INDEX UX_WorkflowNotices_Reminder ON dbo.WorkflowNotices (UserId, DocType, DocumentId) WHERE DocType = 'RM';
GO

SET NOEXEC OFF;
GO

-- Quick check: the new tables, the reminder index and the page ticks of the new pages
SELECT (SELECT COUNT(*) FROM sys.tables WHERE name IN (N'ActivitySnapshots', N'ActivitySnapshotLines', N'ActivityProjectSettings')) AS NewTables,
       (SELECT COUNT(*) FROM sys.indexes WHERE name = N'UX_WorkflowNotices_Reminder') AS ReminderIndex,
       (SELECT COUNT(*) FROM dbo.RolePageAccess WHERE PageKey IN (N'activity-dashboard', N'activity-snapshots')) AS NewPageTicks;
GO
