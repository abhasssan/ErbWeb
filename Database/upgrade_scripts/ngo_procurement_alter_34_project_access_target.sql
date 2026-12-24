/* ============================================================
   Run this after ngo_procurement_alter_33_progress_voice.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Two changes for the tracking tools. They are for REPORTING ONLY: they never change accounts, budget amounts or documents.
   No existing row is changed or deleted.

   1. "See all projects" (page key 'all-projects' of the Roles page). In the tracking tools (activity tracker, dashboard,
      project team, indicator tracking, progress reports, issues, monthly snapshots and the DIP export, reminders) a user sees
      a project only when they are an active member of its project team (Project team page: active, and today between the
      start and end dates), unless their role has this tick. Purchasing, budget and finance pages are not affected.
      The tick is given to Finance Officer and Admin Manager (the Administrator always sees everything).
      It is inserted only the first time the script runs, so running it again never brings back a tick that was taken away.

   2. ActivityTracking.TrackingTarget: the target of a line in the tracking tools. NULL = the line's budget quantity
      (BudgetLines.UnitQuantity). Setting it never changes BudgetLines.UnitQuantity, which purchasing uses for its
      over-quantity warnings.

   Relations (foreign keys) added: none.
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

IF OBJECT_ID(N'dbo.RolePageAccess', N'U') IS NULL OR COL_LENGTH(N'dbo.ActivityTracking', N'ProgressReviewed') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_26 and alter_28 up to alter_33 first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------ 1 and 2, the first time only
BEGIN TRAN;
IF COL_LENGTH(N'dbo.ActivityTracking', N'TrackingTarget') IS NULL
BEGIN
    INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
    SELECT r.RoleId, N'all-projects', 0
    FROM (VALUES (N'Finance Officer'), (N'Admin Manager')) AS v(RoleName)
    JOIN dbo.Roles r ON r.RoleName = v.RoleName
    WHERE NOT EXISTS (SELECT 1 FROM dbo.RolePageAccess a WHERE a.RoleId = r.RoleId AND a.PageKey = N'all-projects');

    ALTER TABLE dbo.ActivityTracking ADD TrackingTarget DECIMAL(18,2) NULL;
END
COMMIT;
GO

IF OBJECT_ID(N'dbo.CK_ActivityTracking_TrackingTarget', N'C') IS NULL
    ALTER TABLE dbo.ActivityTracking ADD CONSTRAINT CK_ActivityTracking_TrackingTarget CHECK (TrackingTarget IS NULL OR TrackingTarget > 0);
GO

-- quick check: expect 1, 1, and the roles that see all projects
SELECT
    (SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.ActivityTracking') AND name = N'TrackingTarget') AS TargetColumn,
    (SELECT COUNT(*) FROM sys.check_constraints WHERE name = N'CK_ActivityTracking_TrackingTarget') AS TargetRule,
    ISNULL((SELECT STRING_AGG(r.RoleName, N', ') FROM dbo.RolePageAccess a JOIN dbo.Roles r ON r.RoleId = a.RoleId
            WHERE a.PageKey = N'all-projects'), N'') AS SeeAllProjects;
GO
SET NOEXEC OFF;
GO
