/* ============================================================
   Run this after ngo_procurement_alter_37_hr_module.sql.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   First page ticks for the HR pages. The keys must be the same as in AppPages.cs.
   Ticks an administrator already set are kept. Safe to run twice, but a tick removed on the Roles page comes back.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.HrEmployeeProfiles', N'U') IS NULL OR COL_LENGTH(N'dbo.RolePageAccess', N'PageKey') IS NULL
   OR COL_LENGTH(N'dbo.RolePageAccess', N'CanEdit') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_37_hr_module.sql first, and check the columns of RolePageAccess. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

DECLARE @ticks TABLE (PageKey NVARCHAR(50) NOT NULL, RoleName NVARCHAR(100) NOT NULL, CanEdit BIT NOT NULL);
INSERT INTO @ticks (PageKey, RoleName, CanEdit) VALUES
    -- everyone reaches their own leave and timesheet; seeing other people's depends on being their supervisor or on hr-employees
    (N'hr-leave',         N'Staff', 1), (N'hr-leave',         N'Store Keeper', 1), (N'hr-leave',         N'Procurement Officer', 1),
    (N'hr-leave',         N'Budget Approver', 1), (N'hr-leave', N'Project Manager', 1), (N'hr-leave',     N'Finance Officer', 1), (N'hr-leave', N'Admin Manager', 1),
    (N'hr-timesheets',    N'Staff', 1), (N'hr-timesheets',    N'Store Keeper', 1), (N'hr-timesheets',    N'Procurement Officer', 1),
    (N'hr-timesheets',    N'Budget Approver', 1), (N'hr-timesheets', N'Project Manager', 1), (N'hr-timesheets', N'Finance Officer', 1), (N'hr-timesheets', N'Admin Manager', 1),
    (N'hr-employees',     N'Admin Manager', 1), (N'hr-employees',  N'Finance Officer', 0),
    (N'hr-salaries',      N'Admin Manager', 1), (N'hr-salaries',   N'Finance Officer', 1),   -- who sees and changes salaries
    (N'hr-promotions',    N'Admin Manager', 1), (N'hr-promotions', N'Finance Officer', 0),
    (N'hr-reports',       N'Admin Manager', 0), (N'hr-reports',    N'Finance Officer', 0),
    (N'hr-project-costs', N'Finance Officer', 1), (N'hr-project-costs', N'Admin Manager', 0),  -- Edit = charge salaries to budgets
    (N'hr-settings',      N'Admin Manager', 1);

INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
SELECT r.RoleId, t.PageKey, t.CanEdit
FROM @ticks t
JOIN dbo.Roles r ON r.RoleName = t.RoleName
WHERE NOT EXISTS (SELECT 1 FROM dbo.RolePageAccess x WHERE x.RoleId = r.RoleId AND x.PageKey = t.PageKey);

SELECT N'HR page ticks are ready.' AS Result,
       (SELECT COUNT(*) FROM dbo.RolePageAccess WHERE PageKey LIKE N'hr-%') AS HrTicks,
       (SELECT COUNT(DISTINCT t.RoleName) FROM @ticks t WHERE NOT EXISTS (SELECT 1 FROM dbo.Roles r WHERE r.RoleName = t.RoleName)) AS RolesNotFound;
GO

SET NOEXEC OFF;
GO
