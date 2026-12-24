/* ============================================================
   Run this on ERB6 ONLY if the tables already exist from an earlier version of
   ngo_procurement_schema.sql (after alter_01 to alter_04). A fresh database does not
   need it, because the main script already contains these changes.

   Adds (cash-basis accounting, currencies, goods receipts):
     - chart of accounts (standard non-profit chart), accounting settings, payment accounts
     - currency + exchange rate on projects; exchange rate + account on budget lines
     - exchange rate on advances and on payment voucher lines (AmountBase)
     - goods receipts (GoodsReceipts, GoodsReceiptLines)
     - journal entries (JournalEntries, JournalEntryLines) with protection triggers
     - views: vJournalBalance, vLedger, vTrialBalance, vBudgetReconciliation,
              vPurchaseOrderReceipts, and updated vPaidAdvances / vPaidAdvancesByEmployee

   Take a backup first. Safe to run twice.
   AFTER running it: set each project's currency and rate, each budget line's rate and
   account, and the base currency in AccountingSettings (the script assumes USD).
   ============================================================ */
USE ERB6;
GO

-- ------------------------------------------------------------
-- 1) Chart of accounts, settings, payment accounts
-- ------------------------------------------------------------
IF OBJECT_ID('dbo.ChartOfAccounts', 'U') IS NULL
BEGIN
CREATE TABLE dbo.ChartOfAccounts (
    AccountId       INT IDENTITY(1,1) PRIMARY KEY,
    AccountCode     NVARCHAR(20)  NOT NULL UNIQUE,              -- e.g. 5100
    AccountName     NVARCHAR(200) NOT NULL,
    AccountNameAr   NVARCHAR(200) NULL,
    AccountType     NVARCHAR(12)  NOT NULL,                     -- Asset, Liability, NetAssets, Income, Expense
    ParentAccountId INT NULL REFERENCES dbo.ChartOfAccounts(AccountId),
    IsPostable      BIT NOT NULL DEFAULT 1,                     -- 0 = header/group account, no entries
    FunctionalClass NVARCHAR(20) NULL,                          -- expense accounts only: Programme, ManagementGeneral, Fundraising
    NormalBalance   AS CAST(CASE WHEN AccountType IN ('Asset','Expense') THEN 'D' ELSE 'C' END AS CHAR(1)) PERSISTED,
    IsActive        BIT NOT NULL DEFAULT 1,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT UQ_COA_IdType UNIQUE (AccountId, AccountType),   -- lets a budget line point only to an Expense account
    CONSTRAINT CK_COA_Type CHECK (AccountType IN ('Asset','Liability','NetAssets','Income','Expense')),
    CONSTRAINT CK_COA_Class CHECK (
        (AccountType = 'Expense' AND FunctionalClass IN ('Programme','ManagementGeneral','Fundraising'))
     OR (AccountType <> 'Expense' AND FunctionalClass IS NULL))
);
END
GO

IF OBJECT_ID('dbo.AccountingSettings', 'U') IS NULL
BEGIN
CREATE TABLE dbo.AccountingSettings (
    SettingId               TINYINT NOT NULL PRIMARY KEY DEFAULT 1,   -- one row only
    BaseCurrency            NCHAR(3) NOT NULL DEFAULT N'USD',         -- reporting currency of the books
    AdvancesAccountId       INT NULL REFERENCES dbo.ChartOfAccounts(AccountId),  -- debit when an advance is paid
    WithholdingTaxAccountId INT NULL REFERENCES dbo.ChartOfAccounts(AccountId),  -- credit for tax withheld on a payment voucher
    FxGainAccountId         INT NULL REFERENCES dbo.ChartOfAccounts(AccountId),
    FxLossAccountId         INT NULL REFERENCES dbo.ChartOfAccounts(AccountId),
    RequireSeparatePoster   BIT NOT NULL DEFAULT 0,                   -- 1 = the person who prepared a journal entry cannot post it
    CONSTRAINT CK_AccSettings_One CHECK (SettingId = 1)
);
END
GO

IF OBJECT_ID('dbo.PaymentAccounts', 'U') IS NULL
BEGIN
CREATE TABLE dbo.PaymentAccounts (
    PaymentAccountId INT IDENTITY(1,1) PRIMARY KEY,
    PaymentMethod    NVARCHAR(30) NOT NULL,                  -- same values as PaymentVouchers.PaymentMethod
    Currency         NCHAR(3) NOT NULL,
    AccountId        INT NOT NULL REFERENCES dbo.ChartOfAccounts(AccountId),   -- the cash / bank account credited when paying
    CONSTRAINT UQ_PaymentAccounts UNIQUE (PaymentMethod, Currency),
    CONSTRAINT CK_PaymentAccounts_Method CHECK (PaymentMethod IN ('BankTransfer','Cheque','Cash','MobileMoney'))
);
END
GO

-- ------------------------------------------------------------
-- 2) Projects: currency and exchange rate
--    Currency is taken from the project's budget lines (the most used one), otherwise USD.
-- ------------------------------------------------------------
IF COL_LENGTH('dbo.Projects', 'Currency') IS NULL
    ALTER TABLE dbo.Projects ADD Currency NCHAR(3) NULL;
IF COL_LENGTH('dbo.Projects', 'ExchangeRate') IS NULL
    ALTER TABLE dbo.Projects ADD ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT DF_Projects_ExchangeRate DEFAULT 1;
GO

UPDATE p SET Currency = ISNULL(
        (SELECT TOP 1 b.Currency FROM dbo.BudgetLines b WHERE b.ProjectId = p.ProjectId
         GROUP BY b.Currency ORDER BY COUNT(*) DESC), N'USD')
FROM dbo.Projects p
WHERE p.Currency IS NULL;
GO

ALTER TABLE dbo.Projects ALTER COLUMN Currency NCHAR(3) NOT NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Projects_Rate' AND parent_object_id = OBJECT_ID('dbo.Projects'))
    ALTER TABLE dbo.Projects ADD CONSTRAINT CK_Projects_Rate CHECK (ExchangeRate > 0);
GO

-- ------------------------------------------------------------
-- 3) Budget lines: exchange rate and account from the chart
-- ------------------------------------------------------------
IF COL_LENGTH('dbo.BudgetLines', 'ExchangeRate') IS NULL
    ALTER TABLE dbo.BudgetLines ADD ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT DF_BL_ExchangeRate DEFAULT 1;
IF COL_LENGTH('dbo.BudgetLines', 'AccountId') IS NULL
    ALTER TABLE dbo.BudgetLines ADD AccountId INT NULL;
IF COL_LENGTH('dbo.BudgetLines', 'BudgetAccountType') IS NULL
    ALTER TABLE dbo.BudgetLines ADD BudgetAccountType NVARCHAR(12) NOT NULL CONSTRAINT DF_BL_AccountType DEFAULT N'Expense';
GO

-- Existing budget lines get the rate of their project (1 until you set it)
UPDATE b SET ExchangeRate = p.ExchangeRate
FROM dbo.BudgetLines b
JOIN dbo.Projects p ON p.ProjectId = b.ProjectId
WHERE b.Currency = p.Currency AND b.ExchangeRate = 1 AND p.ExchangeRate <> 1;
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_BL_Rate' AND parent_object_id = OBJECT_ID('dbo.BudgetLines'))
    ALTER TABLE dbo.BudgetLines ADD CONSTRAINT CK_BL_Rate CHECK (ExchangeRate > 0);
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_BL_AccountType' AND parent_object_id = OBJECT_ID('dbo.BudgetLines'))
    ALTER TABLE dbo.BudgetLines ADD CONSTRAINT CK_BL_AccountType CHECK (BudgetAccountType = N'Expense');
IF NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = 'UQ_BudgetLines_IdProject' AND parent_object_id = OBJECT_ID('dbo.BudgetLines'))
    ALTER TABLE dbo.BudgetLines ADD CONSTRAINT UQ_BudgetLines_IdProject UNIQUE (BudgetLineId, ProjectId);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_BL_Account')
    ALTER TABLE dbo.BudgetLines ADD CONSTRAINT FK_BL_Account FOREIGN KEY (AccountId, BudgetAccountType)
        REFERENCES dbo.ChartOfAccounts (AccountId, AccountType);
GO

-- ------------------------------------------------------------
-- 4) Advances and payment voucher lines: exchange rate
-- ------------------------------------------------------------
IF COL_LENGTH('dbo.Advances', 'ExchangeRate') IS NULL
    ALTER TABLE dbo.Advances ADD ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT DF_Advances_ExchangeRate DEFAULT 1;
IF COL_LENGTH('dbo.PaymentVoucherLines', 'ExchangeRate') IS NULL
    ALTER TABLE dbo.PaymentVoucherLines ADD ExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT DF_PVL_ExchangeRate DEFAULT 1;
GO

IF COL_LENGTH('dbo.PaymentVoucherLines', 'AmountBase') IS NULL
    ALTER TABLE dbo.PaymentVoucherLines ADD AmountBase AS CAST(ROUND(Amount * ExchangeRate, 2) AS DECIMAL(18,2)) PERSISTED;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Advances_Rate' AND parent_object_id = OBJECT_ID('dbo.Advances'))
    ALTER TABLE dbo.Advances ADD CONSTRAINT CK_Advances_Rate CHECK (ExchangeRate > 0);
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_PVL_Rate' AND parent_object_id = OBJECT_ID('dbo.PaymentVoucherLines'))
    ALTER TABLE dbo.PaymentVoucherLines ADD CONSTRAINT CK_PVL_Rate CHECK (ExchangeRate > 0);
GO

-- Existing voucher lines take the budget line's rate (only those still at the default of 1)
UPDATE pvl SET ExchangeRate = b.ExchangeRate
FROM dbo.PaymentVoucherLines pvl
JOIN dbo.BudgetLines b ON b.BudgetLineId = pvl.BudgetLineId
WHERE pvl.ExchangeRate = 1 AND b.ExchangeRate <> 1;
GO

-- ------------------------------------------------------------
-- 5) Goods receipts, journal entries
-- ------------------------------------------------------------
IF OBJECT_ID('dbo.GoodsReceipts', 'U') IS NULL
BEGIN
CREATE TABLE dbo.GoodsReceipts (
    GRId            INT IDENTITY(1,1) PRIMARY KEY,
    GRNumber        NVARCHAR(30) NOT NULL UNIQUE,            -- e.g. GR-2026-0001
    DocumentId      INT NOT NULL,                            -- the PO (or direct-purchase PR) the goods arrived against
    SourceType      CHAR(2) NOT NULL DEFAULT 'PO',           -- 'PO' or 'DP'
    SupplierId      INT NULL REFERENCES dbo.Suppliers(SupplierId),
    LocationId      INT NULL REFERENCES dbo.Locations(LocationId),   -- where the goods were received
    ReceiptDate     DATE NOT NULL DEFAULT CAST(SYSDATETIME() AS DATE),
    DeliveryNoteNumber NVARCHAR(100) NULL,                   -- supplier's delivery note
    Notes           NVARCHAR(1000) NULL,
    ReceivedById    INT NOT NULL REFERENCES dbo.Users(UserId),
    ReceiverSignature VARBINARY(MAX) NULL,                   -- copy of the receiver's signature image when confirmed
    Status          NVARCHAR(20) NOT NULL DEFAULT 'Draft',   -- Draft, Confirmed, Cancelled
    ConfirmedAt     DATETIME2 NULL,
    CreatedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    UpdatedAt       DATETIME2 NULL,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT UQ_GR_IdDoc UNIQUE (GRId, DocumentId),        -- used by GoodsReceiptLines
    CONSTRAINT CK_GR_SourceType CHECK (SourceType IN ('PO','DP')),
    CONSTRAINT CK_GR_Status CHECK (Status IN ('Draft','Confirmed','Cancelled')),
    CONSTRAINT CK_GR_Confirmed CHECK (Status <> 'Confirmed' OR ConfirmedAt IS NOT NULL),
    -- the receipt can point only to a PO or to a PR closed as a direct purchase
    CONSTRAINT FK_GR_Source FOREIGN KEY (DocumentId, SourceType)
        REFERENCES dbo.PurchaseDocuments (DocumentId, PayableType)
);
CREATE INDEX IX_GR_Document ON dbo.GoodsReceipts (DocumentId, Status);
END
GO

IF OBJECT_ID('dbo.GoodsReceiptLines', 'U') IS NULL
BEGIN
CREATE TABLE dbo.GoodsReceiptLines (
    GRLineId        INT IDENTITY(1,1) PRIMARY KEY,
    GRId            INT NOT NULL,
    DocumentId      INT NOT NULL,                            -- must equal the receipt's PO / PR
    ItemId          INT NOT NULL,                            -- the PO item (or PR item of a direct purchase) received
    AcceptedQuantity DECIMAL(18,3) NOT NULL,
    RejectedQuantity DECIMAL(18,3) NOT NULL DEFAULT 0,       -- damaged or wrong goods, not counted as received
    Remarks         NVARCHAR(500) NULL,
    CONSTRAINT FK_GRL_Receipt FOREIGN KEY (GRId, DocumentId)
        REFERENCES dbo.GoodsReceipts (GRId, DocumentId) ON DELETE CASCADE,
    CONSTRAINT FK_GRL_Item FOREIGN KEY (ItemId, DocumentId)
        REFERENCES dbo.PurchaseDocumentItems (ItemId, DocumentId),
    CONSTRAINT UQ_GRL_ItemPerReceipt UNIQUE (GRId, ItemId),
    CONSTRAINT CK_GRL_Qty CHECK (AcceptedQuantity >= 0 AND RejectedQuantity >= 0 AND AcceptedQuantity + RejectedQuantity > 0)
);
CREATE INDEX IX_GRL_Item ON dbo.GoodsReceiptLines (ItemId);
END
GO

IF OBJECT_ID('dbo.JournalEntries', 'U') IS NULL
BEGIN
CREATE TABLE dbo.JournalEntries (
    JEId            INT IDENTITY(1,1) PRIMARY KEY,
    JENumber        NVARCHAR(30) NOT NULL UNIQUE,            -- e.g. JE-2026-0001
    EntryDate       DATE NOT NULL,                           -- accounting date (cash basis: the payment date)
    JEType          NVARCHAR(20) NOT NULL DEFAULT 'Manual',  -- Payment, Manual, Adjusting, Reversal, Depreciation, StockAdjustment, Opening
    Description     NVARCHAR(1000) NULL,
    PVId            INT NULL REFERENCES dbo.PaymentVouchers(PVId),          -- set on a 'Payment' entry made from a voucher
    ReversalOfJEId  INT NULL REFERENCES dbo.JournalEntries(JEId),            -- set on a 'Reversal' entry
    AutoReverseDate DATE NULL,                               -- optional: reverse automatically on this date
    Status          NVARCHAR(20) NOT NULL DEFAULT 'Draft',   -- Draft, Posted, Reversed
    CreatedById     INT NOT NULL REFERENCES dbo.Users(UserId),
    CreatedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    PostedById      INT NULL REFERENCES dbo.Users(UserId),
    PostedAt        DATETIME2 NULL,
    UpdatedAt       DATETIME2 NULL,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT CK_JE_Type CHECK (JEType IN ('Payment','Manual','Adjusting','Reversal','Depreciation','StockAdjustment','Opening')),
    CONSTRAINT CK_JE_Status CHECK (Status IN ('Draft','Posted','Reversed')),
    CONSTRAINT CK_JE_Payment CHECK ((JEType = 'Payment' AND PVId IS NOT NULL) OR (JEType <> 'Payment' AND PVId IS NULL)),
    CONSTRAINT CK_JE_Reversal CHECK ((JEType = 'Reversal' AND ReversalOfJEId IS NOT NULL) OR (JEType <> 'Reversal' AND ReversalOfJEId IS NULL)),
    CONSTRAINT CK_JE_Posted CHECK (Status = 'Draft' OR (PostedById IS NOT NULL AND PostedAt IS NOT NULL)),
    CONSTRAINT CK_JE_AutoReverse CHECK (AutoReverseDate IS NULL OR AutoReverseDate > EntryDate)
);
CREATE INDEX IX_JE_Date ON dbo.JournalEntries (EntryDate, Status);
-- one live payment entry per voucher (a reversed entry frees the voucher for a corrected one)
CREATE UNIQUE INDEX UX_JE_OnePerPV ON dbo.JournalEntries (PVId)
    WHERE PVId IS NOT NULL AND Status <> 'Reversed';
-- an entry can be reversed only once
CREATE UNIQUE INDEX UX_JE_OneReversal ON dbo.JournalEntries (ReversalOfJEId)
    WHERE ReversalOfJEId IS NOT NULL;
END
GO

IF OBJECT_ID('dbo.JournalEntryLines', 'U') IS NULL
BEGIN
CREATE TABLE dbo.JournalEntryLines (
    JELineId        INT IDENTITY(1,1) PRIMARY KEY,
    JEId            INT NOT NULL REFERENCES dbo.JournalEntries(JEId) ON DELETE CASCADE,
    LineNumber      INT NOT NULL,
    AccountId       INT NOT NULL REFERENCES dbo.ChartOfAccounts(AccountId),
    ProjectId       INT NULL REFERENCES dbo.Projects(ProjectId),        -- dimension: project (fund)
    BudgetLineId    INT NULL,                                           -- dimension: budget line (needs ProjectId)
    EmployeeId      INT NULL REFERENCES dbo.Users(UserId),              -- sub-ledger: employee (advances)
    SupplierId      INT NULL REFERENCES dbo.Suppliers(SupplierId),      -- sub-ledger: supplier
    Description     NVARCHAR(500) NULL,
    Currency        NCHAR(3) NOT NULL,
    ExchangeRate    DECIMAL(18,6) NOT NULL DEFAULT 1,
    DebitAmount     DECIMAL(18,2) NOT NULL DEFAULT 0,                   -- in the line currency
    CreditAmount    DECIMAL(18,2) NOT NULL DEFAULT 0,
    DebitBase       DECIMAL(18,2) NOT NULL DEFAULT 0,                   -- in the base currency (what the books balance on)
    CreditBase      DECIMAL(18,2) NOT NULL DEFAULT 0,
    CONSTRAINT UQ_JEL_Line UNIQUE (JEId, LineNumber),
    CONSTRAINT FK_JEL_BudgetProject FOREIGN KEY (BudgetLineId, ProjectId)
        REFERENCES dbo.BudgetLines (BudgetLineId, ProjectId),
    CONSTRAINT CK_JEL_Dim CHECK (BudgetLineId IS NULL OR ProjectId IS NOT NULL),
    CONSTRAINT CK_JEL_Rate CHECK (ExchangeRate > 0),
    -- each line is either a debit or a credit, never both, never zero
    CONSTRAINT CK_JEL_Side CHECK (
        (DebitAmount > 0 AND CreditAmount = 0 AND DebitBase > 0 AND CreditBase = 0)
     OR (CreditAmount > 0 AND DebitAmount = 0 AND CreditBase > 0 AND DebitBase = 0))
);
CREATE INDEX IX_JEL_Account ON dbo.JournalEntryLines (AccountId);
CREATE INDEX IX_JEL_Budget  ON dbo.JournalEntryLines (BudgetLineId);
END
GO

-- ------------------------------------------------------------
-- 6) Attachments can belong to a goods receipt or a journal entry
-- ------------------------------------------------------------
IF COL_LENGTH('dbo.Attachments', 'GRId') IS NULL
    ALTER TABLE dbo.Attachments ADD GRId INT NULL REFERENCES dbo.GoodsReceipts(GRId);
IF COL_LENGTH('dbo.Attachments', 'JEId') IS NULL
    ALTER TABLE dbo.Attachments ADD JEId INT NULL REFERENCES dbo.JournalEntries(JEId);
GO

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Attach_Owner')
    ALTER TABLE dbo.Attachments DROP CONSTRAINT CK_Attach_Owner;
ALTER TABLE dbo.Attachments ADD CONSTRAINT CK_Attach_Owner CHECK (
    (CASE WHEN DocumentId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN PVId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN AdvanceId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN GRId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN JEId IS NULL THEN 0 ELSE 1 END) = 1);
GO

-- ------------------------------------------------------------
-- 7) Views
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
        SUM(AmountBase)     AS TotalPaidBase,
        MIN(PaidOn)         AS FirstPaidOn,
        MAX(PaidOn)         AS LastPaidOn
FROM    dbo.vPaidAdvances
GROUP BY EmployeeId, EmployeeName, Currency;
GO

-- Totals of each journal entry; Difference must be zero before an entry can be posted
CREATE OR ALTER VIEW dbo.vJournalBalance AS
SELECT  je.JEId, je.JENumber, je.EntryDate, je.JEType, je.Status,
        COUNT(l.JELineId)                      AS LineCount,
        ISNULL(SUM(l.DebitBase), 0)            AS TotalDebit,
        ISNULL(SUM(l.CreditBase), 0)           AS TotalCredit,
        ISNULL(SUM(l.DebitBase), 0) - ISNULL(SUM(l.CreditBase), 0) AS Difference
FROM    dbo.JournalEntries je
LEFT JOIN dbo.JournalEntryLines l ON l.JEId = je.JEId
GROUP BY je.JEId, je.JENumber, je.EntryDate, je.JEType, je.Status;
GO

-- General ledger: every line of posted entries (reversed entries stay, their reversal entry offsets them)
CREATE OR ALTER VIEW dbo.vLedger AS
SELECT  je.JEId, je.JENumber, je.EntryDate, je.JEType, je.Status AS JEStatus,
        je.Description AS JEDescription, je.PVId,
        l.JELineId, l.LineNumber,
        a.AccountId, a.AccountCode, a.AccountName, a.AccountType, a.FunctionalClass,
        l.ProjectId, p.ProjectCode, l.BudgetLineId, l.EmployeeId, l.SupplierId,
        l.Description, l.Currency, l.ExchangeRate,
        l.DebitAmount, l.CreditAmount, l.DebitBase, l.CreditBase
FROM    dbo.JournalEntries je
JOIN    dbo.JournalEntryLines l ON l.JEId = je.JEId
JOIN    dbo.ChartOfAccounts a   ON a.AccountId = l.AccountId
LEFT JOIN dbo.Projects p        ON p.ProjectId = l.ProjectId
WHERE   je.Status IN ('Posted','Reversed');
GO

-- Trial balance in the base currency (Balance = debit - credit)
CREATE OR ALTER VIEW dbo.vTrialBalance AS
SELECT  AccountId, AccountCode, AccountName, AccountType,
        SUM(DebitBase)                AS TotalDebit,
        SUM(CreditBase)               AS TotalCredit,
        SUM(DebitBase) - SUM(CreditBase) AS Balance
FROM    dbo.vLedger
GROUP BY AccountId, AccountCode, AccountName, AccountType;
GO

-- Budget line: spent according to the budget vs. posted in the ledger (line currency).
-- NotYetPosted is paid money that has no posted journal entry yet.
CREATE OR ALTER VIEW dbo.vBudgetReconciliation AS
SELECT  bl.BudgetLineId, p.ProjectCode, bl.BudgetCode, a.AccountCode, bl.Currency,
        bl.SpentAmount,
        ISNULL(j.Net, 0)                    AS PostedInLedger,
        bl.SpentAmount - ISNULL(j.Net, 0)   AS NotYetPosted
FROM    dbo.BudgetLines bl
JOIN    dbo.Projects p ON p.ProjectId = bl.ProjectId
LEFT JOIN dbo.ChartOfAccounts a ON a.AccountId = bl.AccountId
OUTER APPLY (
        SELECT SUM(l.DebitAmount - l.CreditAmount) AS Net
        FROM   dbo.JournalEntryLines l
        JOIN   dbo.JournalEntries je ON je.JEId = l.JEId AND je.Status IN ('Posted','Reversed')
        WHERE  l.BudgetLineId = bl.BudgetLineId AND l.Currency = bl.Currency) j;
GO

-- Ordered / received / paid per item (PO items and direct-purchase PR items)
CREATE OR ALTER VIEW dbo.vPurchaseOrderReceipts AS
SELECT  d.DocumentId, d.DocNumber, d.PayableType, d.Status AS DocStatus,
        i.ItemId, i.LineNumber, i.ItemDescription, i.Unit,
        i.Quantity                                   AS OrderedQuantity,
        ISNULL(r.Accepted, 0)                        AS ReceivedQuantity,
        ISNULL(r.Rejected, 0)                        AS RejectedQuantity,
        i.Quantity - ISNULL(r.Accepted, 0)           AS OutstandingQuantity,
        CAST(COALESCE(i.ActualQuantity, i.Quantity)
             * COALESCE(i.ActualUnitPrice, i.AgreedUnitPrice, i.EstimatedUnitPrice) AS DECIMAL(18,2)) AS ItemValue,
        ISNULL(pd.PaidAmount, 0)                     AS PaidAmount
FROM    dbo.PurchaseDocumentItems i
JOIN    dbo.PurchaseDocuments d ON d.DocumentId = i.DocumentId AND d.PayableType IN ('PO','DP')
OUTER APPLY (
        SELECT SUM(l.AcceptedQuantity) AS Accepted, SUM(l.RejectedQuantity) AS Rejected
        FROM   dbo.GoodsReceiptLines l
        JOIN   dbo.GoodsReceipts g ON g.GRId = l.GRId AND g.Status = 'Confirmed'
        WHERE  l.ItemId = i.ItemId) r
OUTER APPLY (
        SELECT SUM(pl.Amount) AS PaidAmount
        FROM   dbo.PaymentVoucherLines pl
        JOIN   dbo.PaymentVouchers pv ON pv.PVId = pl.PVId AND pv.Status IN ('Paid','Closed')
        WHERE  pl.ItemId = i.ItemId) pd;
GO

-- ------------------------------------------------------------
-- 8) Journal entry protection (posted entries are immutable; posting needs a balanced entry)
-- ------------------------------------------------------------
CREATE OR ALTER TRIGGER dbo.TR_JE_Protect ON dbo.JournalEntries
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;

    -- A posted entry cannot be edited or deleted. The only change allowed is Posted -> Reversed.
    IF EXISTS (SELECT 1
               FROM deleted d
               LEFT JOIN inserted i ON i.JEId = d.JEId
               WHERE d.Status <> 'Draft'
                 AND (i.JEId IS NULL OR NOT (d.Status = 'Posted' AND i.Status = 'Reversed')))
    BEGIN
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW 50010, 'A posted journal entry cannot be changed or deleted. Reverse it instead.', 1;
    END

    -- Posting needs at least two lines and total debit = total credit (base currency).
    IF EXISTS (SELECT 1
               FROM inserted i
               JOIN deleted d ON d.JEId = i.JEId
               WHERE d.Status = 'Draft' AND i.Status = 'Posted'
                 AND ( (SELECT COUNT(*) FROM dbo.JournalEntryLines l WHERE l.JEId = i.JEId) < 2
                    OR (SELECT ISNULL(SUM(l.DebitBase), 0) - ISNULL(SUM(l.CreditBase), 0)
                        FROM dbo.JournalEntryLines l WHERE l.JEId = i.JEId) <> 0))
    BEGIN
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW 50011, 'The journal entry cannot be posted: it needs at least two lines and total debit must equal total credit.', 1;
    END
END
GO

CREATE OR ALTER TRIGGER dbo.TR_JEL_Protect ON dbo.JournalEntryLines
AFTER INSERT, UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;

    -- Lines can change only while their entry is a draft.
    IF EXISTS (SELECT 1
               FROM dbo.JournalEntries je
               WHERE je.Status <> 'Draft'
                 AND je.JEId IN (SELECT JEId FROM inserted UNION SELECT JEId FROM deleted))
    BEGIN
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW 50012, 'The lines of a posted journal entry cannot be changed.', 1;
    END
END
GO


-- ------------------------------------------------------------
-- Standard chart of accounts for a non-profit (cash basis).
-- 1xxx assets, 2xxx liabilities, 3xxx net assets, 4xxx income,
-- 5xxx programme expenses, 6xxx management and general, 7xxx fundraising.
-- Header accounts (IsPostable = 0) group the others and take no entries.
-- Add your own accounts in the gaps; do not renumber.
-- ------------------------------------------------------------
DECLARE @coa TABLE (Code NVARCHAR(20), Name NVARCHAR(200), NameAr NVARCHAR(200), Type NVARCHAR(12), ParentCode NVARCHAR(20), Postable BIT);
INSERT INTO @coa (Code, Name, NameAr, Type, ParentCode, Postable) VALUES
    (N'1000', N'Assets', N'الأصول', 'Asset', NULL, 0),
    (N'1100', N'Cash and Bank', N'النقدية والبنوك', 'Asset', N'1000', 0),
    (N'1110', N'Petty Cash', N'عهدة نقدية صغرى', 'Asset', N'1100', 1),
    (N'1120', N'Cash on Hand', N'النقدية في الصندوق', 'Asset', N'1100', 1),
    (N'1130', N'Bank - Operating Account (Base Currency)', N'البنك - الحساب الجاري (العملة الأساسية)', 'Asset', N'1100', 1),
    (N'1140', N'Bank - Operating Account (Local Currency)', N'البنك - الحساب الجاري (العملة المحلية)', 'Asset', N'1100', 1),
    (N'1150', N'Bank - Restricted Project Account', N'البنك - حساب المشروع المقيّد', 'Asset', N'1100', 1),
    (N'1160', N'Mobile Money Wallet', N'المحفظة الإلكترونية', 'Asset', N'1100', 1),
    (N'1200', N'Receivables and Prepayments', N'الذمم المدينة والمدفوعات المقدمة', 'Asset', N'1000', 0),
    (N'1210', N'Grants Receivable', N'منح مستحقة القبض', 'Asset', N'1200', 1),
    (N'1220', N'Employee Advances', N'سلف الموظفين', 'Asset', N'1200', 1),
    (N'1230', N'Other Receivables', N'ذمم مدينة أخرى', 'Asset', N'1200', 1),
    (N'1240', N'Prepaid Expenses and Deposits', N'مصروفات مدفوعة مقدماً وتأمينات', 'Asset', N'1200', 1),
    (N'1300', N'Inventory', N'المخزون', 'Asset', N'1000', 0),
    (N'1310', N'Programme Supplies Inventory', N'مخزون مواد البرامج', 'Asset', N'1300', 1),
    (N'1320', N'Office Supplies Inventory', N'مخزون المستلزمات المكتبية', 'Asset', N'1300', 1),
    (N'1500', N'Property and Equipment', N'الممتلكات والمعدات', 'Asset', N'1000', 0),
    (N'1510', N'Vehicles', N'المركبات', 'Asset', N'1500', 1),
    (N'1520', N'Furniture and Fixtures', N'الأثاث والتجهيزات', 'Asset', N'1500', 1),
    (N'1530', N'Office and IT Equipment', N'معدات المكاتب وتقنية المعلومات', 'Asset', N'1500', 1),
    (N'1540', N'Project Equipment', N'معدات المشاريع', 'Asset', N'1500', 1),
    (N'1590', N'Accumulated Depreciation (contra asset)', N'مجمع الإهلاك (حساب مقابل للأصول)', 'Asset', N'1500', 1),
    (N'2000', N'Liabilities', N'الالتزامات', 'Liability', NULL, 0),
    (N'2100', N'Accounts Payable - Suppliers', N'حسابات الموردين الدائنة', 'Liability', N'2000', 1),
    (N'2110', N'Accrued Expenses', N'مصروفات مستحقة', 'Liability', N'2000', 1),
    (N'2120', N'Salaries and Wages Payable', N'رواتب وأجور مستحقة', 'Liability', N'2000', 1),
    (N'2130', N'Withholding Tax Payable', N'ضريبة الاستقطاع المستحقة', 'Liability', N'2000', 1),
    (N'2140', N'Social Insurance and Payroll Taxes Payable', N'تأمينات اجتماعية وضرائب رواتب مستحقة', 'Liability', N'2000', 1),
    (N'2150', N'Deferred Grant Revenue (Received in Advance)', N'إيرادات منح مؤجلة (مقبوضة مقدماً)', 'Liability', N'2000', 1),
    (N'2160', N'Other Payables', N'التزامات أخرى', 'Liability', N'2000', 1),
    (N'3000', N'Net Assets', N'صافي الأصول', 'NetAssets', NULL, 0),
    (N'3100', N'Net Assets Without Donor Restrictions', N'صافي الأصول غير المقيّدة', 'NetAssets', N'3000', 1),
    (N'3200', N'Net Assets With Donor Restrictions', N'صافي الأصول المقيّدة من المانحين', 'NetAssets', N'3000', 1),
    (N'3900', N'Opening Balance Equity', N'أرصدة افتتاحية لصافي الأصول', 'NetAssets', N'3000', 1),
    (N'4000', N'Income', N'الإيرادات', 'Income', NULL, 0),
    (N'4100', N'Grants - Donor Restricted', N'منح مقيّدة من المانحين', 'Income', N'4000', 1),
    (N'4110', N'Grants - Unrestricted', N'منح غير مقيّدة', 'Income', N'4000', 1),
    (N'4200', N'Donations and Contributions', N'تبرعات ومساهمات', 'Income', N'4000', 1),
    (N'4300', N'In-Kind Contributions', N'مساهمات عينية', 'Income', N'4000', 1),
    (N'4400', N'Interest Income', N'إيرادات فوائد', 'Income', N'4000', 1),
    (N'4500', N'Other Income', N'إيرادات أخرى', 'Income', N'4000', 1),
    (N'4600', N'Foreign Exchange Gain', N'أرباح فروق العملة', 'Income', N'4000', 1),
    (N'5000', N'Programme Expenses', N'مصروفات البرامج', 'Expense', NULL, 0),
    (N'5100', N'Programme Staff Salaries and Benefits', N'رواتب ومزايا موظفي البرامج', 'Expense', N'5000', 1),
    (N'5200', N'Programme Supplies and Materials', N'مستلزمات ومواد البرامج', 'Expense', N'5000', 1),
    (N'5300', N'Programme Equipment (expensed)', N'معدات البرامج (تُحمَّل على المصروف)', 'Expense', N'5000', 1),
    (N'5400', N'Consultants and Contracted Services', N'استشاريون وخدمات متعاقد عليها', 'Expense', N'5000', 1),
    (N'5500', N'Training and Workshops', N'التدريب وورش العمل', 'Expense', N'5000', 1),
    (N'5600', N'Travel and Per Diem - Programme', N'سفر وبدل مياومة - البرامج', 'Expense', N'5000', 1),
    (N'5700', N'Beneficiary Support and Cash Assistance', N'دعم المستفيدين والمساعدات النقدية', 'Expense', N'5000', 1),
    (N'5800', N'Transport and Logistics', N'النقل واللوجستيات', 'Expense', N'5000', 1),
    (N'5900', N'Monitoring, Evaluation and Learning', N'المتابعة والتقييم والتعلم', 'Expense', N'5000', 1),
    (N'6000', N'Management and General Expenses', N'المصروفات الإدارية والعمومية', 'Expense', NULL, 0),
    (N'6100', N'Admin Staff Salaries and Benefits', N'رواتب ومزايا الموظفين الإداريين', 'Expense', N'6000', 1),
    (N'6200', N'Office Rent', N'إيجار المكاتب', 'Expense', N'6000', 1),
    (N'6210', N'Utilities', N'المرافق (كهرباء ومياه)', 'Expense', N'6000', 1),
    (N'6220', N'Communications and Internet', N'الاتصالات والإنترنت', 'Expense', N'6000', 1),
    (N'6230', N'Office Supplies and Stationery', N'مستلزمات وقرطاسية مكتبية', 'Expense', N'6000', 1),
    (N'6240', N'Repairs and Maintenance', N'إصلاح وصيانة', 'Expense', N'6000', 1),
    (N'6250', N'Vehicle Running Costs', N'تشغيل المركبات', 'Expense', N'6000', 1),
    (N'6260', N'Insurance', N'التأمين', 'Expense', N'6000', 1),
    (N'6270', N'Audit and Professional Fees', N'أتعاب المراجعة والأتعاب المهنية', 'Expense', N'6000', 1),
    (N'6280', N'Bank Charges', N'الرسوم المصرفية', 'Expense', N'6000', 1),
    (N'6290', N'Travel and Per Diem - Admin', N'سفر وبدل مياومة - الإدارة', 'Expense', N'6000', 1),
    (N'6300', N'Depreciation Expense', N'مصروف الإهلاك', 'Expense', N'6000', 1),
    (N'6310', N'Foreign Exchange Loss', N'خسائر فروق العملة', 'Expense', N'6000', 1),
    (N'6320', N'Security', N'الأمن والحراسة', 'Expense', N'6000', 1),
    (N'6330', N'Inventory Write-offs and Adjustments', N'شطب وتسويات المخزون', 'Expense', N'6000', 1),
    (N'6900', N'Other Expenses', N'مصروفات أخرى', 'Expense', N'6000', 1),
    (N'7000', N'Fundraising Expenses', N'مصروفات جمع التبرعات', 'Expense', NULL, 0),
    (N'7100', N'Fundraising Staff and Benefits', N'رواتب ومزايا موظفي جمع التبرعات', 'Expense', N'7000', 1),
    (N'7200', N'Fundraising Events and Materials', N'فعاليات ومواد جمع التبرعات', 'Expense', N'7000', 1);

INSERT INTO dbo.ChartOfAccounts (AccountCode, AccountName, AccountNameAr, AccountType, IsPostable, FunctionalClass)
SELECT c.Code, c.Name, c.NameAr, c.Type, c.Postable,
       CASE WHEN c.Type = 'Expense'
            THEN CASE LEFT(c.Code, 1) WHEN '5' THEN 'Programme' WHEN '6' THEN 'ManagementGeneral' WHEN '7' THEN 'Fundraising' END
       END
FROM @coa c
WHERE NOT EXISTS (SELECT 1 FROM dbo.ChartOfAccounts a WHERE a.AccountCode = c.Code);

UPDATE a SET ParentAccountId = p.AccountId
FROM dbo.ChartOfAccounts a
JOIN @coa c ON c.Code = a.AccountCode
JOIN dbo.ChartOfAccounts p ON p.AccountCode = c.ParentCode
WHERE a.ParentAccountId IS NULL;
GO

-- Accounting settings: base currency (change it to your reporting currency) and the accounts the
-- automatic payment entry uses.
INSERT INTO dbo.AccountingSettings (SettingId, BaseCurrency, AdvancesAccountId, WithholdingTaxAccountId, FxGainAccountId, FxLossAccountId)
SELECT 1, N'USD',
       (SELECT AccountId FROM dbo.ChartOfAccounts WHERE AccountCode = '1220'),
       (SELECT AccountId FROM dbo.ChartOfAccounts WHERE AccountCode = '2130'),
       (SELECT AccountId FROM dbo.ChartOfAccounts WHERE AccountCode = '4600'),
       (SELECT AccountId FROM dbo.ChartOfAccounts WHERE AccountCode = '6310')
WHERE NOT EXISTS (SELECT 1 FROM dbo.AccountingSettings);

-- Which cash or bank account each payment method credits (starter rows in the base currency;
-- add a row per method and currency you really use)
INSERT INTO dbo.PaymentAccounts (PaymentMethod, Currency, AccountId)
SELECT v.Method, s.BaseCurrency, a.AccountId
FROM (VALUES ('BankTransfer','1130'), ('Cheque','1130'), ('Cash','1120'), ('MobileMoney','1160')) AS v(Method, Code)
CROSS JOIN dbo.AccountingSettings s
JOIN dbo.ChartOfAccounts a ON a.AccountCode = v.Code
WHERE NOT EXISTS (SELECT 1 FROM dbo.PaymentAccounts x WHERE x.PaymentMethod = v.Method AND x.Currency = s.BaseCurrency);
GO

-- Check: budget lines still without an account (set them on the Budget Lines page)
SELECT p.ProjectCode, b.BudgetCode, b.Currency, b.ExchangeRate
FROM dbo.BudgetLines b JOIN dbo.Projects p ON p.ProjectId = b.ProjectId
WHERE b.AccountId IS NULL;
GO
