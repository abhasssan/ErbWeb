/* ============================================================
   Run this after ngo_procurement_alter_28_activity_tracking.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Activity tracking, step 2: the weekly plan, the status, progress reports and notes.
   It is for REPORTING ONLY: it never changes accounts, budget amounts or documents.
   It only ADDS: four new tables, new columns on ActivityTracking (all nullable or with a default) and page ticks.
   No existing row is changed or deleted.
   - ActivityWeeks: the weeks (Sunday to Thursday, WeekStart = the Sunday) a budget line is planned in, with an optional
     quantity, location and note. IsBaseline = 1 rows are the saved baseline (a copy of the plan).
   - ActivityTracking: the baseline date, the status a user set (an override of the status the app proposes), its reason,
     who set it and when, the achieved quantity (from reviewed reports), the actual start and end, and an "at risk" flag.
   - ActivityReports and ActivityReportLines: the weekly or monthly progress reports of the team members,
     reviewed (or returned) by their supervisor.
   - ActivityNotes: notes on a budget line or a budget group.
   The page ticks of the two new pages (My reports, Reports to review) are inserted for the built-in roles when the
   report table is created, so running the script again never brings back a tick an administrator removed.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.ActivityTracking', N'U') IS NULL OR OBJECT_ID(N'dbo.RolePageAccess', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_28_activity_tracking.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------ the weekly plan of a budget line
-- 1900-01-07 was a Sunday: a week start must be a whole number of weeks after it (whatever DATEFIRST is set to).
IF OBJECT_ID(N'dbo.ActivityWeeks', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ActivityWeeks (
        WeekId          INT IDENTITY(1,1) CONSTRAINT PK_ActivityWeeks PRIMARY KEY,
        BudgetLineId    INT NOT NULL CONSTRAINT FK_ActivityWeeks_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
        WeekStart       DATE NOT NULL,
        PlannedQuantity DECIMAL(18,2) NULL,
        LocationId      INT NULL CONSTRAINT FK_ActivityWeeks_Location FOREIGN KEY REFERENCES dbo.Locations (LocationId),
        Note            NVARCHAR(300) NULL,
        IsBaseline      BIT NOT NULL CONSTRAINT DF_ActivityWeeks_Baseline DEFAULT 0,
        CreatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityWeeks_At DEFAULT SYSDATETIME(),
        CONSTRAINT UQ_ActivityWeeks UNIQUE (BudgetLineId, WeekStart, IsBaseline),
        CONSTRAINT CK_ActivityWeeks_Sunday CHECK (DATEDIFF(DAY, '19000107', WeekStart) % 7 = 0),
        CONSTRAINT CK_ActivityWeeks_Qty CHECK (PlannedQuantity IS NULL OR PlannedQuantity >= 0)
    );
END
GO

-- ------------------------------------------------------------ status, baseline and progress on the tracked line
-- Status NULL = the app's proposed status is shown. StatusSetBy 'User' = a user chose Status (it stays until cleared);
-- 'System' = a user cleared their choice (StatusSetById and StatusSetAt say who and when).
IF COL_LENGTH(N'dbo.ActivityTracking', N'Status') IS NULL
BEGIN
    ALTER TABLE dbo.ActivityTracking ADD
        BaselineSavedAt  DATETIME2(0) NULL,
        Status           VARCHAR(20) NULL CONSTRAINT CK_ActivityTracking_Status CHECK (Status IN
                         ('NotPlanned','NotYetStarted','DelayedStart','Started','Ongoing','Delayed','OnHold','Postponed',
                          'Completed','PartiallyCompleted','Cancelled')),
        StatusSetBy      VARCHAR(10) NULL CONSTRAINT CK_ActivityTracking_SetBy CHECK (StatusSetBy IN ('System','User')),
        StatusReason     NVARCHAR(500) NULL,
        StatusSetById    INT NULL CONSTRAINT FK_ActivityTracking_StatusUser FOREIGN KEY REFERENCES dbo.Users (UserId),
        StatusSetAt      DATETIME2(0) NULL,
        AchievedQuantity DECIMAL(18,2) NULL,
        ActualStart      DATE NULL,
        ActualEnd        DATE NULL,
        AtRisk           BIT NOT NULL CONSTRAINT DF_ActivityTracking_AtRisk DEFAULT 0;
END
GO
IF OBJECT_ID(N'dbo.CK_ActivityTracking_Actual', N'C') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD CONSTRAINT CK_ActivityTracking_Actual CHECK (ActualEnd IS NULL OR ActualStart IS NULL OR ActualEnd >= ActualStart);
GO

-- ------------------------------------------------------------ progress reports
IF OBJECT_ID(N'dbo.ActivityReports', N'U') IS NULL
BEGIN
    BEGIN TRAN;

    CREATE TABLE dbo.ActivityReports (
        ReportId        INT IDENTITY(1,1) CONSTRAINT PK_ActivityReports PRIMARY KEY,
        ProjectId       INT NOT NULL CONSTRAINT FK_ActivityReports_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
        PeriodKind      VARCHAR(10) NOT NULL CONSTRAINT CK_ActivityReports_Kind CHECK (PeriodKind IN ('Week','Month')),
        PeriodStart     DATE NOT NULL,
        PeriodEnd       DATE NOT NULL,
        WrittenById     INT NOT NULL CONSTRAINT FK_ActivityReports_Writer FOREIGN KEY REFERENCES dbo.Users (UserId),
        Status          VARCHAR(10) NOT NULL CONSTRAINT DF_ActivityReports_Status DEFAULT 'Draft'
                        CONSTRAINT CK_ActivityReports_Status CHECK (Status IN ('Draft','Submitted','Reviewed','Returned')),
        SubmittedAt     DATETIME2(0) NULL,
        ReviewedById    INT NULL CONSTRAINT FK_ActivityReports_Reviewer FOREIGN KEY REFERENCES dbo.Users (UserId),
        ReviewedAt      DATETIME2(0) NULL,
        ReviewComment   NVARCHAR(1000) NULL,
        Narrative       NVARCHAR(4000) NULL,
        CreatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityReports_At DEFAULT SYSDATETIME(),
        RowVersion      ROWVERSION NOT NULL,
        CONSTRAINT UQ_ActivityReports UNIQUE (ProjectId, WrittenById, PeriodStart, PeriodEnd),
        CONSTRAINT CK_ActivityReports_Period CHECK (PeriodEnd >= PeriodStart)
    );
    CREATE INDEX IX_ActivityReports_Writer ON dbo.ActivityReports (WrittenById);

    -- Page ticks of the two new pages (the same as Services/AppPages.cs). Who may write and review is also decided by the project team.
    INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
    SELECT r.RoleId, p.PageKey, 1
    FROM (VALUES (N'my-reports'), (N'reports-review')) AS p(PageKey)
    CROSS JOIN (VALUES (N'Finance Officer'), (N'Project Manager'), (N'Budget Approver'), (N'Admin Manager'),
                       (N'Procurement Officer'), (N'Staff'), (N'Store Keeper')) AS v(RoleName)
    JOIN dbo.Roles r ON r.RoleName = v.RoleName
    WHERE NOT EXISTS (SELECT 1 FROM dbo.RolePageAccess a WHERE a.RoleId = r.RoleId AND a.PageKey = p.PageKey);

    COMMIT;
END
GO

IF OBJECT_ID(N'dbo.ActivityReportLines', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ActivityReportLines (
        ReportLineId     INT IDENTITY(1,1) CONSTRAINT PK_ActivityReportLines PRIMARY KEY,
        ReportId         INT NOT NULL CONSTRAINT FK_ActivityReportLines_Report FOREIGN KEY REFERENCES dbo.ActivityReports (ReportId) ON DELETE CASCADE,
        BudgetLineId     INT NOT NULL CONSTRAINT FK_ActivityReportLines_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
        AchievedQuantity DECIMAL(18,2) NULL,
        Narrative        NVARCHAR(2000) NULL,
        StatusAtTime     VARCHAR(20) NULL,     -- the line's status when the report was submitted
        CONSTRAINT UQ_ActivityReportLines UNIQUE (ReportId, BudgetLineId),
        CONSTRAINT CK_ActivityReportLines_Qty CHECK (AchievedQuantity IS NULL OR AchievedQuantity >= 0)
    );
    CREATE INDEX IX_ActivityReportLines_Line ON dbo.ActivityReportLines (BudgetLineId);
END
GO

-- ------------------------------------------------------------ notes on a line or a group (the group path, '' below its level)
IF OBJECT_ID(N'dbo.ActivityNotes', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ActivityNotes (
        NoteId          INT IDENTITY(1,1) CONSTRAINT PK_ActivityNotes PRIMARY KEY,
        ProjectId       INT NOT NULL CONSTRAINT FK_ActivityNotes_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
        BudgetLineId    INT NULL CONSTRAINT FK_ActivityNotes_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
        BudgetGroup     NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityNotes_G1 DEFAULT N'',
        BudgetGroup2    NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityNotes_G2 DEFAULT N'',
        BudgetGroup3    NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityNotes_G3 DEFAULT N'',
        Body            NVARCHAR(2000) NOT NULL,
        WrittenById     INT NOT NULL CONSTRAINT FK_ActivityNotes_Writer FOREIGN KEY REFERENCES dbo.Users (UserId),
        WrittenAt       DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityNotes_At DEFAULT SYSDATETIME(),
        EditedAt        DATETIME2(0) NULL,
        RowVersion      ROWVERSION NOT NULL,
        CONSTRAINT CK_ActivityNotes_Body CHECK (LEN(LTRIM(RTRIM(Body))) > 0),
        CONSTRAINT CK_ActivityNotes_Target CHECK (
            (BudgetLineId IS NOT NULL AND BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')
         OR (BudgetLineId IS NULL AND (BudgetGroup <> N'' OR BudgetGroup2 <> N'' OR BudgetGroup3 <> N'')))
    );
    CREATE INDEX IX_ActivityNotes_Project ON dbo.ActivityNotes (ProjectId, BudgetLineId);
END
GO

SET NOEXEC OFF;
GO

-- Quick check: the new tables and the page ticks of the two new pages
SELECT (SELECT COUNT(*) FROM sys.tables WHERE name IN (N'ActivityWeeks', N'ActivityReports', N'ActivityReportLines', N'ActivityNotes')) AS NewTables,
       COL_LENGTH(N'dbo.ActivityTracking', N'Status') AS StatusColumn,
       (SELECT COUNT(*) FROM dbo.RolePageAccess WHERE PageKey IN (N'my-reports', N'reports-review')) AS NewPageTicks;
GO
