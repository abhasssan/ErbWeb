/* ============================================================
   Run this on ERB6 after ngo_procurement_alter_09.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   Simple stock management for drugs and non-medical items:
     1) Store Keeper role
     2) StockItems     : the item list (Drug or NonMedical). Drugs are tracked by batch and expiry date.
     3) StockIssues    : request to take items out of a store. Approved by a Project Manager (workflow type SI),
        StockIssueLines  then handed out by the store keeper.
     4) StockMovements : every change of stock (Receipt +, Issue -, Adjustment +/-). Stock on hand = sum of movements.
     5) Workflow type SI, its approval route (Requester -> Project Manager) and the inbox view.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

-- ------------------------------------------------------------
-- 1) Role
-- ------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE RoleName = N'Store Keeper')
    INSERT INTO dbo.Roles (RoleName) VALUES (N'Store Keeper');
GO

-- ------------------------------------------------------------
-- 2) Items
-- ------------------------------------------------------------
IF OBJECT_ID(N'dbo.StockItems', N'U') IS NULL
CREATE TABLE dbo.StockItems (
    StockItemId     INT IDENTITY(1,1) PRIMARY KEY,
    ItemCode        NVARCHAR(30)  NOT NULL,
    ItemName        NVARCHAR(200) NOT NULL,
    Category        NVARCHAR(20)  NOT NULL,                 -- Drug or NonMedical
    Unit            NVARCHAR(30)  NOT NULL,                 -- tablet, box, bottle, piece ...
    ReorderLevel    DECIMAL(18,3) NOT NULL DEFAULT 0,       -- low-stock warning when the total on hand falls to this
    IsActive        BIT NOT NULL DEFAULT 1,
    Notes           NVARCHAR(500) NULL,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT UQ_StockItems_Code UNIQUE (ItemCode),
    CONSTRAINT CK_StockItems_Category CHECK (Category IN (N'Drug', N'NonMedical')),
    CONSTRAINT CK_StockItems_Reorder CHECK (ReorderLevel >= 0)
);
GO

-- ------------------------------------------------------------
-- 3) Issue requests (taking items from a store)
-- ------------------------------------------------------------
IF OBJECT_ID(N'dbo.StockIssues', N'U') IS NULL
CREATE TABLE dbo.StockIssues (
    IssueId         INT IDENTITY(1,1) PRIMARY KEY,
    IssueNumber     NVARCHAR(30) NOT NULL,                  -- SI-2026-0001
    LocationId      INT NOT NULL REFERENCES dbo.Locations(LocationId),   -- the store the items are taken from
    ProjectId       INT NULL REFERENCES dbo.Projects(ProjectId),
    RequestedById   INT NOT NULL REFERENCES dbo.Users(UserId),
    RequestDate     DATE NOT NULL DEFAULT CAST(SYSDATETIME() AS DATE),
    Purpose         NVARCHAR(1000) NOT NULL,
    Priority        NVARCHAR(10) NOT NULL DEFAULT N'Normal',
    Status          NVARCHAR(20) NOT NULL DEFAULT N'Draft',
    CurrentHolderId INT NULL REFERENCES dbo.Users(UserId),
    IssuedById      INT NULL REFERENCES dbo.Users(UserId),
    IssuedAt        DATETIME2 NULL,
    CreatedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    UpdatedAt       DATETIME2 NULL,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT UQ_StockIssues_Number UNIQUE (IssueNumber),
    CONSTRAINT CK_StockIssues_Priority CHECK (Priority IN (N'Normal', N'Urgent')),
    CONSTRAINT CK_StockIssues_Status CHECK (Status IN (N'Draft', N'Submitted', N'Returned', N'Approved', N'Rejected', N'Issued', N'Cancelled')),
    CONSTRAINT CK_StockIssues_Issued CHECK (
        (Status = N'Issued' AND IssuedAt IS NOT NULL AND IssuedById IS NOT NULL)
     OR (Status <> N'Issued' AND IssuedAt IS NULL AND IssuedById IS NULL))
);
GO

IF OBJECT_ID(N'dbo.StockIssueLines', N'U') IS NULL
CREATE TABLE dbo.StockIssueLines (
    IssueLineId     INT IDENTITY(1,1) PRIMARY KEY,
    IssueId         INT NOT NULL REFERENCES dbo.StockIssues(IssueId) ON DELETE CASCADE,
    LineNumber      INT NOT NULL,
    StockItemId     INT NOT NULL REFERENCES dbo.StockItems(StockItemId),
    Quantity        DECIMAL(18,3) NOT NULL,                 -- requested and approved
    IssuedQuantity  DECIMAL(18,3) NULL,                     -- handed out by the store keeper (at most the approved quantity)
    Notes           NVARCHAR(300) NULL,
    CONSTRAINT UQ_StockIssueLines_Line UNIQUE (IssueId, LineNumber),
    CONSTRAINT UQ_StockIssueLines_Item UNIQUE (IssueId, StockItemId),
    CONSTRAINT CK_StockIssueLines_Qty CHECK (Quantity > 0 AND (IssuedQuantity IS NULL OR (IssuedQuantity >= 0 AND IssuedQuantity <= Quantity)))
);
GO

-- ------------------------------------------------------------
-- 4) Movements: the stock ledger
-- ------------------------------------------------------------
IF OBJECT_ID(N'dbo.StockMovements', N'U') IS NULL
CREATE TABLE dbo.StockMovements (
    MovementId      INT IDENTITY(1,1) PRIMARY KEY,
    StockItemId     INT NOT NULL REFERENCES dbo.StockItems(StockItemId),
    LocationId      INT NOT NULL REFERENCES dbo.Locations(LocationId),
    BatchNumber     NVARCHAR(50) NULL,                      -- required for drugs
    ExpiryDate      DATE NULL,                              -- required for drugs
    MovementType    NVARCHAR(20) NOT NULL,                  -- Receipt, Issue, Adjustment
    Quantity        DECIMAL(18,3) NOT NULL,                 -- + into the store, - out of it
    MovementDate    DATE NOT NULL,
    IssueId         INT NULL REFERENCES dbo.StockIssues(IssueId),
    Reference       NVARCHAR(100) NULL,                     -- delivery note, PO / GRN number, donor ...
    Notes           NVARCHAR(500) NULL,                     -- the reason, for adjustments
    CreatedById     INT NOT NULL REFERENCES dbo.Users(UserId),
    CreatedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    CONSTRAINT CK_StockMov_Type CHECK (MovementType IN (N'Receipt', N'Issue', N'Adjustment')),
    CONSTRAINT CK_StockMov_Sign CHECK (
        (MovementType = N'Receipt'    AND Quantity > 0 AND IssueId IS NULL)
     OR (MovementType = N'Issue'      AND Quantity < 0 AND IssueId IS NOT NULL)
     OR (MovementType = N'Adjustment' AND Quantity <> 0 AND IssueId IS NULL AND Notes IS NOT NULL))
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_StockMov_Balance' AND object_id = OBJECT_ID(N'dbo.StockMovements'))
    CREATE INDEX IX_StockMov_Balance ON dbo.StockMovements (StockItemId, LocationId, BatchNumber) INCLUDE (Quantity, ExpiryDate);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_StockMov_Date' AND object_id = OBJECT_ID(N'dbo.StockMovements'))
    CREATE INDEX IX_StockMov_Date ON dbo.StockMovements (MovementDate);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_StockMov_Issue' AND object_id = OBJECT_ID(N'dbo.StockMovements'))
    CREATE INDEX IX_StockMov_Issue ON dbo.StockMovements (IssueId) WHERE IssueId IS NOT NULL;
GO

-- ------------------------------------------------------------
-- 5) Workflow: document type SI
-- ------------------------------------------------------------
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_WT_DocType' AND definition NOT LIKE N'%''SI''%')
    ALTER TABLE dbo.WorkflowTemplates DROP CONSTRAINT CK_WT_DocType;
IF OBJECT_ID(N'dbo.CK_WT_DocType', N'C') IS NULL
    ALTER TABLE dbo.WorkflowTemplates ADD CONSTRAINT CK_WT_DocType CHECK (DocType IN ('PR','PO','PV','AD','SE','SI'));

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_WI_DocType' AND definition NOT LIKE N'%''SI''%')
    ALTER TABLE dbo.WorkflowInstances DROP CONSTRAINT CK_WI_DocType;
IF OBJECT_ID(N'dbo.CK_WI_DocType', N'C') IS NULL
    ALTER TABLE dbo.WorkflowInstances ADD CONSTRAINT CK_WI_DocType CHECK (DocType IN ('PR','PO','PV','AD','SE','SI'));
GO

-- Route: the requester signs, then a Project Manager approves.
IF NOT EXISTS (SELECT 1 FROM dbo.WorkflowTemplates WHERE DocType = 'SI')
BEGIN
    DECLARE @t INT, @s INT;
    INSERT INTO dbo.WorkflowTemplates (DocType, TemplateName, IsActive) VALUES ('SI', N'SI standard route', 1);
    SET @t = SCOPE_IDENTITY();
    INSERT INTO dbo.WorkflowTemplateSteps (TemplateId, StepOrder, StepName, ActionType, RequiresSignature)
    VALUES (@t, 1, N'Requester', N'Sign', 1);
    INSERT INTO dbo.WorkflowTemplateSteps (TemplateId, StepOrder, StepName, ActionType, RequiresSignature)
    VALUES (@t, 2, N'Project Manager', N'Approve', 1);
    SET @s = SCOPE_IDENTITY();
    INSERT INTO dbo.WorkflowStepRoles (TemplateStepId, RoleId)
    SELECT @s, RoleId FROM dbo.Roles WHERE RoleName = N'Project Manager';
END
GO

-- Inbox view: add stock issue requests (no amount or currency)
CREATE OR ALTER VIEW dbo.vInbox AS
SELECT  t.TaskId,
        t.AssignedToId,
        i.InstanceId,
        i.DocType,
        i.DocumentId,
        COALESCE(pd.DocNumber, pv.PVNumber, ad.AdvanceNumber, se.SettlementNumber, si.IssueNumber) AS DocNumber,
        COALESCE(pd.Priority, ad.Priority, si.Priority, 'Normal')        AS Priority,
        COALESCE(pd.Currency, pv.Currency, ad.Currency, se.Currency, N'') AS Currency,
        COALESCE(pd.TotalEstimatedAmount, pv.GrossAmount, ad.Amount, se.ExpensesTotal, 0) AS Amount,
        t.StepName,
        sender.FullName                                      AS SentBy,
        t.AssignedAt,
        t.DueAt,
        CASE WHEN t.OpenedAt IS NULL THEN 0 ELSE 1 END       AS IsRead,
        CASE WHEN t.DueAt < SYSDATETIME() THEN 1 ELSE 0 END  AS IsOverdue
FROM    WorkflowTasks t
JOIN    WorkflowInstances i ON i.InstanceId = t.InstanceId
JOIN    Users sender        ON sender.UserId = t.AssignedById
LEFT JOIN PurchaseDocuments pd ON i.DocType IN ('PR','PO') AND pd.DocumentId = i.DocumentId
LEFT JOIN PaymentVouchers   pv ON i.DocType = 'PV'        AND pv.PVId = i.DocumentId
LEFT JOIN Advances          ad ON i.DocType = 'AD'        AND ad.AdvanceId = i.DocumentId
LEFT JOIN AdvanceSettlements se ON i.DocType = 'SE'       AND se.SettlementId = i.DocumentId
LEFT JOIN StockIssues       si ON i.DocType = 'SI'        AND si.IssueId = i.DocumentId
WHERE   t.Status = 'Pending'
  AND   i.Status = 'InProgress';
GO
