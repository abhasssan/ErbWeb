/* ============================================================
   Run this on ERB6 if the Roles table already has roles named
   "Finance" and "Procurement" from the first version of the web app.
   It renames them and adds the roles the approval routes use.
   Administrator stays a system-administration role: do not add it to any approval step.
   Safe to run twice.
   ============================================================ */
USE ERB6;
GO

UPDATE dbo.Roles SET RoleName = N'Finance Officer'
WHERE RoleName = N'Finance'
  AND NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE RoleName = N'Finance Officer');

UPDATE dbo.Roles SET RoleName = N'Procurement Officer'
WHERE RoleName = N'Procurement'
  AND NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE RoleName = N'Procurement Officer');
GO

INSERT INTO dbo.Roles (RoleName)
SELECT v.RoleName
FROM (VALUES (N'Administrator'), (N'Finance Officer'), (N'Procurement Officer'),
             (N'Budget Approver'), (N'Project Manager'), (N'Admin Manager'), (N'Staff')) AS v(RoleName)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Roles r WHERE r.RoleName = v.RoleName);
GO

-- Check: no approval step should allow the Administrator role
SELECT s.TemplateStepId, s.StepName
FROM dbo.WorkflowStepRoles sr
JOIN dbo.WorkflowTemplateSteps s ON s.TemplateStepId = sr.TemplateStepId
JOIN dbo.Roles r ON r.RoleId = sr.RoleId
WHERE r.RoleName = N'Administrator';   -- expect zero rows
GO
