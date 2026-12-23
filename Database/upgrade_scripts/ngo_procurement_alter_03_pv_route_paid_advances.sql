/* ============================================================
   Run this on ERB6 ONLY if you already created the tables from an earlier version
   of the script (after running alter_02). A fresh database does not need it,
   because the main script already contains these changes.

   Adds: the approval route for payment vouchers (PV) and the paid-advances report views.
   Safe to run twice.
   ============================================================ */
USE ERB6;
GO

-- ------------------------------------------------------------
-- 1) Approval route for payment vouchers: same three steps, all amounts
-- ------------------------------------------------------------
INSERT INTO dbo.Roles (RoleName)
SELECT v.RoleName
FROM (VALUES (N'Budget Approver'), (N'Project Manager'), (N'Admin Manager')) AS v(RoleName)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Roles r WHERE r.RoleName = v.RoleName);
GO

IF NOT EXISTS (SELECT 1 FROM dbo.WorkflowTemplates WHERE DocType = 'PV')
BEGIN
    DECLARE @TemplateId INT, @StepId INT;

    INSERT INTO dbo.WorkflowTemplates (DocType, TemplateName) VALUES ('PV', N'PV standard route');
    SET @TemplateId = SCOPE_IDENTITY();

    -- Step 1: the person who prepared the voucher signs (no role rows)
    INSERT INTO dbo.WorkflowTemplateSteps (TemplateId, StepOrder, StepName, ActionType)
    VALUES (@TemplateId, 1, N'Prepared By', 'Sign');

    INSERT INTO dbo.WorkflowTemplateSteps (TemplateId, StepOrder, StepName, ActionType)
    VALUES (@TemplateId, 2, N'Budget Approver', 'Approve');
    SET @StepId = SCOPE_IDENTITY();
    INSERT INTO dbo.WorkflowStepRoles (TemplateStepId, RoleId)
    SELECT @StepId, RoleId FROM dbo.Roles WHERE RoleName = N'Budget Approver';

    INSERT INTO dbo.WorkflowTemplateSteps (TemplateId, StepOrder, StepName, ActionType)
    VALUES (@TemplateId, 3, N'Project Manager / Admin Manager', 'Approve');
    SET @StepId = SCOPE_IDENTITY();
    INSERT INTO dbo.WorkflowStepRoles (TemplateStepId, RoleId)
    SELECT @StepId, RoleId FROM dbo.Roles WHERE RoleName IN (N'Project Manager', N'Admin Manager');
END
GO

-- ------------------------------------------------------------
-- 2) Report: paid advances (voucher Paid or Closed)
-- ------------------------------------------------------------
CREATE OR ALTER VIEW dbo.vPaidAdvances AS
SELECT  a.AdvanceId,
        a.AdvanceNumber,
        a.RequesterId                                        AS EmployeeId,
        u.FullName                                           AS EmployeeName,
        p.ProjectCode,
        l.LocationName,
        a.Purpose,
        a.Amount,
        a.Currency,
        a.AdvanceDate,
        a.Status                                             AS AdvanceStatus,
        pv.PVId,
        pv.PVNumber,
        pv.Status                                            AS VoucherStatus,
        COALESCE(pv.PaymentDate, pv.PVDate)                  AS PaidOn,
        pv.PaymentMethod,
        pv.PaymentReference,
        DATEDIFF(DAY, COALESCE(pv.PaymentDate, pv.PVDate), CAST(SYSDATETIME() AS DATE)) AS DaysSincePaid
FROM    dbo.Advances a
JOIN    dbo.PaymentVouchers pv ON pv.AdvanceId = a.AdvanceId AND pv.Status IN ('Paid','Closed')
JOIN    dbo.Users u            ON u.UserId = a.RequesterId
LEFT JOIN dbo.Projects  p      ON p.ProjectId = a.ProjectId
LEFT JOIN dbo.Locations l      ON l.LocationId = a.LocationId;
GO

CREATE OR ALTER VIEW dbo.vPaidAdvancesByEmployee AS
SELECT  EmployeeId,
        EmployeeName,
        Currency,
        COUNT(*)            AS AdvanceCount,
        SUM(Amount)         AS TotalPaid,
        MIN(PaidOn)         AS FirstPaidOn,
        MAX(PaidOn)         AS LastPaidOn
FROM    dbo.vPaidAdvances
GROUP BY EmployeeId, EmployeeName, Currency;
GO
