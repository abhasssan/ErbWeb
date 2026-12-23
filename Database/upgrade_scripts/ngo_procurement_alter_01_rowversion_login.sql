/* ============================================================
   Run this on ERB6 ONLY if you already created the tables from an earlier
   version of ngo_procurement_schema.sql. A fresh database does not need it,
   because the main script already contains these columns.
   Safe to run twice.
   ============================================================ */
USE ERB6;
GO

-- RowVersion for optimistic concurrency (two people editing the same record)
IF COL_LENGTH('dbo.PurchaseDocuments', 'RowVersion') IS NULL ALTER TABLE dbo.PurchaseDocuments ADD RowVersion ROWVERSION NOT NULL;
IF COL_LENGTH('dbo.PaymentVouchers',   'RowVersion') IS NULL ALTER TABLE dbo.PaymentVouchers   ADD RowVersion ROWVERSION NOT NULL;
IF COL_LENGTH('dbo.BudgetLines',       'RowVersion') IS NULL ALTER TABLE dbo.BudgetLines       ADD RowVersion ROWVERSION NOT NULL;
IF COL_LENGTH('dbo.WorkflowTasks',     'RowVersion') IS NULL ALTER TABLE dbo.WorkflowTasks     ADD RowVersion ROWVERSION NOT NULL;
IF COL_LENGTH('dbo.Projects',          'RowVersion') IS NULL ALTER TABLE dbo.Projects          ADD RowVersion ROWVERSION NOT NULL;
IF COL_LENGTH('dbo.Suppliers',         'RowVersion') IS NULL ALTER TABLE dbo.Suppliers         ADD RowVersion ROWVERSION NOT NULL;
IF COL_LENGTH('dbo.Users',             'RowVersion') IS NULL ALTER TABLE dbo.Users             ADD RowVersion ROWVERSION NOT NULL;
GO

-- Login columns on Users
IF COL_LENGTH('dbo.Users', 'PasswordHash')     IS NULL ALTER TABLE dbo.Users ADD PasswordHash NVARCHAR(500) NULL;
IF COL_LENGTH('dbo.Users', 'FailedLoginCount') IS NULL ALTER TABLE dbo.Users ADD FailedLoginCount INT NOT NULL CONSTRAINT DF_Users_FailedLoginCount DEFAULT 0;
IF COL_LENGTH('dbo.Users', 'LockoutEnd')       IS NULL ALTER TABLE dbo.Users ADD LockoutEnd DATETIME2 NULL;   -- UTC
IF COL_LENGTH('dbo.Users', 'LastLoginAt')      IS NULL ALTER TABLE dbo.Users ADD LastLoginAt DATETIME2 NULL;  -- UTC
GO
