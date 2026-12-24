/* ============================================================
   Run this on ERB6 ONLY if the tables already exist, after ngo_procurement_alter_07.
   A fresh database does not need it, because the main script already contains these changes.

   Adds:
     1) Budget group and Sub-activity on the budget lines (the project's master budget).
     2) Sub-budgets (a named part of the master budget for one quarter) and their lines.
     3) SubBudgetLineId on request / order items, payment voucher lines and settlement lines.
   Existing documents keep SubBudgetLineId empty and go on working against the master budget.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;   -- needed on tables with persisted computed columns or filtered indexes (sqlcmd turns it off)
GO

IF OBJECT_ID(N'dbo.AdvanceSettlementLines', N'U') IS NULL
BEGIN
    RAISERROR (N'Run alter_02 to alter_07 first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------
-- 1) Master budget: two new columns
-- ------------------------------------------------------------
IF COL_LENGTH(N'dbo.BudgetLines', N'BudgetGroup') IS NULL
    ALTER TABLE dbo.BudgetLines ADD BudgetGroup NVARCHAR(150) NULL;
IF COL_LENGTH(N'dbo.BudgetLines', N'SubActivity') IS NULL
    ALTER TABLE dbo.BudgetLines ADD SubActivity NVARCHAR(300) NULL;
GO

-- ------------------------------------------------------------
-- 2) Sub-budgets
--    Draft and Open sub-budgets reserve their full line amounts on the master budget.
--    A Closed one keeps only what is committed and spent; the rest is free to allocate again.
-- ------------------------------------------------------------
IF OBJECT_ID(N'dbo.SubBudgets', N'U') IS NULL
CREATE TABLE dbo.SubBudgets (
    SubBudgetId     INT IDENTITY(1,1) PRIMARY KEY,
    ProjectId       INT NOT NULL REFERENCES dbo.Projects(ProjectId),
    SubBudgetName   NVARCHAR(150) NOT NULL,                -- entered by the user
    BudgetYear      INT NOT NULL,
    BudgetQuarter   INT NOT NULL,
    Notes           NVARCHAR(1000) NULL,
    Status          NVARCHAR(20) NOT NULL DEFAULT N'Draft',
    CreatedById     INT NOT NULL REFERENCES dbo.Users(UserId),
    CreatedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    UpdatedAt       DATETIME2 NULL,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT UQ_SubBudgets_Name UNIQUE (ProjectId, SubBudgetName),
    CONSTRAINT UQ_SubBudgets_IdProject UNIQUE (SubBudgetId, ProjectId),   -- used by SubBudgetLines
    CONSTRAINT CK_SubBudgets_Year    CHECK (BudgetYear BETWEEN 2000 AND 2100),
    CONSTRAINT CK_SubBudgets_Quarter CHECK (BudgetQuarter BETWEEN 1 AND 4),
    CONSTRAINT CK_SubBudgets_Status  CHECK (Status IN (N'Draft', N'Open', N'Closed'))
);
GO

-- The two composite keys make the database reject a line taken from another project's master budget.
IF OBJECT_ID(N'dbo.SubBudgetLines', N'U') IS NULL
CREATE TABLE dbo.SubBudgetLines (
    SubBudgetLineId INT IDENTITY(1,1) PRIMARY KEY,
    SubBudgetId     INT NOT NULL,
    ProjectId       INT NOT NULL,
    BudgetLineId    INT NOT NULL,                          -- the master budget line it is taken from
    Amount          DECIMAL(18,2) NOT NULL,                -- partial amount, in the master line's currency
    CommittedAmount DECIMAL(18,2) NOT NULL DEFAULT 0,
    SpentAmount     DECIMAL(18,2) NOT NULL DEFAULT 0,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT FK_SBL_SubBudget FOREIGN KEY (SubBudgetId, ProjectId)
        REFERENCES dbo.SubBudgets (SubBudgetId, ProjectId) ON DELETE CASCADE,
    CONSTRAINT FK_SBL_BudgetLine FOREIGN KEY (BudgetLineId, ProjectId)
        REFERENCES dbo.BudgetLines (BudgetLineId, ProjectId),
    CONSTRAINT UQ_SBL_Line UNIQUE (SubBudgetId, BudgetLineId),
    CONSTRAINT UQ_SBL_IdBudgetLine UNIQUE (SubBudgetLineId, BudgetLineId),   -- used by the document lines
    CONSTRAINT CK_SBL_Amounts CHECK (Amount >= 0 AND CommittedAmount >= 0 AND SpentAmount >= 0)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SBL_BudgetLine' AND object_id = OBJECT_ID(N'dbo.SubBudgetLines'))
    CREATE INDEX IX_SBL_BudgetLine ON dbo.SubBudgetLines (BudgetLineId);
GO

-- ------------------------------------------------------------
-- 3) Document lines point to the sub-budget line they take money from.
--    The composite foreign key keeps it on the same master budget line.
-- ------------------------------------------------------------
IF COL_LENGTH(N'dbo.PurchaseDocumentItems', N'SubBudgetLineId') IS NULL
    ALTER TABLE dbo.PurchaseDocumentItems ADD SubBudgetLineId INT NULL;
IF COL_LENGTH(N'dbo.PaymentVoucherLines', N'SubBudgetLineId') IS NULL
    ALTER TABLE dbo.PaymentVoucherLines ADD SubBudgetLineId INT NULL;
IF COL_LENGTH(N'dbo.AdvanceSettlementLines', N'SubBudgetLineId') IS NULL
    ALTER TABLE dbo.AdvanceSettlementLines ADD SubBudgetLineId INT NULL;
GO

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

SET NOEXEC OFF;
GO
