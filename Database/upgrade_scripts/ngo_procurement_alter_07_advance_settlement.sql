/* ============================================================
   Run this on ERB6 ONLY if the tables already exist, after ngo_procurement_alter_06.
   A fresh database does not need it, because the main script already contains these changes.

   Adds: advance settlement (AdvanceSettlements, AdvanceSettlementLines), the settlement approval
   route (workflow type 'SE'), settlement receipts (Attachments.SettlementId), the settlement
   journal entry (JournalEntries.SettlementId, entry type 'Settlement'), and the updated
   vInbox / vPaidAdvances views.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO

IF OBJECT_ID('dbo.Advances', 'U') IS NULL OR COL_LENGTH('dbo.FixedAssets', 'AssetId') IS NULL
    THROW 50000, 'Run alter_02 to alter_06 first.', 1;
GO

-- ------------------------------------------------------------
-- 1) Settlement tables
--    An employee settles a paid advance: the expenses with receipts, and the unspent rest is given back.
--    Expenses cannot be more than the advance. Closing the settlement adds the expenses to Spent on the
--    budget lines and marks the advance Closed.
-- ------------------------------------------------------------
IF OBJECT_ID('dbo.AdvanceSettlements', 'U') IS NULL
BEGIN
CREATE TABLE dbo.AdvanceSettlements (
    SettlementId     INT IDENTITY(1,1) PRIMARY KEY,
    SettlementNumber NVARCHAR(30) NOT NULL UNIQUE,                 -- e.g. SE-2026-0001
    AdvanceId        INT NOT NULL,
    SettlementDate   DATE NOT NULL DEFAULT CAST(SYSDATETIME() AS DATE),
    Currency         NCHAR(3) NOT NULL,                            -- the advance's currency
    AdvanceAmount    DECIMAL(18,2) NOT NULL,                       -- the advance's amount (the database checks it equals the advance)
    ExpensesTotal    DECIMAL(18,2) NOT NULL DEFAULT 0,             -- sum of the lines, kept by the application
    RefundAmount     AS (AdvanceAmount - ExpensesTotal) PERSISTED, -- unspent money given back
    Notes            NVARCHAR(1000) NULL,
    Status           NVARCHAR(20) NOT NULL DEFAULT 'Draft',
    CreatedById      INT NOT NULL REFERENCES dbo.Users(UserId),    -- the employee who received the advance
    CurrentHolderId  INT NULL REFERENCES dbo.Users(UserId),
    RefundMethod     NVARCHAR(30) NULL,                            -- how the unspent money came back (set when closed)
    RefundDate       DATE NULL,
    RefundReference  NVARCHAR(100) NULL,
    ClosedById       INT NULL REFERENCES dbo.Users(UserId),
    ClosedAt         DATETIME2 NULL,
    CreatedAt        DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    UpdatedAt        DATETIME2 NULL,
    RowVersion       ROWVERSION NOT NULL,
    CONSTRAINT UQ_Settlement_IdCur UNIQUE (SettlementId, Currency),
    CONSTRAINT FK_Settlement_Advance FOREIGN KEY (AdvanceId, Currency, AdvanceAmount)
        REFERENCES dbo.Advances (AdvanceId, Currency, Amount),
    CONSTRAINT CK_Settlement_Total  CHECK (ExpensesTotal >= 0 AND ExpensesTotal <= AdvanceAmount),
    CONSTRAINT CK_Settlement_Status CHECK (Status IN ('Draft','Submitted','Returned','Approved','Closed','Rejected','Cancelled')),
    CONSTRAINT CK_Settlement_Method CHECK (RefundMethod IS NULL OR RefundMethod IN ('BankTransfer','Cheque','Cash','MobileMoney')),
    CONSTRAINT CK_Settlement_Closed CHECK (Status <> 'Closed'
        OR (ClosedById IS NOT NULL AND ClosedAt IS NOT NULL AND (AdvanceAmount = ExpensesTotal OR (RefundMethod IS NOT NULL AND RefundDate IS NOT NULL))))
);

-- One live settlement per advance. A rejected or cancelled one frees the advance for a new settlement.
CREATE UNIQUE INDEX UX_Settlement_OnePerAdvance
    ON dbo.AdvanceSettlements (AdvanceId)
    WHERE Status <> 'Rejected' AND Status <> 'Cancelled';

CREATE INDEX IX_Settlement_Holder ON dbo.AdvanceSettlements (CurrentHolderId, Status);
END
GO

IF OBJECT_ID('dbo.AdvanceSettlementLines', 'U') IS NULL
BEGIN
CREATE TABLE dbo.AdvanceSettlementLines (
    SettlementLineId INT IDENTITY(1,1) PRIMARY KEY,
    SettlementId     INT NOT NULL REFERENCES dbo.AdvanceSettlements(SettlementId) ON DELETE CASCADE,
    LineNumber       INT NOT NULL,
    ExpenseDate      DATE NOT NULL,
    Description      NVARCHAR(500) NOT NULL,
    ReceiptNumber    NVARCHAR(100) NULL,                           -- number on the receipt or invoice
    BudgetLineId     INT NOT NULL REFERENCES dbo.BudgetLines(BudgetLineId),
    Amount           DECIMAL(18,2) NOT NULL,                       -- in the advance's currency (= the budget line's currency)
    ExchangeRate     DECIMAL(18,6) NOT NULL DEFAULT 1,             -- copied from BudgetLines.ExchangeRate when saved and again when closed
    AmountBase       AS CAST(ROUND(Amount * ExchangeRate, 2) AS DECIMAL(18,2)) PERSISTED,
    CONSTRAINT UQ_SettlementLine UNIQUE (SettlementId, LineNumber),
    CONSTRAINT CK_SettlementLine_Amount CHECK (Amount > 0),
    CONSTRAINT CK_SettlementLine_Rate   CHECK (ExchangeRate > 0)
);
CREATE INDEX IX_SettlementLine_Budget ON dbo.AdvanceSettlementLines (BudgetLineId);
END
GO

-- ------------------------------------------------------------
-- 2) Settlement route: workflow type 'SE' (same three steps as the other routes)
-- ------------------------------------------------------------
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_WT_DocType' AND parent_object_id = OBJECT_ID('dbo.WorkflowTemplates'))
    ALTER TABLE dbo.WorkflowTemplates DROP CONSTRAINT CK_WT_DocType;
ALTER TABLE dbo.WorkflowTemplates ADD CONSTRAINT CK_WT_DocType CHECK (DocType IN ('PR','PO','PV','AD','SE'));

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_WI_DocType' AND parent_object_id = OBJECT_ID('dbo.WorkflowInstances'))
    ALTER TABLE dbo.WorkflowInstances DROP CONSTRAINT CK_WI_DocType;
ALTER TABLE dbo.WorkflowInstances ADD CONSTRAINT CK_WI_DocType CHECK (DocType IN ('PR','PO','PV','AD','SE'));
GO

IF NOT EXISTS (SELECT 1 FROM dbo.WorkflowTemplates WHERE DocType = 'SE')
BEGIN
    DECLARE @TemplateId INT, @StepId INT;
    INSERT INTO dbo.WorkflowTemplates (DocType, TemplateName) VALUES ('SE', N'SE standard route');
    SET @TemplateId = SCOPE_IDENTITY();

    INSERT INTO dbo.WorkflowTemplateSteps (TemplateId, StepOrder, StepName, ActionType)
    VALUES (@TemplateId, 1, N'Requester', 'Sign');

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
-- 3) Receipts for a settlement
-- ------------------------------------------------------------
IF COL_LENGTH('dbo.Attachments', 'SettlementId') IS NULL
    ALTER TABLE dbo.Attachments ADD SettlementId INT NULL REFERENCES dbo.AdvanceSettlements(SettlementId);
GO

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Attach_Owner' AND parent_object_id = OBJECT_ID('dbo.Attachments'))
    ALTER TABLE dbo.Attachments DROP CONSTRAINT CK_Attach_Owner;
ALTER TABLE dbo.Attachments ADD CONSTRAINT CK_Attach_Owner CHECK (   -- exactly one owner
    (CASE WHEN DocumentId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN PVId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN AdvanceId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN GRId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN JEId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN AssetId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN SettlementId IS NULL THEN 0 ELSE 1 END) = 1);
GO

-- ------------------------------------------------------------
-- 4) Journal entry of a settlement
-- ------------------------------------------------------------
IF COL_LENGTH('dbo.JournalEntries', 'SettlementId') IS NULL
    ALTER TABLE dbo.JournalEntries ADD SettlementId INT NULL REFERENCES dbo.AdvanceSettlements(SettlementId);
GO

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_JE_Type' AND parent_object_id = OBJECT_ID('dbo.JournalEntries'))
    ALTER TABLE dbo.JournalEntries DROP CONSTRAINT CK_JE_Type;
ALTER TABLE dbo.JournalEntries ADD CONSTRAINT CK_JE_Type CHECK (JEType IN
    ('Payment','Settlement','Manual','Adjusting','Reversal','Depreciation','StockAdjustment','Opening'));

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_JE_Payment' AND parent_object_id = OBJECT_ID('dbo.JournalEntries'))
    ALTER TABLE dbo.JournalEntries DROP CONSTRAINT CK_JE_Payment;
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_JE_Source' AND parent_object_id = OBJECT_ID('dbo.JournalEntries'))
    ALTER TABLE dbo.JournalEntries DROP CONSTRAINT CK_JE_Source;
-- a Payment entry comes from a voucher, a Settlement entry from a settlement, every other type from neither
ALTER TABLE dbo.JournalEntries ADD CONSTRAINT CK_JE_Source CHECK (
    (JEType = 'Payment'    AND PVId IS NOT NULL AND SettlementId IS NULL)
 OR (JEType = 'Settlement' AND SettlementId IS NOT NULL AND PVId IS NULL)
 OR (JEType NOT IN ('Payment','Settlement') AND PVId IS NULL AND SettlementId IS NULL));
GO

-- ------------------------------------------------------------
-- 5) Views
-- ------------------------------------------------------------
CREATE OR ALTER VIEW dbo.vInbox AS
SELECT  t.TaskId,
        t.AssignedToId,
        i.InstanceId,
        i.DocType,
        i.DocumentId,
        COALESCE(pd.DocNumber, pv.PVNumber, ad.AdvanceNumber, se.SettlementNumber) AS DocNumber,
        COALESCE(pd.Priority, ad.Priority, 'Normal')         AS Priority,
        COALESCE(pd.Currency, pv.Currency, ad.Currency, se.Currency) AS Currency,
        COALESCE(pd.TotalEstimatedAmount, pv.GrossAmount, ad.Amount, se.ExpensesTotal) AS Amount,
        t.StepName,
        sender.FullName                                      AS SentBy,
        t.AssignedAt,
        t.DueAt,
        CASE WHEN t.OpenedAt IS NULL THEN 0 ELSE 1 END       AS IsRead,
        CASE WHEN t.DueAt < SYSDATETIME() THEN 1 ELSE 0 END  AS IsOverdue
FROM    dbo.WorkflowTasks t
JOIN    dbo.WorkflowInstances i ON i.InstanceId = t.InstanceId
JOIN    dbo.Users sender        ON sender.UserId = t.AssignedById
LEFT JOIN dbo.PurchaseDocuments  pd ON i.DocType IN ('PR','PO') AND pd.DocumentId = i.DocumentId
LEFT JOIN dbo.PaymentVouchers    pv ON i.DocType = 'PV'        AND pv.PVId = i.DocumentId
LEFT JOIN dbo.Advances           ad ON i.DocType = 'AD'        AND ad.AdvanceId = i.DocumentId
LEFT JOIN dbo.AdvanceSettlements se ON i.DocType = 'SE'        AND se.SettlementId = i.DocumentId
WHERE   t.Status = 'Pending'
  AND   i.Status = 'InProgress';
GO

-- Paid advances with the state of their settlement (money out that has not been accounted for yet)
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
        a.ExchangeRate,
        CAST(ROUND(a.Amount * a.ExchangeRate, 2) AS DECIMAL(18,2)) AS AmountBase,
        a.AdvanceDate,
        a.Status                                             AS AdvanceStatus,
        pv.PVId,
        pv.PVNumber,
        pv.Status                                            AS VoucherStatus,
        COALESCE(pv.PaymentDate, pv.PVDate)                  AS PaidOn,
        pv.PaymentMethod,
        pv.PaymentReference,
        DATEDIFF(DAY, COALESCE(pv.PaymentDate, pv.PVDate), CAST(SYSDATETIME() AS DATE)) AS DaysSincePaid,
        se.SettlementNumber,
        se.Status                                            AS SettlementStatus,
        se.ExpensesTotal,
        se.RefundAmount
FROM    dbo.Advances a
JOIN    dbo.PaymentVouchers pv ON pv.AdvanceId = a.AdvanceId AND pv.Status IN ('Paid','Closed')
JOIN    dbo.Users u            ON u.UserId = a.RequesterId
LEFT JOIN dbo.Projects  p      ON p.ProjectId = a.ProjectId
LEFT JOIN dbo.Locations l      ON l.LocationId = a.LocationId
LEFT JOIN dbo.AdvanceSettlements se ON se.AdvanceId = a.AdvanceId AND se.Status NOT IN ('Rejected','Cancelled');
GO

PRINT 'alter_07 finished: advance settlement.';
GO
