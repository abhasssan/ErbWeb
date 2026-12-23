/* ============================================================
   Run this on ERB6 after ngo_procurement_alter_08 when BudgetLines / SubBudgets / SubBudgetLines
   were created or re-created by hand and are missing the keys and checks of the main script.
   A fresh database built from ERB6_01_full_database.sql does not need it.

   Brings the live tables in line with ERB6_01_full_database.sql:
     1) BudgetLines   : column sizes, FK to Projects, FK_BL_Account (Expense accounts only)
     2) SubBudgets    : column sizes, defaults, FKs to Projects / Users, unique keys, checks
     3) SubBudgetLines: composite FKs (same project) to SubBudgets and BudgetLines, unique keys, check
     4) PR/PO items, payment voucher lines, settlement lines -> SubBudgetLines (same master line)
   Take a backup first. Safe to run twice. Everything runs in one transaction.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.SubBudgetLines', N'U') IS NULL
BEGIN
    RAISERROR (N'Run alter_08 first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

BEGIN TRANSACTION;
GO

-- ------------------------------------------------------------
-- 1) BudgetLines
-- ------------------------------------------------------------
IF COL_LENGTH(N'dbo.BudgetLines', N'BudgetGroup') < 300
    ALTER TABLE dbo.BudgetLines ALTER COLUMN BudgetGroup NVARCHAR(150) NULL;
IF COL_LENGTH(N'dbo.BudgetLines', N'SubActivity') < 600
    ALTER TABLE dbo.BudgetLines ALTER COLUMN SubActivity NVARCHAR(300) NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'dbo.BudgetLines')
                                               AND referenced_object_id = OBJECT_ID(N'dbo.Projects'))
    ALTER TABLE dbo.BudgetLines ADD CONSTRAINT FK__BudgetLin__Proje__5FB337D6
        FOREIGN KEY (ProjectId) REFERENCES dbo.Projects (ProjectId);
IF OBJECT_ID(N'dbo.FK_BL_Account', N'F') IS NULL
    ALTER TABLE dbo.BudgetLines ADD CONSTRAINT FK_BL_Account
        FOREIGN KEY (AccountId, BudgetAccountType) REFERENCES dbo.ChartOfAccounts (AccountId, AccountType);
GO

-- ------------------------------------------------------------
-- 2) SubBudgets
-- ------------------------------------------------------------
IF COL_LENGTH(N'dbo.SubBudgets', N'SubBudgetName') <> 300
    ALTER TABLE dbo.SubBudgets ALTER COLUMN SubBudgetName NVARCHAR(150) NOT NULL;
IF COL_LENGTH(N'dbo.SubBudgets', N'Notes') <> 2000
    ALTER TABLE dbo.SubBudgets ALTER COLUMN Notes NVARCHAR(1000) NULL;
IF COL_LENGTH(N'dbo.SubBudgets', N'Status') <> 40
    ALTER TABLE dbo.SubBudgets ALTER COLUMN Status NVARCHAR(20) NOT NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.default_constraints d JOIN sys.columns c ON c.object_id = d.parent_object_id AND c.column_id = d.parent_column_id
               WHERE d.parent_object_id = OBJECT_ID(N'dbo.SubBudgets') AND c.name = N'Status')
    ALTER TABLE dbo.SubBudgets ADD CONSTRAINT DF_SubBudgets_Status DEFAULT N'Draft' FOR Status;
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints d JOIN sys.columns c ON c.object_id = d.parent_object_id AND c.column_id = d.parent_column_id
               WHERE d.parent_object_id = OBJECT_ID(N'dbo.SubBudgets') AND c.name = N'CreatedAt')
    ALTER TABLE dbo.SubBudgets ADD CONSTRAINT DF_SubBudgets_CreatedAt DEFAULT SYSDATETIME() FOR CreatedAt;
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'dbo.SubBudgets')
                                               AND referenced_object_id = OBJECT_ID(N'dbo.Projects'))
    ALTER TABLE dbo.SubBudgets ADD CONSTRAINT FK_SubBudgets_Project
        FOREIGN KEY (ProjectId) REFERENCES dbo.Projects (ProjectId);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'dbo.SubBudgets')
                                               AND referenced_object_id = OBJECT_ID(N'dbo.Users'))
    ALTER TABLE dbo.SubBudgets ADD CONSTRAINT FK_SubBudgets_CreatedBy
        FOREIGN KEY (CreatedById) REFERENCES dbo.Users (UserId);
IF OBJECT_ID(N'dbo.UQ_SubBudgets_Name', N'UQ') IS NULL
    ALTER TABLE dbo.SubBudgets ADD CONSTRAINT UQ_SubBudgets_Name UNIQUE (ProjectId, SubBudgetName);
IF OBJECT_ID(N'dbo.UQ_SubBudgets_IdProject', N'UQ') IS NULL
    ALTER TABLE dbo.SubBudgets ADD CONSTRAINT UQ_SubBudgets_IdProject UNIQUE (SubBudgetId, ProjectId);
IF OBJECT_ID(N'dbo.CK_SubBudgets_Year', N'C') IS NULL
    ALTER TABLE dbo.SubBudgets ADD CONSTRAINT CK_SubBudgets_Year CHECK (BudgetYear BETWEEN 2000 AND 2100);
IF OBJECT_ID(N'dbo.CK_SubBudgets_Quarter', N'C') IS NULL
    ALTER TABLE dbo.SubBudgets ADD CONSTRAINT CK_SubBudgets_Quarter CHECK (BudgetQuarter BETWEEN 1 AND 4);
IF OBJECT_ID(N'dbo.CK_SubBudgets_Status', N'C') IS NULL
    ALTER TABLE dbo.SubBudgets ADD CONSTRAINT CK_SubBudgets_Status CHECK (Status IN (N'Draft', N'Open', N'Closed'));
GO

-- ------------------------------------------------------------
-- 3) SubBudgetLines: replace the single-column FK with the composite ones (same project)
-- ------------------------------------------------------------
IF OBJECT_ID(N'dbo.FK_SubBudgetLines_SubBudgets', N'F') IS NOT NULL
    ALTER TABLE dbo.SubBudgetLines DROP CONSTRAINT FK_SubBudgetLines_SubBudgets;
IF OBJECT_ID(N'dbo.FK_SBL_SubBudget', N'F') IS NULL
    ALTER TABLE dbo.SubBudgetLines ADD CONSTRAINT FK_SBL_SubBudget
        FOREIGN KEY (SubBudgetId, ProjectId) REFERENCES dbo.SubBudgets (SubBudgetId, ProjectId) ON DELETE CASCADE;
IF OBJECT_ID(N'dbo.FK_SBL_BudgetLine', N'F') IS NULL
    ALTER TABLE dbo.SubBudgetLines ADD CONSTRAINT FK_SBL_BudgetLine
        FOREIGN KEY (BudgetLineId, ProjectId) REFERENCES dbo.BudgetLines (BudgetLineId, ProjectId);
IF OBJECT_ID(N'dbo.UQ_SBL_Line', N'UQ') IS NULL
    ALTER TABLE dbo.SubBudgetLines ADD CONSTRAINT UQ_SBL_Line UNIQUE (SubBudgetId, BudgetLineId);
IF OBJECT_ID(N'dbo.UQ_SBL_IdBudgetLine', N'UQ') IS NULL
    ALTER TABLE dbo.SubBudgetLines ADD CONSTRAINT UQ_SBL_IdBudgetLine UNIQUE (SubBudgetLineId, BudgetLineId);
IF OBJECT_ID(N'dbo.CK_SBL_Amounts', N'C') IS NULL
    ALTER TABLE dbo.SubBudgetLines ADD CONSTRAINT CK_SBL_Amounts
        CHECK (Amount >= 0 AND CommittedAmount >= 0 AND SpentAmount >= 0);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SBL_BudgetLine' AND object_id = OBJECT_ID(N'dbo.SubBudgetLines'))
    CREATE INDEX IX_SBL_BudgetLine ON dbo.SubBudgetLines (BudgetLineId);
GO

-- ------------------------------------------------------------
-- 4) Document lines -> sub-budget line on the same master budget line
-- ------------------------------------------------------------
IF OBJECT_ID(N'dbo.FK_PDI_SubBudgetLine', N'F') IS NULL
    ALTER TABLE dbo.PurchaseDocumentItems ADD CONSTRAINT FK_PDI_SubBudgetLine
        FOREIGN KEY (SubBudgetLineId, BudgetLineId) REFERENCES dbo.SubBudgetLines (SubBudgetLineId, BudgetLineId);
IF OBJECT_ID(N'dbo.FK_PVL_SubBudgetLine', N'F') IS NULL
    ALTER TABLE dbo.PaymentVoucherLines ADD CONSTRAINT FK_PVL_SubBudgetLine
        FOREIGN KEY (SubBudgetLineId, BudgetLineId) REFERENCES dbo.SubBudgetLines (SubBudgetLineId, BudgetLineId);
IF OBJECT_ID(N'dbo.FK_ASL_SubBudgetLine', N'F') IS NULL
    ALTER TABLE dbo.AdvanceSettlementLines ADD CONSTRAINT FK_ASL_SubBudgetLine
        FOREIGN KEY (SubBudgetLineId, BudgetLineId) REFERENCES dbo.SubBudgetLines (SubBudgetLineId, BudgetLineId);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PDI_SubBudget' AND object_id = OBJECT_ID(N'dbo.PurchaseDocumentItems'))
    CREATE INDEX IX_PDI_SubBudget ON dbo.PurchaseDocumentItems (SubBudgetLineId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PVL_SubBudget' AND object_id = OBJECT_ID(N'dbo.PaymentVoucherLines'))
    CREATE INDEX IX_PVL_SubBudget ON dbo.PaymentVoucherLines (SubBudgetLineId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SettlementLine_SubBudget' AND object_id = OBJECT_ID(N'dbo.AdvanceSettlementLines'))
    CREATE INDEX IX_SettlementLine_SubBudget ON dbo.AdvanceSettlementLines (SubBudgetLineId);
GO

COMMIT TRANSACTION;
GO
SET NOEXEC OFF;
GO
