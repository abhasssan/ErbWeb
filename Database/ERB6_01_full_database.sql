/* ============================================================
   ERB6 - NGO ERP: creates a NEW database with every table, relation, view, trigger and the starter data.
   Includes all changes: alter_01 ... alter_14, alter_17, alter_18 and alter_19 (sub-budgets, stock, units and frequency,
   access by location, office on journal lines and branch cash boxes, supplier group and contact position, budget line details, saved column maps of the budget upload, three budget group levels, over-budget note on requests),
   the tables of alter_21 (direct payment vouchers), alter_22 (office of a sub-budget), alter_23 (amount limits of procurement methods), alter_24 (donors)
   alter_25 (assets in the accounts: category accounts, items marked as assets, the voucher line of an asset, the asset of a journal line)
   alter_26 (page access per role: the ticks of the Roles page), alter_27 (work queues and notices)
   alter_28 (activity tracking: templates, tracked lines, project teams, followers and the view vActivityProcurement)
   alter_29 (activity plan and status: weekly plan and baseline, status of a line, progress reports, notes)
   alter_30 (activity issues: issues, risks and action points with comments, mentions, files and escalation)
   and alter_31 (activity dashboard, monthly snapshots for the DIP export and weekly reminders),
   the IndicatorProgress column of alter_32, and alter_33 (progress typed on a line and its review; voice notes on issues: kind, audio type,
   duration and size of an issue file, its comment, and who listened), alter_34 (the "See all projects" tick of the tracking tools and the
   tracking target of a line), alter_39 (issue escalation on/off, off by default), alter_40 (Ask the project manager: issue status WithPM; requests to main office and their page ticks). The LogFrame tables (alter_15) and the LogFrameActivityLinks table
   of alter_32 are not in this script: on a new database run alter_15, then alter_32.
   alter_15 (ITT) and the budget transactions report are not included: run alter_15, alter_20 and alter_21 after this script
   (alter_21 only adds its report view on a new database), then alter_32 (after alter_15), then alter_35 (tracked lines: lines of the
   tracker without a budget line, and indicators on lines and groups; it changes the tracking tables of this script and the indicator
   tables of alter_15, so it runs after both). Then run alter_36 (company budget), alter_37 (HR module), alter_38 (HR page ticks)
   and alter_41 (payroll), in this order. Do NOT run any other alter script after it (not alter_33, alter_34, alter_39 or alter_40).

   HOW TO RUN
     In SQL Server Management Studio: open the file and press Execute, once.
     Needs SQL Server 2016 SP1 or later and permission to create a database.
     The last result must say: SUCCESS.

   SAFE: if a database named ERB6 already has tables, the script stops and changes nothing.
   It never deletes anything. To upgrade an existing database, use the alter scripts instead.

   ANOTHER NAME (letters, numbers and _ only): replace every "ERB6" in this file with it (use Replace All),
   and put the same name in the application's connection string.

   Optional afterwards (for trying the system only): ERB6_02_sample_data.sql.
   ============================================================ */
SET NOEXEC OFF;
SET NOCOUNT ON;
-- needed for the filtered indexes and the computed columns, also when run with sqlcmd
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
GO
IF DB_ID(N'ERB6') IS NULL CREATE DATABASE ERB6;
GO
IF DB_ID(N'ERB6') IS NULL
BEGIN
    RAISERROR(N'The database ERB6 could not be created. Nothing else was run.', 16, 1);
    SET NOEXEC ON;
END
GO
USE ERB6;
GO
-- never build the tables in another database (for example master) if the line above failed
IF DB_NAME() <> N'ERB6'
BEGIN
    RAISERROR(N'Could not switch to the database ERB6. No table was created.', 16, 1);
    SET NOEXEC ON;
END
GO
IF EXISTS (SELECT 1 FROM sys.tables WHERE is_ms_shipped = 0)
BEGIN
    RAISERROR(N'The database ERB6 already contains tables. Nothing was changed. Use the alter scripts to upgrade it.', 16, 1);
    SET NOEXEC ON;
END
GO

/* ============================================================
   NGO ERP - Procurement module (Microsoft SQL Server)
   One shared table for Purchase Requests (PR) and Purchase Orders (PO)
   DocType = 'PR' or 'PO'
   Accounting is on a CASH BASIS: an expense is recorded when the payment voucher is paid.
   Amounts are kept in the currency of the budget line; each budget line (and project) carries
   its own exchange rate to the base currency (AccountingSettings.BaseCurrency).
   Rate = units of base currency for 1 unit of the line currency.
   ============================================================ */

-- ------------------------------------------------------------
-- Lookup tables
-- ------------------------------------------------------------
CREATE TABLE Roles (
    RoleId      INT IDENTITY(1,1) PRIMARY KEY,
    RoleName    NVARCHAR(100) NOT NULL UNIQUE
);

-- Page access per role: the ticks of the Roles page (alter_26). A row = the role may open the page; CanEdit = 1 also shows
-- its New, Edit and Delete buttons. No row = hidden. The Administrator role needs no rows. Page keys: Services/AppPages.cs.
CREATE TABLE dbo.RolePageAccess (
    RoleId   INT NOT NULL CONSTRAINT FK_RolePageAccess_Role FOREIGN KEY REFERENCES dbo.Roles (RoleId) ON DELETE CASCADE,
    PageKey  NVARCHAR(40) NOT NULL,
    CanEdit  BIT NOT NULL CONSTRAINT DF_RolePageAccess_CanEdit DEFAULT 0,
    CONSTRAINT PK_RolePageAccess PRIMARY KEY (RoleId, PageKey),
    CONSTRAINT CK_RolePageAccess_Key CHECK (LEN(PageKey) > 0)
);

CREATE TABLE Locations (
    LocationId      INT IDENTITY(1,1) PRIMARY KEY,
    LocationName    NVARCHAR(200) NOT NULL,
    Country         NVARCHAR(100) NULL,
    IsMainOffice    BIT NOT NULL CONSTRAINT DF_Locations_IsMainOffice DEFAULT (0)   -- users of a main office are not limited by location
);

CREATE TABLE Users (
    UserId          INT IDENTITY(1,1) PRIMARY KEY,
    FullName        NVARCHAR(200) NOT NULL,
    Email           NVARCHAR(200) NOT NULL UNIQUE,
    RoleId          INT NOT NULL REFERENCES Roles(RoleId),
    SignatureImage  VARBINARY(MAX) NULL,
    IsActive        BIT NOT NULL DEFAULT 1,
    RowVersion       ROWVERSION NOT NULL,
    PasswordHash     NVARCHAR(500) NULL,                 -- ASP.NET Core password hash, never the password
    FailedLoginCount INT NOT NULL DEFAULT 0,
    LockoutEnd       DATETIME2 NULL,                     -- UTC
    LastLoginAt      DATETIME2 NULL,                     -- UTC
    LocationId       INT NULL CONSTRAINT FK_Users_Location FOREIGN KEY REFERENCES Locations (LocationId)   -- the user's office
);

-- One row. The location rule starts OFF; an administrator turns it on (Administration > Location access).
CREATE TABLE dbo.AccessSettings (
    SettingId      TINYINT NOT NULL CONSTRAINT PK_AccessSettings PRIMARY KEY
                   CONSTRAINT CK_AccessSettings_OneRow CHECK (SettingId = 1),
    LocationRuleOn BIT NOT NULL CONSTRAINT DF_AccessSettings_RuleOn DEFAULT (0)
);

-- Units of measure, chosen from a list on documents and stock items
CREATE TABLE dbo.Units (
    UnitId          INT IDENTITY(1,1) CONSTRAINT PK_Units PRIMARY KEY,
    UnitName        NVARCHAR(30) NOT NULL,                  -- 30: the size of StockItems.Unit
    IsActive        BIT NOT NULL CONSTRAINT DF_Units_Active DEFAULT 1,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT UQ_Units_Name UNIQUE (UnitName),
    CONSTRAINT CK_Units_Name CHECK (LEN(LTRIM(RTRIM(UnitName))) > 0)
);

-- Donors (alter_24): name and logo; the logo prints on the right of the document header
CREATE TABLE Donors (
    DonorId          INT IDENTITY(1,1) CONSTRAINT PK_Donors PRIMARY KEY,
    DonorName        NVARCHAR(200) NOT NULL,
    LogoImage        VARBINARY(MAX) NULL,                   -- PNG or JPG, under 500 KB
    LogoContentType  NVARCHAR(50) NULL,                     -- image/png or image/jpeg
    IsActive         BIT NOT NULL CONSTRAINT DF_Donors_Active DEFAULT 1,
    RowVersion       ROWVERSION NOT NULL,
    CONSTRAINT UQ_Donors_Name UNIQUE (DonorName),
    CONSTRAINT CK_Donors_Name CHECK (LEN(LTRIM(RTRIM(DonorName))) > 0)
);

CREATE TABLE Projects (
    ProjectId       INT IDENTITY(1,1) PRIMARY KEY,
    ProjectCode     NVARCHAR(50) NOT NULL UNIQUE,
    ProjectName     NVARCHAR(200) NOT NULL,
    DonorName       NVARCHAR(200) NULL,                     -- kept equal to the name of DonorId's donor
    DonorId         INT NULL CONSTRAINT FK_Projects_Donor REFERENCES Donors(DonorId),   -- alter_24
    StartDate       DATE NULL,
    EndDate         DATE NULL,
    Currency        NCHAR(3) NOT NULL,                      -- the project's (donor's) currency
    ExchangeRate    DECIMAL(18,6) NOT NULL DEFAULT 1,       -- base-currency units for 1 unit of Currency; default for new budget lines
    RowVersion       ROWVERSION NOT NULL,
    CONSTRAINT CK_Projects_Rate CHECK (ExchangeRate > 0)
);

-- ------------------------------------------------------------
-- Chart of accounts, accounting settings, cash/bank account per payment method
-- ------------------------------------------------------------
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

CREATE TABLE dbo.AccountingSettings (
    SettingId               TINYINT NOT NULL PRIMARY KEY DEFAULT 1,   -- one row only
    BaseCurrency            NCHAR(3) NOT NULL DEFAULT N'USD',         -- reporting currency of the books
    AdvancesAccountId       INT NULL REFERENCES dbo.ChartOfAccounts(AccountId),  -- debit when an advance is paid
    WithholdingTaxAccountId INT NULL REFERENCES dbo.ChartOfAccounts(AccountId),  -- credit for tax withheld on a payment voucher
    FxGainAccountId         INT NULL REFERENCES dbo.ChartOfAccounts(AccountId),
    FxLossAccountId         INT NULL REFERENCES dbo.ChartOfAccounts(AccountId),
    RequireSeparatePoster   BIT NOT NULL DEFAULT 1,                   -- 1 = the person who prepared a journal entry cannot post it
    CONSTRAINT CK_AccSettings_One CHECK (SettingId = 1)
);

CREATE TABLE dbo.PaymentAccounts (
    PaymentAccountId INT IDENTITY(1,1) PRIMARY KEY,
    PaymentMethod    NVARCHAR(30) NOT NULL,                  -- same values as PaymentVouchers.PaymentMethod
    Currency         NCHAR(3) NOT NULL,
    AccountId        INT NOT NULL REFERENCES dbo.ChartOfAccounts(AccountId),   -- the cash / bank account credited when paying
    LocationId       INT NULL CONSTRAINT FK_PaymentAccounts_Location FOREIGN KEY REFERENCES dbo.Locations (LocationId),
                     -- the branch whose cash box this is (Cash only); blank = main office cash, or a shared account
    CONSTRAINT UQ_PaymentAccounts_Office UNIQUE (PaymentMethod, Currency, LocationId),   -- only one blank office per method and currency
    CONSTRAINT CK_PaymentAccounts_OfficeCash CHECK (LocationId IS NULL OR PaymentMethod = N'Cash'),
    CONSTRAINT CK_PaymentAccounts_Method CHECK (PaymentMethod IN ('BankTransfer','Cheque','Cash','MobileMoney'))
);

CREATE TABLE BudgetLines (
    BudgetLineId    INT IDENTITY(1,1) PRIMARY KEY,
    ProjectId       INT NOT NULL REFERENCES Projects(ProjectId),
    BudgetCode      NVARCHAR(50) NOT NULL,
    BudgetGroup     NVARCHAR(150) NULL,                     -- group level 1
    BudgetGroup2    NVARCHAR(150) NULL,                     -- group level 2 (alter_18)
    BudgetGroup3    NVARCHAR(150) NULL,                     -- group level 3 (alter_18)
    SubActivity     NVARCHAR(300) NULL,
    Description     NVARCHAR(300) NULL,
    ApprovedAmount  DECIMAL(18,2) NOT NULL DEFAULT 0,
    CommittedAmount DECIMAL(18,2) NOT NULL DEFAULT 0,
    SpentAmount     DECIMAL(18,2) NOT NULL DEFAULT 0,
    Currency        NCHAR(3) NOT NULL,                      -- amounts above are in this currency
    ExchangeRate    DECIMAL(18,6) NOT NULL DEFAULT 1,       -- base-currency units for 1 unit of Currency; payment vouchers read it from here
    AccountId       INT NULL,                               -- expense account of the chart this line is booked to
    BudgetAccountType NVARCHAR(12) NOT NULL DEFAULT N'Expense',   -- always 'Expense': the foreign key below then rejects any other account type
    -- details (alter_17), all optional
    LocationId      INT NULL CONSTRAINT FK_BL_Location FOREIGN KEY REFERENCES dbo.Locations (LocationId),
    FundCode        NVARCHAR(50) NULL,
    Activity        NVARCHAR(300) NULL,
    UnitId          INT NULL CONSTRAINT FK_BL_Unit FOREIGN KEY REFERENCES dbo.Units (UnitId),
    UnitQuantity    DECIMAL(18,3) NULL,
    Duration        DECIMAL(9,2) NULL,                      -- blank counts as 1
    UnitCost        DECIMAL(18,2) NULL,
    Note            NVARCHAR(1000) NULL,
    RowVersion       ROWVERSION NOT NULL,
    CONSTRAINT UQ_BudgetLines UNIQUE (ProjectId, BudgetCode),
    CONSTRAINT UQ_BudgetLines_IdProject UNIQUE (BudgetLineId, ProjectId),   -- used by JournalEntryLines
    CONSTRAINT CK_BL_Rate CHECK (ExchangeRate > 0),
    CONSTRAINT CK_BL_Details CHECK ((UnitQuantity IS NULL OR UnitQuantity > 0) AND (Duration IS NULL OR Duration > 0) AND (UnitCost IS NULL OR UnitCost >= 0)),
    CONSTRAINT CK_BL_AccountType CHECK (BudgetAccountType = N'Expense'),
    CONSTRAINT FK_BL_Account FOREIGN KEY (AccountId, BudgetAccountType)
        REFERENCES ChartOfAccounts (AccountId, AccountType)
);

-- Saved column maps of the budget upload (alter_18): users upload their own budget files.
CREATE TABLE dbo.BudgetImportFormats (
    FormatId        INT IDENTITY(1,1) CONSTRAINT PK_BudgetImportFormats PRIMARY KEY,
    FormatName      NVARCHAR(100) NOT NULL,
    SheetName       NVARCHAR(100) NULL,                     -- NULL: the first visible sheet
    HeadingRow      INT NOT NULL CONSTRAINT DF_BudgetImportFormats_Row DEFAULT 1,
    ColumnMap       NVARCHAR(MAX) NOT NULL,                 -- JSON: budget line column -> heading in the file ("@F" = column F)
    UpdatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_BudgetImportFormats_At DEFAULT SYSDATETIME(),
    UpdatedById     INT NULL,                               -- the user who saved it last (no relation: a map outlives its user)
    CONSTRAINT UQ_BudgetImportFormats_Name UNIQUE (FormatName),
    CONSTRAINT CK_BudgetImportFormats_Row CHECK (HeadingRow BETWEEN 1 AND 1000)
);

-- ------------------------------------------------------------
-- Sub-budgets: a named part of a project's master budget (its budget lines) for one quarter.
-- Draft and Open sub-budgets reserve their full line amounts on the master budget.
-- A Closed one keeps only what is committed and spent; the rest is free to allocate again.
-- ------------------------------------------------------------
CREATE TABLE SubBudgets (
    SubBudgetId     INT IDENTITY(1,1) PRIMARY KEY,
    ProjectId       INT NOT NULL REFERENCES Projects(ProjectId),
    SubBudgetName   NVARCHAR(150) NOT NULL,                -- entered by the user
    BudgetYear      INT NOT NULL,
    BudgetQuarter   INT NOT NULL,
    Notes           NVARCHAR(1000) NULL,
    Status          NVARCHAR(20) NOT NULL DEFAULT N'Draft',
    CreatedById     INT NOT NULL REFERENCES Users(UserId),
    CreatedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    UpdatedAt       DATETIME2 NULL,
    RowVersion      ROWVERSION NOT NULL,
    LocationId      INT NULL CONSTRAINT FK_SubBudgets_Location FOREIGN KEY REFERENCES Locations (LocationId),
                                                            -- alter_22: the office that uses it; NULL = every office
    CONSTRAINT UQ_SubBudgets_Name UNIQUE (ProjectId, SubBudgetName),
    CONSTRAINT UQ_SubBudgets_IdProject UNIQUE (SubBudgetId, ProjectId),   -- used by SubBudgetLines
    CONSTRAINT CK_SubBudgets_Year    CHECK (BudgetYear BETWEEN 2000 AND 2100),
    CONSTRAINT CK_SubBudgets_Quarter CHECK (BudgetQuarter BETWEEN 1 AND 4),
    CONSTRAINT CK_SubBudgets_Status  CHECK (Status IN (N'Draft', N'Open', N'Closed'))
);

-- The two composite keys make the database reject a line taken from another project's master budget.
CREATE TABLE SubBudgetLines (
    SubBudgetLineId INT IDENTITY(1,1) PRIMARY KEY,
    SubBudgetId     INT NOT NULL,
    ProjectId       INT NOT NULL,
    BudgetLineId    INT NOT NULL,                          -- the master budget line it is taken from
    Amount          DECIMAL(18,2) NOT NULL,                -- partial amount, in the master line's currency
    CommittedAmount DECIMAL(18,2) NOT NULL DEFAULT 0,
    SpentAmount     DECIMAL(18,2) NOT NULL DEFAULT 0,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT FK_SBL_SubBudget FOREIGN KEY (SubBudgetId, ProjectId)
        REFERENCES SubBudgets (SubBudgetId, ProjectId) ON DELETE CASCADE,
    CONSTRAINT FK_SBL_BudgetLine FOREIGN KEY (BudgetLineId, ProjectId)
        REFERENCES BudgetLines (BudgetLineId, ProjectId),
    CONSTRAINT UQ_SBL_Line UNIQUE (SubBudgetId, BudgetLineId),
    CONSTRAINT UQ_SBL_IdBudgetLine UNIQUE (SubBudgetLineId, BudgetLineId),   -- used by the document lines
    CONSTRAINT CK_SBL_Amounts CHECK (Amount >= 0 AND CommittedAmount >= 0 AND SpentAmount >= 0)
);

CREATE INDEX IX_SBL_BudgetLine ON SubBudgetLines (BudgetLineId);

CREATE TABLE Suppliers (
    SupplierId      INT IDENTITY(1,1) PRIMARY KEY,
    SupplierName    NVARCHAR(200) NOT NULL,
    SupplierGroup   NVARCHAR(150) NULL,
    ContactPerson   NVARCHAR(200) NULL,
    ContactPosition NVARCHAR(150) NULL,
    Phone           NVARCHAR(50) NULL,
    Email           NVARCHAR(200) NULL,
    Address         NVARCHAR(500) NULL,
    IsApproved      BIT NOT NULL DEFAULT 0,
    RowVersion       ROWVERSION NOT NULL
);

-- ------------------------------------------------------------
-- Shared document table: PR and PO
-- ------------------------------------------------------------
CREATE TABLE PurchaseDocuments (
    DocumentId          INT IDENTITY(1,1) PRIMARY KEY,
    DocType             CHAR(2) NOT NULL,                 -- 'PR' or 'PO'
    DocNumber           NVARCHAR(30) NOT NULL,            -- e.g. PR-2026-0001, PO-2026-0001
    SourceDocumentId    INT NULL REFERENCES PurchaseDocuments(DocumentId), -- PO -> main source PR (optional)

    -- Common fields
    CreatedById         INT NOT NULL REFERENCES Users(UserId),   -- requester for PR, buyer for PO
    LocationId          INT NULL REFERENCES Locations(LocationId),
    DocDate             DATE NOT NULL DEFAULT CAST(SYSDATETIME() AS DATE),
    RequiredByDate      DATE NULL,
    Justification       NVARCHAR(1000) NULL,
    OverBudgetNote      NVARCHAR(1000) NULL,          -- PR saved over budget: what is over (alter_19); NULL = within budget
    MethodLimitNote     NVARCHAR(1000) NULL,          -- PO submitted with a total outside its procurement method's limits (alter_23); NULL = within
    DonorId             INT NULL CONSTRAINT FK_PD_Donor REFERENCES Donors(DonorId),   -- alter_24; empty = taken from the budget lines' project when saved
    Priority            NVARCHAR(10) NOT NULL DEFAULT 'Normal',
    Status              NVARCHAR(30) NOT NULL DEFAULT 'Draft',
    CurrentHolderId     INT NULL REFERENCES Users(UserId),
    Currency            NCHAR(3) NOT NULL,
    TotalEstimatedAmount DECIMAL(18,2) NOT NULL DEFAULT 0,
    TotalActualAmount   DECIMAL(18,2) NULL,

    -- PR-only fields
    FulfilmentType      NVARCHAR(20) NULL,                -- 'PO' or 'DirectPurchase'

    -- PO-only fields
    SupplierId          INT NULL REFERENCES Suppliers(SupplierId),
    PaymentTerms        NVARCHAR(200) NULL,
    DeliveryTerms       NVARCHAR(200) NULL,
    DeliveryDate        DATE NULL,
    TaxAmount           DECIMAL(18,2) NULL,
    TotalAmount         DECIMAL(18,2) NULL,               -- agreed PO total including tax

    -- Kind of payable this document is; a payment voucher may point only to these:
    --   'PO' = purchase order, 'DP' = PR closed as a direct purchase, NULL = PR that goes on to a PO
    PayableType         AS CAST(CASE WHEN DocType = 'PO' THEN 'PO'
                                     WHEN DocType = 'PR' AND FulfilmentType = 'DirectPurchase' THEN 'DP'
                                END AS CHAR(2)) PERSISTED,

    CreatedAt           DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    UpdatedAt           DATETIME2 NULL,
    RowVersion       ROWVERSION NOT NULL,

    CONSTRAINT UQ_PurchaseDocuments_Number UNIQUE (DocType, DocNumber),
    CONSTRAINT UQ_PD_IdType UNIQUE (DocumentId, DocType),
    CONSTRAINT UQ_PD_IdPayable UNIQUE (DocumentId, PayableType),   -- used by PaymentVouchers
    CONSTRAINT CK_PD_DocType   CHECK (DocType IN ('PR','PO')),
    CONSTRAINT CK_PD_Priority  CHECK (Priority IN ('Normal','Urgent')),

    -- Valid statuses depend on the document type
    CONSTRAINT CK_PD_Status CHECK (
        (DocType = 'PR' AND Status IN ('Draft','Submitted','Returned','Approved','Rejected','Purchased','Closed','Cancelled'))
     OR (DocType = 'PO' AND Status IN ('Draft','Issued','PartiallyDelivered','Delivered','Invoiced','Paid','Closed','Cancelled'))
    ),

    -- PR must say how it is fulfilled; PO must not
    CONSTRAINT CK_PD_Fulfilment CHECK (
        (DocType = 'PR' AND FulfilmentType IN ('PO','DirectPurchase'))
     OR (DocType = 'PO' AND FulfilmentType IS NULL)
    ),

    -- PO must have a supplier; PR must not carry PO-only fields
    CONSTRAINT CK_PD_POFields CHECK (
        (DocType = 'PO' AND SupplierId IS NOT NULL)
     OR (DocType = 'PR' AND SupplierId IS NULL AND PaymentTerms IS NULL
         AND DeliveryTerms IS NULL AND DeliveryDate IS NULL
         AND TaxAmount IS NULL AND TotalAmount IS NULL)
    )
);

CREATE INDEX IX_Projects_Donor ON Projects (DonorId);
CREATE INDEX IX_PD_CurrentHolder ON PurchaseDocuments (CurrentHolderId, Status);
CREATE INDEX IX_PD_TypeStatus    ON PurchaseDocuments (DocType, Status);

-- ------------------------------------------------------------
-- Items (used by both PR and PO)
-- ------------------------------------------------------------
CREATE TABLE PurchaseDocumentItems (
    ItemId              INT IDENTITY(1,1) PRIMARY KEY,
    DocumentId          INT NOT NULL REFERENCES PurchaseDocuments(DocumentId) ON DELETE CASCADE,
    LineNumber          INT NOT NULL,
    BudgetLineId        INT NOT NULL REFERENCES BudgetLines(BudgetLineId),
    SubBudgetLineId     INT NULL,                                 -- sub-budget line the money is taken from
    ItemDescription     NVARCHAR(500) NOT NULL,
    Unit                NVARCHAR(50) NULL,                        -- the unit name as saved on the document
    UnitId              INT NULL CONSTRAINT FK_PDI_Unit FOREIGN KEY REFERENCES dbo.Units (UnitId),

    -- Estimated (PR) / ordered (PO). Total = quantity x frequency x unit price
    Quantity            DECIMAL(18,3) NOT NULL,
    Frequency           DECIMAL(9,2) NOT NULL CONSTRAINT DF_PDI_Frequency DEFAULT 1,
    EstimatedUnitPrice  DECIMAL(18,2) NOT NULL DEFAULT 0,
    EstimatedTotal      AS CAST(ROUND(Quantity * Frequency * EstimatedUnitPrice, 2) AS DECIMAL(18,2)) PERSISTED,

    -- Link a PO item back to the PR item it came from
    -- (this keeps one PR -> many POs and many PRs -> one PO possible)
    SourceItemId        INT NULL REFERENCES PurchaseDocumentItems(ItemId),

    -- PO-only
    AgreedUnitPrice     DECIMAL(18,2) NULL,
    ReceivedQuantity    DECIMAL(18,3) NULL,

    -- Actual purchase (direct purchases closed on the PR, or final actuals)
    ActualQuantity      DECIMAL(18,3) NULL,
    ActualFrequency     DECIMAL(9,2) NULL,
    ActualUnitPrice     DECIMAL(18,2) NULL,
    ActualTotal         AS CAST(ROUND(ActualQuantity * ISNULL(ActualFrequency, 1) * ActualUnitPrice, 2) AS DECIMAL(18,2)) PERSISTED,
    ActualSupplierId    INT NULL REFERENCES Suppliers(SupplierId),
    PurchaseDate        DATE NULL,
    ReceiptNumber       NVARCHAR(100) NULL,

    -- alter_25: the item is a fixed asset of this category (FK_PDI_AssetCategory is added after AssetCategories); empty = not an asset
    AssetCategoryId     INT NULL,
    AssetOwnership      NVARCHAR(20) NULL,                        -- Organisation (capitalised) or Donor (stays an expense)

    CONSTRAINT UQ_PDI_Line UNIQUE (DocumentId, LineNumber),
    CONSTRAINT CK_PDI_Asset CHECK ((AssetCategoryId IS NULL AND AssetOwnership IS NULL)
                                OR (AssetCategoryId IS NOT NULL AND AssetOwnership IN (N'Organisation', N'Donor'))),
    CONSTRAINT UQ_PDI_ItemDoc    UNIQUE (ItemId, DocumentId),     -- used by PaymentVoucherLines
    CONSTRAINT UQ_PDI_ItemBudget UNIQUE (ItemId, BudgetLineId),   -- used by PaymentVoucherLines
    CONSTRAINT FK_PDI_SubBudgetLine FOREIGN KEY (SubBudgetLineId, BudgetLineId)
        REFERENCES SubBudgetLines (SubBudgetLineId, BudgetLineId),
    CONSTRAINT CK_PDI_Qty  CHECK (Quantity > 0),
    -- quantity x frequency must have at most 3 decimals: receipts and vouchers record total units with 3 decimals
    CONSTRAINT CK_PDI_Frequency CHECK (Frequency > 0 AND Quantity * Frequency = ROUND(Quantity * Frequency, 3)),
    CONSTRAINT CK_PDI_ActualFrequency CHECK (ActualFrequency IS NULL OR ActualFrequency > 0)
);

CREATE INDEX IX_PDI_Source ON PurchaseDocumentItems (SourceItemId);
CREATE INDEX IX_PDI_Budget ON PurchaseDocumentItems (BudgetLineId);
CREATE INDEX IX_PDI_SubBudget ON PurchaseDocumentItems (SubBudgetLineId);

-- ------------------------------------------------------------
-- Procurement: methods, details (one record per PO), bids
-- ------------------------------------------------------------
CREATE TABLE ProcurementMethods (
    MethodId        INT IDENTITY(1,1) PRIMARY KEY,
    MethodName      NVARCHAR(100) NOT NULL UNIQUE,   -- Direct Purchase, Three Quotations, RFQ, Open Tender, Restricted Tender, Sole Source, Emergency
    MinQuotations   TINYINT NOT NULL DEFAULT 0,
    MinAmount       DECIMAL(18,2) NULL,              -- lowest order total for the method, in the base currency; NULL = no lower limit (alter_23)
    MaxAmount       DECIMAL(18,2) NULL,              -- highest order total (inclusive), in the base currency; NULL = no upper limit
    Currency        NCHAR(3) NULL,                   -- the base currency when a limit is set
    IsActive        BIT NOT NULL DEFAULT 1,
    CONSTRAINT CK_PM_Limits CHECK ((MinAmount IS NULL OR MinAmount >= 0) AND (MaxAmount IS NULL OR MaxAmount >= 0)
                                   AND (MinAmount IS NULL OR MaxAmount IS NULL OR MinAmount <= MaxAmount))
);

CREATE TABLE ProcurementDetails (
    ProcurementId       INT IDENTITY(1,1) PRIMARY KEY,
    DocumentId          INT NOT NULL,                 -- the PO in PurchaseDocuments
    DocType             CHAR(2) NOT NULL DEFAULT 'PO',
    MethodId            INT NOT NULL REFERENCES ProcurementMethods(MethodId),
    MethodJustification NVARCHAR(1000) NULL,          -- required for sole source / emergency

    -- Tender / quotation process
    TenderReference     NVARCHAR(100) NULL,           -- RFQ / ITB number
    IssueDate           DATE NULL,
    ClosingDate         DATE NULL,
    QuotationsReceived  TINYINT NULL,
    EvaluationDate      DATE NULL,
    EvaluationSummary   NVARCHAR(2000) NULL,
    AwardDate           DATE NULL,
    AwardJustification  NVARCHAR(1000) NULL,

    -- Contract (one contract per PO)
    ContractNumber      NVARCHAR(50) NULL,
    ContractStartDate   DATE NULL,
    ContractEndDate     DATE NULL,
    ContractValue       DECIMAL(18,2) NULL,
    Currency            NCHAR(3) NULL,

    -- Contract terms (PaymentTerms and DeliveryTerms stay on the PO header)
    WarrantyPeriod      NVARCHAR(100) NULL,
    LatePenaltyPercent  DECIMAL(5,2) NULL,
    AdvancePaymentPercent DECIMAL(5,2) NULL,
    RetentionPercent    DECIMAL(5,2) NULL,
    PerformanceGuaranteeRequired BIT NOT NULL DEFAULT 0,
    SpecialConditions   NVARCHAR(2000) NULL,

    -- Donor compliance
    DonorRulesApplied   NVARCHAR(200) NULL,
    WaiverRequired      BIT NOT NULL DEFAULT 0,
    WaiverReference     NVARCHAR(100) NULL,
    ConflictOfInterestDeclared BIT NOT NULL DEFAULT 0,

    ProcurementOfficerId INT NULL REFERENCES Users(UserId),
    CreatedAt           DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    UpdatedAt           DATETIME2 NULL,

    CONSTRAINT UQ_ProcDetails_PO   UNIQUE (DocumentId),          -- one record per PO
    CONSTRAINT CK_ProcDetails_Type CHECK (DocType = 'PO'),       -- only POs, never PRs
    CONSTRAINT FK_ProcDetails_PO   FOREIGN KEY (DocumentId, DocType)
        REFERENCES PurchaseDocuments (DocumentId, DocType)
);

-- Contract number must be unique when filled in
CREATE UNIQUE INDEX UX_ProcDetails_Contract
    ON ProcurementDetails (ContractNumber) WHERE ContractNumber IS NOT NULL;

CREATE TABLE ProcurementBids (
    BidId           INT IDENTITY(1,1) PRIMARY KEY,
    ProcurementId   INT NOT NULL REFERENCES ProcurementDetails(ProcurementId) ON DELETE CASCADE,
    SupplierId      INT NOT NULL REFERENCES Suppliers(SupplierId),
    BidAmount       DECIMAL(18,2) NOT NULL,
    Currency        NCHAR(3) NOT NULL,
    Score           DECIMAL(5,2) NULL,
    IsSelected      BIT NOT NULL DEFAULT 0,
    Remarks         NVARCHAR(1000) NULL,
    QuotationFilePath NVARCHAR(500) NULL,
    ReceivedAt      DATETIME2 NULL,
    CONSTRAINT UQ_Bid_Supplier UNIQUE (ProcurementId, SupplierId)
);

-- ------------------------------------------------------------
-- Advances (no item lines, no budget lines: approval only, no effect on the budget)
-- Uses the same three-step approval route as the PR (workflow DocType 'AD').
-- ------------------------------------------------------------
CREATE TABLE Advances (
    AdvanceId       INT IDENTITY(1,1) PRIMARY KEY,
    AdvanceNumber   NVARCHAR(30) NOT NULL UNIQUE,                 -- e.g. AD-2026-0001
    RequesterId     INT NOT NULL REFERENCES Users(UserId),        -- the employee who receives the money
    LocationId      INT NULL REFERENCES Locations(LocationId),
    ProjectId       INT NULL REFERENCES Projects(ProjectId),      -- for information only, no budget line
    Purpose         NVARCHAR(4000) NOT NULL,                      -- large free-text box on the form
    AdvanceDate     DATE NOT NULL DEFAULT CAST(SYSDATETIME() AS DATE),
    RequiredByDate  DATE NULL,
    Amount          DECIMAL(18,2) NOT NULL,
    Currency        NCHAR(3) NOT NULL,
    ExchangeRate    DECIMAL(18,6) NOT NULL DEFAULT 1,             -- base-currency units for 1 unit of Currency (from the project when it has one)
    Priority        NVARCHAR(10) NOT NULL DEFAULT 'Normal',
    Status          NVARCHAR(20) NOT NULL DEFAULT 'Draft',
    CurrentHolderId INT NULL REFERENCES Users(UserId),
    CreatedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    UpdatedAt       DATETIME2 NULL,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT UQ_Advances_Voucher UNIQUE (AdvanceId, Currency, Amount),  -- lets a voucher copy the exact amount
    CONSTRAINT CK_Advances_Amount   CHECK (Amount > 0),
    CONSTRAINT CK_Advances_Rate     CHECK (ExchangeRate > 0),
    CONSTRAINT CK_Advances_Priority CHECK (Priority IN ('Normal','Urgent')),
    CONSTRAINT CK_Advances_Status   CHECK (Status IN ('Draft','Submitted','Returned','Approved','Paid','Closed','Rejected','Cancelled'))
);

CREATE INDEX IX_Advances_Holder ON Advances (CurrentHolderId, Status);
CREATE INDEX IX_Advances_Requester ON Advances (RequesterId, Status);

-- ------------------------------------------------------------
-- Payment Voucher (linked to a PO, to a PR closed as a direct purchase, or to an advance;
-- a PO or direct purchase can have several PVs for partial payments, an advance only one)
-- ------------------------------------------------------------
CREATE TABLE PaymentVouchers (
    PVId            INT IDENTITY(1,1) PRIMARY KEY,
    PVNumber        NVARCHAR(30) NOT NULL UNIQUE,
    DocumentId      INT NULL,                         -- the PO, or the direct-purchase PR, being paid (empty for an advance or a direct voucher)
    AdvanceId       INT NULL,                         -- the advance being paid (empty for a PO or PR)
    SourceType      CHAR(2) NOT NULL DEFAULT 'PO',    -- 'PO', 'DP' (direct purchase PR), 'AD' (advance) or 'DV' (direct payment voucher, alter_21)
    SupplierId      INT NULL REFERENCES Suppliers(SupplierId),   -- payee of a PO / PR; empty for an advance (payee = the advance requester)
    -- direct payment vouchers (alter_21): who is paid and the office
    PayeeType       NVARCHAR(10) NULL,                -- 'Supplier' (SupplierId), 'Employee' (PayeeUserId) or 'Other' (PayeeName)
    PayeeUserId     INT NULL CONSTRAINT FK_PV_PayeeUser FOREIGN KEY REFERENCES Users (UserId),
    PayeeName       NVARCHAR(200) NULL,
    PayeeReference  NVARCHAR(100) NULL,               -- ID or phone of an 'Other' payee
    LocationId      INT NULL CONSTRAINT FK_PV_Location FOREIGN KEY REFERENCES Locations (LocationId),
    InvoiceNumber   NVARCHAR(100) NULL,
    InvoiceDate     DATE NULL,
    PaymentMethod   NVARCHAR(30) NULL,                -- BankTransfer, Cheque, Cash, MobileMoney
    BankAccount     NVARCHAR(100) NULL,
    CashLocationId  INT NULL CONSTRAINT FK_PV_CashLocation FOREIGN KEY REFERENCES Locations (LocationId),
                                                      -- cash payments: the branch whose cash paid; blank = main office
    PaymentReference NVARCHAR(100) NULL,              -- cheque or transfer number
    PVDate          DATE NOT NULL DEFAULT CAST(SYSDATETIME() AS DATE),
    PaymentDate     DATE NULL,
    Currency        NCHAR(3) NOT NULL,
    GrossAmount     DECIMAL(18,2) NOT NULL,
    TaxWithheld     DECIMAL(18,2) NOT NULL DEFAULT 0,
    NetAmount       AS (GrossAmount - TaxWithheld) PERSISTED,
    Description     NVARCHAR(1000) NULL,
    DonorId         INT NULL CONSTRAINT FK_PV_Donor REFERENCES Donors(DonorId),   -- alter_24
    Status          NVARCHAR(20) NOT NULL DEFAULT 'Draft',
    PreparedById    INT NOT NULL REFERENCES Users(UserId),
    CurrentHolderId INT NULL REFERENCES Users(UserId),
    CreatedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    UpdatedAt       DATETIME2 NULL,
    RowVersion       ROWVERSION NOT NULL,
    CONSTRAINT UQ_PV_IdDoc UNIQUE (PVId, DocumentId),             -- used by PaymentVoucherLines
    CONSTRAINT CK_PV_Status CHECK (Status IN ('Draft','InApproval','Approved','Paid','Rejected','Cancelled','Closed')),
    CONSTRAINT CK_PV_SourceType CHECK (SourceType IN ('PO','DP','AD','DV')),
    CONSTRAINT CK_PV_PayeeType CHECK (PayeeType IS NULL OR PayeeType IN (N'Supplier', N'Employee', N'Other')),
    -- exactly one kind of source; an advance voucher has no supplier and no tax; a direct voucher names who it pays
    CONSTRAINT CK_PV_SourceShape CHECK (
        (SourceType IN ('PO','DP') AND DocumentId IS NOT NULL AND AdvanceId IS NULL AND SupplierId IS NOT NULL)
     OR (SourceType = 'AD' AND AdvanceId IS NOT NULL AND DocumentId IS NULL AND SupplierId IS NULL AND TaxWithheld = 0)
     OR (SourceType = 'DV' AND DocumentId IS NULL AND AdvanceId IS NULL AND LocationId IS NOT NULL AND (
            (PayeeType = N'Supplier' AND SupplierId IS NOT NULL AND PayeeUserId IS NULL)
         OR (PayeeType = N'Employee' AND PayeeUserId IS NOT NULL AND SupplierId IS NULL)
         OR (PayeeType = N'Other' AND PayeeName IS NOT NULL AND SupplierId IS NULL AND PayeeUserId IS NULL)))
    ),
    -- rejects a PR that is not a direct purchase, so the same purchase cannot be paid twice
    CONSTRAINT FK_PV_Source FOREIGN KEY (DocumentId, SourceType)
        REFERENCES PurchaseDocuments (DocumentId, PayableType),
    -- the voucher amount and currency must equal the advance's; the advance amount cannot change afterwards
    CONSTRAINT FK_PV_Advance FOREIGN KEY (AdvanceId, Currency, GrossAmount)
        REFERENCES Advances (AdvanceId, Currency, Amount)
);

-- One voucher per advance. A rejected or cancelled voucher frees the advance for a replacement.
CREATE UNIQUE INDEX UX_PV_OnePerAdvance
    ON PaymentVouchers (AdvanceId)
    WHERE AdvanceId IS NOT NULL AND Status <> 'Rejected' AND Status <> 'Cancelled';

-- Payment lines read from the order items.
-- ItemId points to the item being paid: a PO item, or a PR item when the PR was a direct purchase.
-- ItemId stays empty for charges that are not an order item (advance, freight, tax).
-- The composite keys make the database reject a line whose item belongs to a different document
-- than the voucher, or whose budget line differs from the item's budget line.
CREATE TABLE PaymentVoucherLines (
    PVLineId        INT IDENTITY(1,1) PRIMARY KEY,
    PVId            INT NOT NULL CONSTRAINT FK_PVL_PV FOREIGN KEY REFERENCES PaymentVouchers (PVId),
    DocumentId      INT NULL,                         -- the PO or direct-purchase PR; must equal the voucher's source; empty on a direct voucher (alter_21)
    ItemId          INT NULL,                         -- item being paid (PO item, or PR item for a direct purchase)
    BudgetLineId    INT NOT NULL REFERENCES BudgetLines(BudgetLineId),
    SubBudgetLineId INT NULL,
    Description     NVARCHAR(500) NULL,
    PaidQuantity    DECIMAL(18,3) NULL,
    Amount          DECIMAL(18,2) NOT NULL,                       -- in the budget line's currency
    ExchangeRate    DECIMAL(18,6) NOT NULL DEFAULT 1,             -- copied from BudgetLines.ExchangeRate when the voucher is saved and again when it is paid
    AmountBase      AS CAST(ROUND(Amount * ExchangeRate, 2) AS DECIMAL(18,2)) PERSISTED,   -- in the base currency
    CONSTRAINT CK_PVL_Rate CHECK (ExchangeRate > 0),
    CONSTRAINT CK_PVL_ItemNeedsOrder CHECK (DocumentId IS NOT NULL OR ItemId IS NULL),   -- a line without an order pays no order item
    CONSTRAINT FK_PVL_Voucher FOREIGN KEY (PVId, DocumentId)
        REFERENCES PaymentVouchers (PVId, DocumentId) ON DELETE CASCADE,
    CONSTRAINT FK_PVL_ItemDoc FOREIGN KEY (ItemId, DocumentId)
        REFERENCES PurchaseDocumentItems (ItemId, DocumentId),
    CONSTRAINT FK_PVL_ItemBudget FOREIGN KEY (ItemId, BudgetLineId)
        REFERENCES PurchaseDocumentItems (ItemId, BudgetLineId),
    CONSTRAINT FK_PVL_SubBudgetLine FOREIGN KEY (SubBudgetLineId, BudgetLineId)
        REFERENCES SubBudgetLines (SubBudgetLineId, BudgetLineId)
);

CREATE INDEX IX_PVL_Item ON PaymentVoucherLines (ItemId);
CREATE INDEX IX_PVL_SubBudget ON PaymentVoucherLines (SubBudgetLineId);

-- ------------------------------------------------------------
-- Advance settlement: an employee settles a paid advance with the expenses (receipts) and gives back what is left.
-- Expenses cannot be more than the advance. Closing the settlement adds the expenses to Spent on the budget lines
-- and marks the advance Closed. Approved through the workflow type 'SE'.
-- ------------------------------------------------------------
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
    RefundCashLocationId INT NULL CONSTRAINT FK_SE_RefundCashLocation FOREIGN KEY REFERENCES dbo.Locations (LocationId),
                                                                   -- cash refunds: the branch whose cash received it; blank = main office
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

CREATE TABLE dbo.AdvanceSettlementLines (
    SettlementLineId INT IDENTITY(1,1) PRIMARY KEY,
    SettlementId     INT NOT NULL REFERENCES dbo.AdvanceSettlements(SettlementId) ON DELETE CASCADE,
    LineNumber       INT NOT NULL,
    ExpenseDate      DATE NOT NULL,
    Description      NVARCHAR(500) NOT NULL,
    ReceiptNumber    NVARCHAR(100) NULL,                           -- number on the receipt or invoice
    BudgetLineId     INT NOT NULL REFERENCES dbo.BudgetLines(BudgetLineId),
    SubBudgetLineId  INT NULL,
    UnitId           INT NULL CONSTRAINT FK_ASL_Unit FOREIGN KEY REFERENCES dbo.Units (UnitId),
    Unit             NVARCHAR(30) NULL,
    Quantity         DECIMAL(18,3) NULL,
    Frequency        DECIMAL(9,2) NULL,
    UnitCost         DECIMAL(18,2) NULL,
    Amount           DECIMAL(18,2) NOT NULL,                       -- in the advance's currency (= the budget line's currency)
    ExchangeRate     DECIMAL(18,6) NOT NULL DEFAULT 1,             -- copied from BudgetLines.ExchangeRate when saved and again when closed
    AmountBase       AS CAST(ROUND(Amount * ExchangeRate, 2) AS DECIMAL(18,2)) PERSISTED,
    CONSTRAINT UQ_SettlementLine UNIQUE (SettlementId, LineNumber),
    CONSTRAINT FK_ASL_SubBudgetLine FOREIGN KEY (SubBudgetLineId, BudgetLineId)
        REFERENCES dbo.SubBudgetLines (SubBudgetLineId, BudgetLineId),
    CONSTRAINT CK_ASL_Units CHECK (
        (Quantity IS NULL AND Frequency IS NULL AND UnitCost IS NULL)
     OR (Quantity IS NOT NULL AND Frequency IS NOT NULL AND UnitCost IS NOT NULL
         AND Quantity > 0 AND Frequency > 0 AND UnitCost > 0
         AND Quantity * Frequency = ROUND(Quantity * Frequency, 3)
         AND Amount = ROUND(Quantity * Frequency * UnitCost, 2))),
    CONSTRAINT CK_SettlementLine_Amount CHECK (Amount > 0),
    CONSTRAINT CK_SettlementLine_Rate   CHECK (ExchangeRate > 0)
);
CREATE INDEX IX_SettlementLine_Budget ON dbo.AdvanceSettlementLines (BudgetLineId);
CREATE INDEX IX_SettlementLine_SubBudget ON dbo.AdvanceSettlementLines (SubBudgetLineId);

-- ------------------------------------------------------------
-- Goods receipt (أمر استلام): goods or services arriving against a PO or a direct-purchase PR.
-- Confirming a receipt adds its accepted quantities to the item's ReceivedQuantity.
-- ------------------------------------------------------------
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

-- ------------------------------------------------------------
-- Journal entries (cash basis). A voucher that is Paid produces one 'Payment' entry:
--   Dr expense account of each budget line (project + budget line dimensions)
--   Cr tax payable (if tax was withheld)   Cr cash / bank account of the payment method
-- An advance that is Paid produces:  Dr Employee Advances   Cr cash / bank.
-- A posted entry is never edited: it is reversed by a new entry (see the triggers below).
-- ------------------------------------------------------------
CREATE TABLE dbo.JournalEntries (
    JEId            INT IDENTITY(1,1) PRIMARY KEY,
    JENumber        NVARCHAR(30) NOT NULL UNIQUE,            -- e.g. JE-2026-0001
    EntryDate       DATE NOT NULL,                           -- accounting date (cash basis: the payment date)
    JEType          NVARCHAR(20) NOT NULL DEFAULT 'Manual',  -- Payment, Settlement, Manual, Adjusting, Reversal, Depreciation, StockAdjustment, Opening
    Description     NVARCHAR(1000) NULL,
    PVId            INT NULL REFERENCES dbo.PaymentVouchers(PVId),          -- set on a 'Payment' entry made from a voucher
    SettlementId    INT NULL REFERENCES dbo.AdvanceSettlements(SettlementId), -- set on a 'Settlement' entry made from a settlement
    ReversalOfJEId  INT NULL REFERENCES dbo.JournalEntries(JEId),            -- set on a 'Reversal' entry
    AutoReverseDate DATE NULL,                               -- optional: reverse automatically on this date
    Status          NVARCHAR(20) NOT NULL DEFAULT 'Draft',   -- Draft, Posted, Reversed
    CreatedById     INT NOT NULL REFERENCES dbo.Users(UserId),
    CreatedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    PostedById      INT NULL REFERENCES dbo.Users(UserId),
    PostedAt        DATETIME2 NULL,
    UpdatedAt       DATETIME2 NULL,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT CK_JE_Type CHECK (JEType IN ('Payment','Settlement','Manual','Adjusting','Reversal','Depreciation','StockAdjustment','Opening')),
    CONSTRAINT CK_JE_Status CHECK (Status IN ('Draft','Posted','Reversed')),
    -- a Payment entry comes from a voucher, a Settlement entry from a settlement, every other type from neither
    CONSTRAINT CK_JE_Source CHECK (
        (JEType = 'Payment'    AND PVId IS NOT NULL AND SettlementId IS NULL)
     OR (JEType = 'Settlement' AND SettlementId IS NOT NULL AND PVId IS NULL)
     OR (JEType NOT IN ('Payment','Settlement') AND PVId IS NULL AND SettlementId IS NULL)),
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

CREATE TABLE dbo.JournalEntryLines (
    JELineId        INT IDENTITY(1,1) PRIMARY KEY,
    JEId            INT NOT NULL REFERENCES dbo.JournalEntries(JEId) ON DELETE CASCADE,
    LineNumber      INT NOT NULL,
    AccountId       INT NOT NULL REFERENCES dbo.ChartOfAccounts(AccountId),
    ProjectId       INT NULL REFERENCES dbo.Projects(ProjectId),        -- dimension: project (fund)
    BudgetLineId    INT NULL,                                           -- dimension: budget line (needs ProjectId)
    EmployeeId      INT NULL REFERENCES dbo.Users(UserId),              -- sub-ledger: employee (advances)
    SupplierId      INT NULL REFERENCES dbo.Suppliers(SupplierId),      -- sub-ledger: supplier
    LocationId      INT NULL CONSTRAINT FK_JEL_Location FOREIGN KEY REFERENCES dbo.Locations (LocationId),   -- office of the line; blank = main office
    AssetId         INT NULL,                                           -- the asset the line is about (alter_25; FK_JEL_Asset is added after FixedAssets)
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

-- ------------------------------------------------------------
-- Fixed asset register (custody and tracking). An item marked as an asset on a request or order becomes one asset per unit
-- when its voucher is paid; an organisation-owned asset is debited to its category's asset account, a donor-owned one stays
-- an expense of the budget line (alter_25). Photos and documents are rows of Attachments (AssetId).
-- ------------------------------------------------------------
CREATE TABLE dbo.AssetCategories (
    CategoryId      INT IDENTITY(1,1) PRIMARY KEY,
    CategoryName    NVARCHAR(100) NOT NULL UNIQUE,
    CategoryNameAr  NVARCHAR(100) NULL,
    DefaultUsefulLifeMonths INT NULL,                       -- suggested when an asset of this category is added
    IsActive        BIT NOT NULL DEFAULT 1,
    AssetAccountId      INT NULL CONSTRAINT FK_AssetCat_AssetAccount FOREIGN KEY REFERENCES dbo.ChartOfAccounts (AccountId),   -- alter_25
    AccumDepAccountId   INT NULL CONSTRAINT FK_AssetCat_AccumAccount FOREIGN KEY REFERENCES dbo.ChartOfAccounts (AccountId),
    DepExpenseAccountId INT NULL CONSTRAINT FK_AssetCat_DepAccount FOREIGN KEY REFERENCES dbo.ChartOfAccounts (AccountId),
    CONSTRAINT CK_AssetCat_Life CHECK (DefaultUsefulLifeMonths IS NULL OR DefaultUsefulLifeMonths > 0)
);

CREATE TABLE dbo.FixedAssets (
    AssetId         INT IDENTITY(1,1) PRIMARY KEY,
    AssetTag        NVARCHAR(30)  NOT NULL UNIQUE,           -- number stuck on the item, e.g. FA-2026-0001
    AssetName       NVARCHAR(200) NOT NULL,
    CategoryId      INT NOT NULL REFERENCES dbo.AssetCategories(CategoryId),
    SerialNumber    NVARCHAR(100) NULL,
    Brand           NVARCHAR(100) NULL,                      -- make / model
    PurchaseDate    DATE NOT NULL,
    Cost            DECIMAL(18,2) NOT NULL,                  -- in Currency
    Currency        NCHAR(3) NOT NULL,
    ExchangeRate    DECIMAL(18,6) NOT NULL DEFAULT 1,        -- base-currency units for 1 unit of Currency, at purchase
    CostBase        AS CAST(ROUND(Cost * ExchangeRate, 2) AS DECIMAL(18,2)) PERSISTED,
    SalvageValue    DECIMAL(18,2) NOT NULL DEFAULT 0,        -- expected value at the end of its life (in Currency)
    UsefulLifeMonths INT NULL,                               -- empty = not depreciated in the report
    SupplierId      INT NULL REFERENCES dbo.Suppliers(SupplierId),
    ProjectId       INT NULL REFERENCES dbo.Projects(ProjectId),        -- project that paid for it
    BudgetLineId    INT NULL,                                           -- budget line that paid for it (needs ProjectId)
    PVId            INT NULL REFERENCES dbo.PaymentVouchers(PVId),      -- voucher that paid for it, when known
    PVLineId        INT NULL CONSTRAINT FK_FA_PVLine FOREIGN KEY REFERENCES dbo.PaymentVoucherLines (PVLineId),   -- the voucher line (alter_25)
    LocationId      INT NULL REFERENCES dbo.Locations(LocationId),
    CustodianId     INT NULL REFERENCES dbo.Users(UserId),              -- who is responsible for it now
    OwnershipType   NVARCHAR(20) NOT NULL DEFAULT 'Organisation',       -- Organisation or Donor (title kept by the donor)
    Condition       NVARCHAR(20) NOT NULL DEFAULT 'Good',
    Status          NVARCHAR(20) NOT NULL DEFAULT 'Active',
    DisposalDate    DATE NULL,
    DisposalMethod  NVARCHAR(30) NULL,                       -- Sold, Donated, Transferred, Scrapped, Lost, Stolen
    DisposalProceeds DECIMAL(18,2) NULL,
    DisposalNotes   NVARCHAR(500) NULL,
    Notes           NVARCHAR(1000) NULL,
    CreatedById     INT NOT NULL REFERENCES dbo.Users(UserId),
    CreatedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    UpdatedAt       DATETIME2 NULL,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT CK_FA_Cost      CHECK (Cost >= 0),
    CONSTRAINT CK_FA_Rate      CHECK (ExchangeRate > 0),
    CONSTRAINT CK_FA_Salvage   CHECK (SalvageValue >= 0 AND SalvageValue <= Cost),
    CONSTRAINT CK_FA_Life      CHECK (UsefulLifeMonths IS NULL OR UsefulLifeMonths > 0),
    CONSTRAINT CK_FA_Ownership CHECK (OwnershipType IN ('Organisation','Donor')),
    CONSTRAINT CK_FA_Condition CHECK (Condition IN ('New','Good','Fair','Poor')),
    CONSTRAINT CK_FA_Status    CHECK (Status IN ('Active','InRepair','Disposed','Lost')),
    -- a disposed or lost asset has a date; an asset still in use has no disposal data
    CONSTRAINT CK_FA_Disposal  CHECK (
        (Status IN ('Disposed','Lost') AND DisposalDate IS NOT NULL)
     OR (Status NOT IN ('Disposed','Lost') AND DisposalDate IS NULL AND DisposalMethod IS NULL AND DisposalProceeds IS NULL)),
    CONSTRAINT CK_FA_BudgetProject CHECK (BudgetLineId IS NULL OR ProjectId IS NOT NULL),
    CONSTRAINT FK_FA_BudgetProject FOREIGN KEY (BudgetLineId, ProjectId)
        REFERENCES dbo.BudgetLines (BudgetLineId, ProjectId)
);
CREATE INDEX IX_FA_Status    ON dbo.FixedAssets (Status, CategoryId);
CREATE INDEX IX_FA_Location  ON dbo.FixedAssets (LocationId);
CREATE INDEX IX_FA_Custodian ON dbo.FixedAssets (CustodianId);
CREATE INDEX IX_FA_Project   ON dbo.FixedAssets (ProjectId);
CREATE INDEX IX_FA_PVLine    ON dbo.FixedAssets (PVLineId) WHERE PVLineId IS NOT NULL;

-- alter_25: the links that point forward to the asset tables
ALTER TABLE dbo.PurchaseDocumentItems ADD CONSTRAINT FK_PDI_AssetCategory FOREIGN KEY (AssetCategoryId) REFERENCES dbo.AssetCategories (CategoryId);
ALTER TABLE dbo.JournalEntryLines ADD CONSTRAINT FK_JEL_Asset FOREIGN KEY (AssetId) REFERENCES dbo.FixedAssets (AssetId);
CREATE INDEX IX_JEL_Asset ON dbo.JournalEntryLines (AssetId) WHERE AssetId IS NOT NULL;

-- ------------------------------------------------------------
-- Workflow engine for PR, PO and PV
-- Templates define the fixed sequence of steps; tasks are the inbox items.
-- This replaces the earlier ApprovalSteps and DocumentRouting tables.
-- ------------------------------------------------------------
CREATE TABLE WorkflowTemplates (
    TemplateId      INT IDENTITY(1,1) PRIMARY KEY,
    DocType         CHAR(2) NOT NULL,                 -- 'PR', 'PO', 'PV', 'AD', 'SE' (settlement), 'SI' (stock issue)
    TemplateName    NVARCHAR(100) NOT NULL,
    MinAmount       DECIMAL(18,2) NULL,               -- pick the chain by amount
    MaxAmount       DECIMAL(18,2) NULL,
    Currency        NCHAR(3) NULL,
    IsActive        BIT NOT NULL DEFAULT 1,
    CONSTRAINT CK_WT_DocType CHECK (DocType IN ('PR','PO','PV','AD','SE','SI'))
);

CREATE TABLE WorkflowTemplateSteps (
    TemplateStepId  INT IDENTITY(1,1) PRIMARY KEY,
    TemplateId      INT NOT NULL REFERENCES WorkflowTemplates(TemplateId) ON DELETE CASCADE,
    StepOrder       TINYINT NOT NULL,
    StepName        NVARCHAR(100) NOT NULL,           -- e.g. Requester, Budget Holder, Finance, Country Director
    ActionType      NVARCHAR(20) NOT NULL DEFAULT 'Sign',    -- Sign, Review, Approve
    RequiresSignature BIT NOT NULL DEFAULT 1,
    SlaHours        INT NULL,                         -- due time for the inbox
    CONSTRAINT UQ_WTS_Order UNIQUE (TemplateId, StepOrder),
    CONSTRAINT CK_WTS_Action CHECK (ActionType IN ('Sign','Review','Approve'))
);

-- Roles allowed to act on a step; the sender picks a person who holds one of these roles.
-- No rows = the document's creator signs (used for the Requester step).
CREATE TABLE WorkflowStepRoles (
    TemplateStepId  INT NOT NULL REFERENCES WorkflowTemplateSteps(TemplateStepId) ON DELETE CASCADE,
    RoleId          INT NOT NULL REFERENCES Roles(RoleId),
    PRIMARY KEY (TemplateStepId, RoleId)
);

CREATE TABLE WorkflowInstances (
    InstanceId      INT IDENTITY(1,1) PRIMARY KEY,
    DocType         CHAR(2) NOT NULL,                 -- PR, PO, PV, AD, SE or SI
    DocumentId      INT NOT NULL,                     -- DocumentId for PR/PO, PVId for PV, AdvanceId for AD, SettlementId for SE, IssueId for SI
    TemplateId      INT NOT NULL REFERENCES WorkflowTemplates(TemplateId),
    Status          NVARCHAR(20) NOT NULL DEFAULT 'InProgress',
    CurrentStepOrder TINYINT NULL,
    StartedById     INT NOT NULL REFERENCES Users(UserId),
    StartedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    CompletedAt     DATETIME2 NULL,
    ArchivedAt      DATETIME2 NULL,
    ArchivedById    INT NULL REFERENCES Users(UserId),
    CONSTRAINT CK_WI_DocType CHECK (DocType IN ('PR','PO','PV','AD','SE','SI')),
    CONSTRAINT CK_WI_Status  CHECK (Status IN ('InProgress','Completed','Rejected','Cancelled','Archived'))
);

-- A document can have only one running workflow at a time
CREATE UNIQUE INDEX UX_WI_ActivePerDocument
    ON WorkflowInstances (DocType, DocumentId) WHERE Status = 'InProgress';

CREATE TABLE WorkflowTasks (
    TaskId          INT IDENTITY(1,1) PRIMARY KEY,
    InstanceId      INT NOT NULL REFERENCES WorkflowInstances(InstanceId) ON DELETE CASCADE,
    StepOrder       TINYINT NOT NULL,
    StepName        NVARCHAR(100) NOT NULL,
    AssignedToId    INT NOT NULL REFERENCES Users(UserId),   -- chosen by the sender from the list
    AssignedById    INT NOT NULL REFERENCES Users(UserId),
    Status          NVARCHAR(20) NOT NULL DEFAULT 'Pending',
    AssignedAt      DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    OpenedAt        DATETIME2 NULL,                          -- first time the person opened it
    DueAt           DATETIME2 NULL,
    CompletedAt     DATETIME2 NULL,
    Comments        NVARCHAR(1000) NULL,
    SignatureImage  VARBINARY(MAX) NULL,                     -- copied from Users when signed
    SignedAt        DATETIME2 NULL,
    RowVersion       ROWVERSION NOT NULL,
    CONSTRAINT CK_WTask_Status CHECK (Status IN ('Pending','Approved','Rejected','Returned','Reassigned','Skipped'))
);

-- Sequential flow: only one pending task per workflow at any time
CREATE UNIQUE INDEX UX_WTask_OnePending
    ON WorkflowTasks (InstanceId) WHERE Status = 'Pending';

-- Inbox lookup
CREATE INDEX IX_WTask_Inbox ON WorkflowTasks (AssignedToId, Status);

-- Full tracking trail
CREATE TABLE WorkflowHistory (
    HistoryId       BIGINT IDENTITY(1,1) PRIMARY KEY,
    InstanceId      INT NOT NULL REFERENCES WorkflowInstances(InstanceId) ON DELETE CASCADE,
    TaskId          INT NULL REFERENCES WorkflowTasks(TaskId),
    Action          NVARCHAR(30) NOT NULL,
    FromUserId      INT NULL REFERENCES Users(UserId),
    ToUserId        INT NULL REFERENCES Users(UserId),
    ActionAt        DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    Note            NVARCHAR(1000) NULL,
    CONSTRAINT CK_WH_Action CHECK (Action IN
        ('Started','Sent','Opened','Signed','Rejected','Returned','Reassigned','Completed','Archived','Reopened','Cancelled'))
);

CREATE INDEX IX_WH_Instance ON WorkflowHistory (InstanceId, ActionAt);

-- Where a document goes after its last approval (alter_27): the role(s) that do the next step. The approved document shows
-- in their Inbox until that step is done. Changed on the Approval routes page.
CREATE TABLE dbo.WorkflowQueueRoles (
    DocType  CHAR(2) NOT NULL,
    RoleId   INT NOT NULL CONSTRAINT FK_WorkflowQueueRoles_Role FOREIGN KEY REFERENCES dbo.Roles (RoleId) ON DELETE CASCADE,
    CONSTRAINT PK_WorkflowQueueRoles PRIMARY KEY (DocType, RoleId),
    CONSTRAINT CK_WorkflowQueueRoles_DocType CHECK (DocType IN ('PR', 'PO', 'PV', 'AD', 'SE', 'SI'))
);

-- Read-only notices (alter_27): the person who prepared a document is told when it is approved
CREATE TABLE dbo.WorkflowNotices (
    NoticeId    INT IDENTITY(1,1) CONSTRAINT PK_WorkflowNotices PRIMARY KEY,
    UserId      INT NOT NULL CONSTRAINT FK_WorkflowNotices_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    InstanceId  INT NULL CONSTRAINT FK_WorkflowNotices_Instance FOREIGN KEY REFERENCES dbo.WorkflowInstances (InstanceId),
    DocType     CHAR(2) NOT NULL,
    DocumentId  INT NOT NULL,
    Message     NVARCHAR(500) NOT NULL,
    CreatedAt   DATETIME2 NOT NULL CONSTRAINT DF_WorkflowNotices_CreatedAt DEFAULT SYSDATETIME(),
    ReadAt      DATETIME2 NULL
);
CREATE INDEX IX_WorkflowNotices_User ON dbo.WorkflowNotices (UserId, ReadAt) INCLUDE (CreatedAt);
-- alter_31: reminders (DocType 'RM') reach a person at most once a week for each kind
CREATE UNIQUE INDEX UX_WorkflowNotices_Reminder ON dbo.WorkflowNotices (UserId, DocType, DocumentId) WHERE DocType = 'RM';

-- ------------------------------------------------------------
-- Attachments (quotations, specifications, receipts)
-- ------------------------------------------------------------
CREATE TABLE Attachments (
    AttachmentId    INT IDENTITY(1,1) PRIMARY KEY,
    DocumentId      INT NULL REFERENCES PurchaseDocuments(DocumentId) ON DELETE CASCADE,
    PVId            INT NULL REFERENCES PaymentVouchers(PVId),
    AdvanceId       INT NULL REFERENCES Advances(AdvanceId),
    GRId            INT NULL REFERENCES dbo.GoodsReceipts(GRId),
    JEId            INT NULL REFERENCES dbo.JournalEntries(JEId),
    AssetId         INT NULL REFERENCES dbo.FixedAssets(AssetId),
    SettlementId    INT NULL REFERENCES dbo.AdvanceSettlements(SettlementId),
    ItemId          INT NULL REFERENCES PurchaseDocumentItems(ItemId),
    AttachmentType  NVARCHAR(30) NULL,        -- Quotation, Receipt, Specification, Other
    FileName        NVARCHAR(260) NOT NULL,
    FilePath        NVARCHAR(500) NOT NULL,
    UploadedById    INT NOT NULL REFERENCES Users(UserId),
    UploadedAt      DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
    CONSTRAINT CK_Attach_Owner CHECK (   -- belongs to exactly one of: PR/PO, payment voucher, advance, goods receipt, journal entry, fixed asset, settlement
        (CASE WHEN DocumentId IS NULL THEN 0 ELSE 1 END
       + CASE WHEN PVId IS NULL THEN 0 ELSE 1 END
       + CASE WHEN AdvanceId IS NULL THEN 0 ELSE 1 END
       + CASE WHEN GRId IS NULL THEN 0 ELSE 1 END
       + CASE WHEN JEId IS NULL THEN 0 ELSE 1 END
       + CASE WHEN AssetId IS NULL THEN 0 ELSE 1 END
       + CASE WHEN SettlementId IS NULL THEN 0 ELSE 1 END) = 1)
);

-- ------------------------------------------------------------
-- Configurable approval thresholds
-- ------------------------------------------------------------
CREATE TABLE ApprovalThresholds (
    ThresholdId         INT IDENTITY(1,1) PRIMARY KEY,
    DocType             CHAR(2) NOT NULL DEFAULT 'PR',
    MinAmount           DECIMAL(18,2) NOT NULL,
    MaxAmount           DECIMAL(18,2) NULL,           -- NULL = no upper limit
    Currency            NCHAR(3) NOT NULL,
    RequiredRole        NVARCHAR(100) NOT NULL,
    MinQuotations       TINYINT NULL,
    SmallPurchaseLimit  DECIMAL(18,2) NULL,           -- max amount for direct purchase on the PR
    CONSTRAINT CK_Threshold_DocType CHECK (DocType IN ('PR','PO'))
);

-- ------------------------------------------------------------
-- Audit log
-- ------------------------------------------------------------
CREATE TABLE AuditLog (
    AuditId         BIGINT IDENTITY(1,1) PRIMARY KEY,
    TableName       NVARCHAR(100) NOT NULL,
    RecordId        INT NOT NULL,
    Action          NVARCHAR(20) NOT NULL,            -- Insert, Update, Delete
    OldValue        NVARCHAR(MAX) NULL,
    NewValue        NVARCHAR(MAX) NULL,
    ChangedById     INT NULL REFERENCES Users(UserId),
    ChangedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME()
);

CREATE INDEX IX_Audit_Record ON AuditLog (TableName, RecordId);
GO

-- ------------------------------------------------------------
-- Stock: drugs and non-medical items. Stock on hand = sum of the movements.
-- A stock issue request is approved through the workflow type 'SI', then handed out by the store keeper.
-- ------------------------------------------------------------
CREATE TABLE dbo.StockItems (
    StockItemId     INT IDENTITY(1,1) PRIMARY KEY,
    ItemCode        NVARCHAR(30)  NOT NULL,
    ItemName        NVARCHAR(200) NOT NULL,
    Category        NVARCHAR(20)  NOT NULL,                 -- Drug or NonMedical
    Unit            NVARCHAR(30)  NOT NULL,                 -- tablet, box, bottle, piece ...
    UnitId          INT NULL CONSTRAINT FK_StockItems_Unit FOREIGN KEY REFERENCES dbo.Units (UnitId),
    ReorderLevel    DECIMAL(18,3) NOT NULL DEFAULT 0,       -- low-stock warning when the total on hand falls to this
    IsActive        BIT NOT NULL DEFAULT 1,
    Notes           NVARCHAR(500) NULL,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT UQ_StockItems_Code UNIQUE (ItemCode),
    CONSTRAINT CK_StockItems_Category CHECK (Category IN (N'Drug', N'NonMedical')),
    CONSTRAINT CK_StockItems_Reorder CHECK (ReorderLevel >= 0)
);
GO

-- Issue requests (taking items from a store)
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

-- Movements: the stock ledger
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
CREATE INDEX IX_StockMov_Balance ON dbo.StockMovements (StockItemId, LocationId, BatchNumber) INCLUDE (Quantity, ExpiryDate);
CREATE INDEX IX_StockMov_Date ON dbo.StockMovements (MovementDate);
CREATE INDEX IX_StockMov_Issue ON dbo.StockMovements (IssueId) WHERE IssueId IS NOT NULL;
GO

-- ------------------------------------------------------------
-- Activity tracking (alter_28): for reporting only, it never changes accounts, budget amounts or documents.
-- ------------------------------------------------------------
-- What kind of follow-up a budget line needs
CREATE TABLE dbo.TrackingTemplates (
    TemplateId      INT IDENTITY(1,1) CONSTRAINT PK_TrackingTemplates PRIMARY KEY,
    TemplateName    NVARCHAR(100) NOT NULL,
    UsesProcurement BIT NOT NULL CONSTRAINT DF_TrackingTemplates_Proc DEFAULT 0,   -- requests and orders
    UsesPayment     BIT NOT NULL CONSTRAINT DF_TrackingTemplates_Pay DEFAULT 0,    -- payment vouchers, advance settlements
    UsesStock       BIT NOT NULL CONSTRAINT DF_TrackingTemplates_Stock DEFAULT 0,  -- stock requests and issues (later step)
    UsesLogistics   BIT NOT NULL CONSTRAINT DF_TrackingTemplates_Log DEFAULT 0,    -- transport, venue, delivery (later step)
    IsActive        BIT NOT NULL CONSTRAINT DF_TrackingTemplates_Active DEFAULT 1,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT UQ_TrackingTemplates_Name UNIQUE (TemplateName),
    CONSTRAINT CK_TrackingTemplates_Name CHECK (LEN(LTRIM(RTRIM(TemplateName))) > 0)
);

-- One optional row per budget line: its template (later steps add the plan and status here)
CREATE TABLE dbo.ActivityTracking (
    BudgetLineId    INT NOT NULL CONSTRAINT PK_ActivityTracking PRIMARY KEY
                    CONSTRAINT FK_ActivityTracking_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
    TemplateId      INT NULL CONSTRAINT FK_ActivityTracking_Template FOREIGN KEY REFERENCES dbo.TrackingTemplates (TemplateId),
    UpdatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityTracking_At DEFAULT SYSDATETIME(),
    UpdatedById     INT NULL CONSTRAINT FK_ActivityTracking_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    RowVersion      ROWVERSION NOT NULL,
    -- alter_29: baseline, status (NULL = the app's proposed status; StatusSetBy 'User' = a user's choice), progress
    BaselineSavedAt  DATETIME2(0) NULL,
    Status           VARCHAR(20) NULL CONSTRAINT CK_ActivityTracking_Status CHECK (Status IN
                     ('NotPlanned','NotYetStarted','DelayedStart','Started','Ongoing','Delayed','OnHold','Postponed',
                      'Completed','PartiallyCompleted','Cancelled')),
    StatusSetBy      VARCHAR(10) NULL CONSTRAINT CK_ActivityTracking_SetBy CHECK (StatusSetBy IN ('System','User')),
    StatusReason     NVARCHAR(500) NULL,
    StatusSetById    INT NULL CONSTRAINT FK_ActivityTracking_StatusUser FOREIGN KEY REFERENCES dbo.Users (UserId),
    StatusSetAt      DATETIME2(0) NULL,
    AchievedQuantity DECIMAL(18,2) NULL,
    ActualStart      DATE NULL,
    ActualEnd        DATE NULL,
    AtRisk           BIT NOT NULL CONSTRAINT DF_ActivityTracking_AtRisk DEFAULT 0,
    -- alter_33: progress typed on the line (a % without a target, the achieved quantity with one), and its review
    ProgressPercent         DECIMAL(5,2) NULL CONSTRAINT CK_ActivityTracking_ProgressPercent CHECK (ProgressPercent IS NULL OR ProgressPercent BETWEEN 0 AND 100),
    EnteredAchievedQuantity DECIMAL(18,2) NULL CONSTRAINT CK_ActivityTracking_EnteredQuantity CHECK (EnteredAchievedQuantity IS NULL OR EnteredAchievedQuantity >= 0),
    ProgressEnteredById     INT NULL CONSTRAINT FK_ActivityTracking_ProgressUser FOREIGN KEY REFERENCES dbo.Users (UserId),
    ProgressEnteredAt       DATETIME2(0) NULL,
    ProgressReviewed        BIT NOT NULL CONSTRAINT DF_ActivityTracking_ProgressReviewed DEFAULT 0,
    ProgressReviewedById    INT NULL CONSTRAINT FK_ActivityTracking_ReviewUser FOREIGN KEY REFERENCES dbo.Users (UserId),
    ProgressReviewedAt      DATETIME2(0) NULL,
    -- alter_34: the target in the tracking tools (NULL = BudgetLines.UnitQuantity, which tracking never changes)
    TrackingTarget          DECIMAL(18,2) NULL CONSTRAINT CK_ActivityTracking_TrackingTarget CHECK (TrackingTarget IS NULL OR TrackingTarget > 0),
    CONSTRAINT CK_ActivityTracking_Actual CHECK (ActualEnd IS NULL OR ActualStart IS NULL OR ActualEnd >= ActualStart)
);
CREATE INDEX IX_ActivityTracking_Template ON dbo.ActivityTracking (TemplateId);

-- The employees who follow a project, their role and their supervisor
CREATE TABLE dbo.ProjectTeamMembers (
    TeamMemberId     INT IDENTITY(1,1) CONSTRAINT PK_ProjectTeamMembers PRIMARY KEY,
    ProjectId        INT NOT NULL CONSTRAINT FK_ProjectTeamMembers_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
    UserId           INT NOT NULL CONSTRAINT FK_ProjectTeamMembers_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    TeamRole         NVARCHAR(100) NULL,
    SupervisorUserId INT NULL CONSTRAINT FK_ProjectTeamMembers_Supervisor FOREIGN KEY REFERENCES dbo.Users (UserId),
    StartDate        DATE NOT NULL CONSTRAINT DF_ProjectTeamMembers_Start DEFAULT CAST(SYSDATETIME() AS DATE),
    EndDate          DATE NULL,
    IsActive         BIT NOT NULL CONSTRAINT DF_ProjectTeamMembers_Active DEFAULT 1,
    RowVersion       ROWVERSION NOT NULL,
    CONSTRAINT UQ_ProjectTeamMembers UNIQUE (ProjectId, UserId),
    CONSTRAINT CK_ProjectTeamMembers_Supervisor CHECK (SupervisorUserId IS NULL OR SupervisorUserId <> UserId),
    CONSTRAINT CK_ProjectTeamMembers_Dates CHECK (EndDate IS NULL OR EndDate >= StartDate)
);
CREATE INDEX IX_ProjectTeamMembers_User ON dbo.ProjectTeamMembers (UserId);

-- Who follows which budget line, or which budget group (the group path, '' below its level)
CREATE TABLE dbo.ActivityFollowers (
    FollowerId      INT IDENTITY(1,1) CONSTRAINT PK_ActivityFollowers PRIMARY KEY,
    ProjectId       INT NOT NULL CONSTRAINT FK_ActivityFollowers_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
    UserId          INT NOT NULL CONSTRAINT FK_ActivityFollowers_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    BudgetLineId    INT NULL CONSTRAINT FK_ActivityFollowers_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
    BudgetGroup     NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityFollowers_G1 DEFAULT N'',
    BudgetGroup2    NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityFollowers_G2 DEFAULT N'',
    BudgetGroup3    NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityFollowers_G3 DEFAULT N'',
    CreatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityFollowers_At DEFAULT SYSDATETIME(),
    CONSTRAINT CK_ActivityFollowers_Target CHECK (
        (BudgetLineId IS NOT NULL AND BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')
     OR (BudgetLineId IS NULL AND (BudgetGroup <> N'' OR BudgetGroup2 <> N'' OR BudgetGroup3 <> N''))),
    CONSTRAINT UQ_ActivityFollowers UNIQUE (ProjectId, UserId, BudgetLineId, BudgetGroup, BudgetGroup2, BudgetGroup3)
);
CREATE INDEX IX_ActivityFollowers_User ON dbo.ActivityFollowers (UserId);
CREATE INDEX IX_ActivityFollowers_Line ON dbo.ActivityFollowers (BudgetLineId) WHERE BudgetLineId IS NOT NULL;

-- alter_29: the weekly plan of a budget line (WeekStart = the Sunday; 1900-01-07 was a Sunday). IsBaseline = 1: the saved baseline.
CREATE TABLE dbo.ActivityWeeks (
    WeekId          INT IDENTITY(1,1) CONSTRAINT PK_ActivityWeeks PRIMARY KEY,
    BudgetLineId    INT NOT NULL CONSTRAINT FK_ActivityWeeks_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
    WeekStart       DATE NOT NULL,
    PlannedQuantity DECIMAL(18,2) NULL,
    LocationId      INT NULL CONSTRAINT FK_ActivityWeeks_Location FOREIGN KEY REFERENCES dbo.Locations (LocationId),
    Note            NVARCHAR(300) NULL,
    IsBaseline      BIT NOT NULL CONSTRAINT DF_ActivityWeeks_Baseline DEFAULT 0,
    CreatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityWeeks_At DEFAULT SYSDATETIME(),
    CONSTRAINT UQ_ActivityWeeks UNIQUE (BudgetLineId, WeekStart, IsBaseline),
    CONSTRAINT CK_ActivityWeeks_Sunday CHECK (DATEDIFF(DAY, '19000107', WeekStart) % 7 = 0),
    CONSTRAINT CK_ActivityWeeks_Qty CHECK (PlannedQuantity IS NULL OR PlannedQuantity >= 0)
);

-- alter_29: weekly or monthly progress reports of the team members, reviewed by their supervisor
CREATE TABLE dbo.ActivityReports (
    ReportId        INT IDENTITY(1,1) CONSTRAINT PK_ActivityReports PRIMARY KEY,
    ProjectId       INT NOT NULL CONSTRAINT FK_ActivityReports_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
    PeriodKind      VARCHAR(10) NOT NULL CONSTRAINT CK_ActivityReports_Kind CHECK (PeriodKind IN ('Week','Month')),
    PeriodStart     DATE NOT NULL,
    PeriodEnd       DATE NOT NULL,
    WrittenById     INT NOT NULL CONSTRAINT FK_ActivityReports_Writer FOREIGN KEY REFERENCES dbo.Users (UserId),
    Status          VARCHAR(10) NOT NULL CONSTRAINT DF_ActivityReports_Status DEFAULT 'Draft'
                    CONSTRAINT CK_ActivityReports_Status CHECK (Status IN ('Draft','Submitted','Reviewed','Returned')),
    SubmittedAt     DATETIME2(0) NULL,
    ReviewedById    INT NULL CONSTRAINT FK_ActivityReports_Reviewer FOREIGN KEY REFERENCES dbo.Users (UserId),
    ReviewedAt      DATETIME2(0) NULL,
    ReviewComment   NVARCHAR(1000) NULL,
    Narrative       NVARCHAR(4000) NULL,
    CreatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityReports_At DEFAULT SYSDATETIME(),
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT UQ_ActivityReports UNIQUE (ProjectId, WrittenById, PeriodStart, PeriodEnd),
    CONSTRAINT CK_ActivityReports_Period CHECK (PeriodEnd >= PeriodStart)
);
CREATE INDEX IX_ActivityReports_Writer ON dbo.ActivityReports (WrittenById);

CREATE TABLE dbo.ActivityReportLines (
    ReportLineId     INT IDENTITY(1,1) CONSTRAINT PK_ActivityReportLines PRIMARY KEY,
    ReportId         INT NOT NULL CONSTRAINT FK_ActivityReportLines_Report FOREIGN KEY REFERENCES dbo.ActivityReports (ReportId) ON DELETE CASCADE,
    BudgetLineId     INT NOT NULL CONSTRAINT FK_ActivityReportLines_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
    AchievedQuantity DECIMAL(18,2) NULL,
    Narrative        NVARCHAR(2000) NULL,
    StatusAtTime     VARCHAR(20) NULL,
    CONSTRAINT UQ_ActivityReportLines UNIQUE (ReportId, BudgetLineId),
    CONSTRAINT CK_ActivityReportLines_Qty CHECK (AchievedQuantity IS NULL OR AchievedQuantity >= 0)
);
CREATE INDEX IX_ActivityReportLines_Line ON dbo.ActivityReportLines (BudgetLineId);

-- alter_29: notes on a budget line or a budget group (the group path, '' below its level)
CREATE TABLE dbo.ActivityNotes (
    NoteId          INT IDENTITY(1,1) CONSTRAINT PK_ActivityNotes PRIMARY KEY,
    ProjectId       INT NOT NULL CONSTRAINT FK_ActivityNotes_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
    BudgetLineId    INT NULL CONSTRAINT FK_ActivityNotes_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
    BudgetGroup     NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityNotes_G1 DEFAULT N'',
    BudgetGroup2    NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityNotes_G2 DEFAULT N'',
    BudgetGroup3    NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityNotes_G3 DEFAULT N'',
    Body            NVARCHAR(2000) NOT NULL,
    WrittenById     INT NOT NULL CONSTRAINT FK_ActivityNotes_Writer FOREIGN KEY REFERENCES dbo.Users (UserId),
    WrittenAt       DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityNotes_At DEFAULT SYSDATETIME(),
    EditedAt        DATETIME2(0) NULL,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT CK_ActivityNotes_Body CHECK (LEN(LTRIM(RTRIM(Body))) > 0),
    CONSTRAINT CK_ActivityNotes_Target CHECK (
        (BudgetLineId IS NOT NULL AND BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')
     OR (BudgetLineId IS NULL AND (BudgetGroup <> N'' OR BudgetGroup2 <> N'' OR BudgetGroup3 <> N'')))
);
CREATE INDEX IX_ActivityNotes_Project ON dbo.ActivityNotes (ProjectId, BudgetLineId);
GO

-- alter_30: issues, risks and action points on a budget line, a budget group (the group path) or the whole project.
-- The person who raises one gives it to their supervisor (CurrentHolderId), who accepts it and names an owner and a due date;
-- past the due date it is escalated up the project team (EscalationLevel). Notices about issues use WorkflowNotices (DocType 'IS').
CREATE TABLE dbo.ActivityIssues (
    IssueId          INT IDENTITY(1,1) CONSTRAINT PK_ActivityIssues PRIMARY KEY,
    IssueNumber      NVARCHAR(20) NOT NULL CONSTRAINT UQ_ActivityIssues_Number UNIQUE,
    ProjectId        INT NOT NULL CONSTRAINT FK_ActivityIssues_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
    BudgetLineId     INT NULL CONSTRAINT FK_ActivityIssues_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
    BudgetGroup      NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityIssues_G1 DEFAULT N'',
    BudgetGroup2     NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityIssues_G2 DEFAULT N'',
    BudgetGroup3     NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityIssues_G3 DEFAULT N'',
    IssueType        VARCHAR(12) NOT NULL CONSTRAINT CK_ActivityIssues_Type CHECK (IssueType IN ('Issue','Risk','ActionPoint')),
    Category         VARCHAR(20) NOT NULL CONSTRAINT CK_ActivityIssues_Category CHECK (Category IN
                     ('ProcurementDelay','FinanceCash','AccessSecurity','PartnerCoordination','SuppliesStock','StaffingHR',
                      'DonorApproval','Community','Other')),
    Severity         VARCHAR(10) NOT NULL CONSTRAINT CK_ActivityIssues_Severity CHECK (Severity IN ('Low','Medium','High','Critical')),
    Likelihood       VARCHAR(10) NULL CONSTRAINT CK_ActivityIssues_Likelihood CHECK (Likelihood IN ('Low','Medium','High')),
    Title            NVARCHAR(200) NOT NULL,
    Description      NVARCHAR(4000) NULL,
    RaisedById       INT NOT NULL CONSTRAINT FK_ActivityIssues_RaisedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
    RaisedAt         DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityIssues_RaisedAt DEFAULT SYSDATETIME(),
    OwnerUserId      INT NULL CONSTRAINT FK_ActivityIssues_Owner FOREIGN KEY REFERENCES dbo.Users (UserId),
    CurrentHolderId  INT NULL CONSTRAINT FK_ActivityIssues_Holder FOREIGN KEY REFERENCES dbo.Users (UserId),
    DueDate          DATE NULL,
    Status           VARCHAR(12) NOT NULL CONSTRAINT DF_ActivityIssues_Status DEFAULT 'Open'
                     CONSTRAINT CK_ActivityIssues_Status CHECK (Status IN
                     ('Open','Accepted','InProgress','Waiting','Escalated','WithPM','Resolved','Closed','Reopened','WontFix')),
    EscalationLevel  INT NOT NULL CONSTRAINT DF_ActivityIssues_Level DEFAULT 0 CONSTRAINT CK_ActivityIssues_Level CHECK (EscalationLevel >= 0),
    Resolution       NVARCHAR(2000) NULL,
    ResolvedAt       DATETIME2(0) NULL,
    ResolvedById     INT NULL CONSTRAINT FK_ActivityIssues_ResolvedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
    ClosedAt         DATETIME2(0) NULL,
    ClosedById       INT NULL CONSTRAINT FK_ActivityIssues_ClosedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
    RowVersion       ROWVERSION NOT NULL,
    CONSTRAINT CK_ActivityIssues_Title CHECK (LEN(LTRIM(RTRIM(Title))) > 0),
    CONSTRAINT CK_ActivityIssues_Target CHECK (BudgetLineId IS NULL OR (BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')),
    CONSTRAINT CK_ActivityIssues_RiskOnly CHECK (Likelihood IS NULL OR IssueType = 'Risk')
);
CREATE INDEX IX_ActivityIssues_Project ON dbo.ActivityIssues (ProjectId, Status);
CREATE INDEX IX_ActivityIssues_Line ON dbo.ActivityIssues (BudgetLineId) WHERE BudgetLineId IS NOT NULL;
CREATE INDEX IX_ActivityIssues_Holder ON dbo.ActivityIssues (CurrentHolderId, Status);
CREATE INDEX IX_ActivityIssues_Owner ON dbo.ActivityIssues (OwnerUserId, Status);

-- alter_30: comments of an issue; a comment can change the status at the same time. CreatedById NULL = written by the app.
CREATE TABLE dbo.ActivityIssueComments (
    CommentId        INT IDENTITY(1,1) CONSTRAINT PK_ActivityIssueComments PRIMARY KEY,
    IssueId          INT NOT NULL CONSTRAINT FK_ActivityIssueComments_Issue FOREIGN KEY REFERENCES dbo.ActivityIssues (IssueId) ON DELETE CASCADE,
    Body             NVARCHAR(4000) NOT NULL,
    CreatedById      INT NULL CONSTRAINT FK_ActivityIssueComments_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    CreatedAt        DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityIssueComments_At DEFAULT SYSDATETIME(),
    StatusChangedTo  VARCHAR(12) NULL CONSTRAINT CK_ActivityIssueComments_Status CHECK (StatusChangedTo IN
                     ('Open','Accepted','InProgress','Waiting','Escalated','WithPM','Resolved','Closed','Reopened','WontFix')),
    CONSTRAINT CK_ActivityIssueComments_Body CHECK (LEN(LTRIM(RTRIM(Body))) > 0)
);
CREATE INDEX IX_ActivityIssueComments_Issue ON dbo.ActivityIssueComments (IssueId, CreatedAt);

-- alter_30: the people a comment asks to look
CREATE TABLE dbo.ActivityIssueMentions (
    CommentId  INT NOT NULL CONSTRAINT FK_ActivityIssueMentions_Comment FOREIGN KEY REFERENCES dbo.ActivityIssueComments (CommentId) ON DELETE CASCADE,
    UserId     INT NOT NULL CONSTRAINT FK_ActivityIssueMentions_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    CONSTRAINT PK_ActivityIssueMentions PRIMARY KEY (CommentId, UserId)
);
CREATE INDEX IX_ActivityIssueMentions_User ON dbo.ActivityIssueMentions (UserId);

-- alter_30: files of an issue (Attachments allows only its own owners: see CK_Attach_Owner)
CREATE TABLE dbo.IssueAttachments (
    AttachmentId  INT IDENTITY(1,1) CONSTRAINT PK_IssueAttachments PRIMARY KEY,
    IssueId       INT NOT NULL CONSTRAINT FK_IssueAttachments_Issue FOREIGN KEY REFERENCES dbo.ActivityIssues (IssueId) ON DELETE CASCADE,
    FileName      NVARCHAR(260) NOT NULL,
    FilePath      NVARCHAR(500) NOT NULL,
    UploadedById  INT NOT NULL CONSTRAINT FK_IssueAttachments_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    UploadedAt    DATETIME2(0) NOT NULL CONSTRAINT DF_IssueAttachments_At DEFAULT SYSDATETIME(),
    -- alter_33: voice notes (at most two minutes); a voice note may belong to a comment (no cascade: the issue already deletes both)
    Kind          VARCHAR(5) NOT NULL CONSTRAINT DF_IssueAttachments_Kind DEFAULT 'File' CONSTRAINT CK_IssueAttachments_Kind CHECK (Kind IN ('File', 'Voice')),
    MimeType      VARCHAR(60) NULL,
    DurationSeconds SMALLINT NULL CONSTRAINT CK_IssueAttachments_Duration CHECK (DurationSeconds IS NULL OR DurationSeconds BETWEEN 1 AND 125),
    SizeBytes     INT NULL,
    CommentId     INT NULL CONSTRAINT FK_IssueAttachments_Comment FOREIGN KEY REFERENCES dbo.ActivityIssueComments (CommentId),
    CONSTRAINT CK_IssueAttachments_Voice CHECK (Kind = 'File' OR (MimeType IN ('audio/webm', 'audio/ogg', 'audio/mp4') AND DurationSeconds IS NOT NULL))
);
CREATE INDEX IX_IssueAttachments_Issue ON dbo.IssueAttachments (IssueId);
CREATE INDEX IX_IssueAttachments_Comment ON dbo.IssueAttachments (CommentId) WHERE CommentId IS NOT NULL;

-- alter_33: who listened to a voice note (past half of it), once per person and note
CREATE TABLE dbo.IssueVoiceListens (
    ListenId      INT IDENTITY(1,1) CONSTRAINT PK_IssueVoiceListens PRIMARY KEY,
    AttachmentId  INT NOT NULL CONSTRAINT FK_IssueVoiceListens_Attachment FOREIGN KEY REFERENCES dbo.IssueAttachments (AttachmentId) ON DELETE CASCADE,
    UserId        INT NOT NULL CONSTRAINT FK_IssueVoiceListens_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    ListenedAt    DATETIME2(0) NOT NULL CONSTRAINT DF_IssueVoiceListens_At DEFAULT SYSDATETIME(),
    CONSTRAINT UQ_IssueVoiceListens UNIQUE (AttachmentId, UserId)
);

-- alter_39: issue escalation on/off for the whole company (one row). Off: no Escalate, an overdue issue stays with its holder (daily
-- reminder) and a project manager can give it to someone else. On: escalation by hand and automatic escalation of overdue issues.
CREATE TABLE dbo.ActivityIssueSettings (
    SettingId    TINYINT NOT NULL CONSTRAINT PK_ActivityIssueSettings PRIMARY KEY
                 CONSTRAINT CK_ActivityIssueSettings_One CHECK (SettingId = 1),
    EscalationOn BIT NOT NULL CONSTRAINT DF_ActivityIssueSettings_Escalation DEFAULT 0,
    UpdatedById  INT NULL CONSTRAINT FK_ActivityIssueSettings_UpdatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
    UpdatedAt    DATETIME2(0) NULL
);
INSERT INTO dbo.ActivityIssueSettings (SettingId, EscalationOn) VALUES (1, 0);

-- alter_40: requests to main office. A project manager of the project (or the administrator) writes a NEW request; nothing is copied
-- from the issue it may come from (SourceIssueId, shown only to the project managers and the administrator).
CREATE TABLE dbo.MainOfficeRequests (
    RequestId     INT IDENTITY(1,1) CONSTRAINT PK_MainOfficeRequests PRIMARY KEY,
    RequestNumber NVARCHAR(20) NOT NULL CONSTRAINT UQ_MainOfficeRequests_Number UNIQUE,
    ProjectId     INT NOT NULL CONSTRAINT FK_MainOfficeRequests_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId),
    SourceIssueId INT NULL CONSTRAINT FK_MainOfficeRequests_SourceIssue FOREIGN KEY REFERENCES dbo.ActivityIssues (IssueId),
    Title         NVARCHAR(200) NOT NULL CONSTRAINT CK_MainOfficeRequests_Title CHECK (LEN(LTRIM(RTRIM(Title))) > 0),
    Problem       NVARCHAR(4000) NOT NULL CONSTRAINT CK_MainOfficeRequests_Problem CHECK (LEN(LTRIM(RTRIM(Problem))) > 0),
    Needed        NVARCHAR(4000) NOT NULL CONSTRAINT CK_MainOfficeRequests_Needed CHECK (LEN(LTRIM(RTRIM(Needed))) > 0),
    Priority      VARCHAR(10) NOT NULL CONSTRAINT DF_MainOfficeRequests_Priority DEFAULT 'Normal'
                  CONSTRAINT CK_MainOfficeRequests_Priority CHECK (Priority IN ('Normal','Urgent')),
    NeededBy      DATE NULL,
    Status        VARCHAR(10) NOT NULL CONSTRAINT DF_MainOfficeRequests_Status DEFAULT 'Open'
                  CONSTRAINT CK_MainOfficeRequests_Status CHECK (Status IN ('Open','Answered','Closed','Reopened')),
    SentById      INT NOT NULL CONSTRAINT FK_MainOfficeRequests_SentBy FOREIGN KEY REFERENCES dbo.Users (UserId),
    SentByAdmin   BIT NOT NULL CONSTRAINT DF_MainOfficeRequests_SentByAdmin DEFAULT 0,
    SentAt        DATETIME2(0) NOT NULL CONSTRAINT DF_MainOfficeRequests_SentAt DEFAULT SYSDATETIME(),
    RecipientId   INT NOT NULL CONSTRAINT FK_MainOfficeRequests_Recipient FOREIGN KEY REFERENCES dbo.Users (UserId),
    AnsweredAt    DATETIME2(0) NULL,
    ClosedAt      DATETIME2(0) NULL,
    ClosedById    INT NULL CONSTRAINT FK_MainOfficeRequests_ClosedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
    RowVersion    ROWVERSION NOT NULL
);
CREATE INDEX IX_MainOfficeRequests_Recipient ON dbo.MainOfficeRequests (RecipientId, Status);
CREATE INDEX IX_MainOfficeRequests_Project ON dbo.MainOfficeRequests (ProjectId, Status);
CREATE INDEX IX_MainOfficeRequests_SourceIssue ON dbo.MainOfficeRequests (SourceIssueId) WHERE SourceIssueId IS NOT NULL;

CREATE TABLE dbo.MainOfficeRequestMessages (
    MessageId  INT IDENTITY(1,1) CONSTRAINT PK_MainOfficeRequestMessages PRIMARY KEY,
    RequestId  INT NOT NULL CONSTRAINT FK_MainOfficeRequestMessages_Request FOREIGN KEY REFERENCES dbo.MainOfficeRequests (RequestId) ON DELETE CASCADE,
    UserId     INT NOT NULL CONSTRAINT FK_MainOfficeRequestMessages_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    Kind       VARCHAR(10) NOT NULL CONSTRAINT CK_MainOfficeRequestMessages_Kind CHECK (Kind IN ('Reply','Answer','Reassign','Close','Reopen')),
    Body       NVARCHAR(4000) NOT NULL CONSTRAINT CK_MainOfficeRequestMessages_Body CHECK (LEN(LTRIM(RTRIM(Body))) > 0),
    ToUserId   INT NULL CONSTRAINT FK_MainOfficeRequestMessages_ToUser FOREIGN KEY REFERENCES dbo.Users (UserId),
    -- Reassign: the receiver before (who keeps no access to the issue the request came from)
    FromUserId INT NULL CONSTRAINT FK_MainOfficeRequestMessages_FromUser FOREIGN KEY REFERENCES dbo.Users (UserId),
    CreatedAt  DATETIME2(0) NOT NULL CONSTRAINT DF_MainOfficeRequestMessages_At DEFAULT SYSDATETIME()
);
CREATE INDEX IX_MainOfficeRequestMessages_Request ON dbo.MainOfficeRequestMessages (RequestId, CreatedAt);

CREATE TABLE dbo.MainOfficeRequestFiles (
    FileId          INT IDENTITY(1,1) CONSTRAINT PK_MainOfficeRequestFiles PRIMARY KEY,
    RequestId       INT NOT NULL CONSTRAINT FK_MainOfficeRequestFiles_Request FOREIGN KEY REFERENCES dbo.MainOfficeRequests (RequestId) ON DELETE CASCADE,
    MessageId       INT NULL CONSTRAINT FK_MainOfficeRequestFiles_Message FOREIGN KEY REFERENCES dbo.MainOfficeRequestMessages (MessageId),
    Kind            VARCHAR(5) NOT NULL CONSTRAINT DF_MainOfficeRequestFiles_Kind DEFAULT 'File'
                    CONSTRAINT CK_MainOfficeRequestFiles_Kind CHECK (Kind IN ('File','Voice')),
    FileName        NVARCHAR(260) NOT NULL,
    FilePath        NVARCHAR(500) NOT NULL,
    MimeType        VARCHAR(100) NULL,
    DurationSeconds SMALLINT NULL,
    SizeBytes       INT NULL,
    UploadedById    INT NOT NULL CONSTRAINT FK_MainOfficeRequestFiles_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    UploadedAt      DATETIME2(0) NOT NULL CONSTRAINT DF_MainOfficeRequestFiles_At DEFAULT SYSDATETIME()
);
CREATE INDEX IX_MainOfficeRequestFiles_Request ON dbo.MainOfficeRequestFiles (RequestId);

-- alter_31: a month of a project frozen for the donor report (the DIP). Freezing a month again (with a reason) keeps the old copy as an
-- older version (IsCurrent = 0); only one version of a month is current.
CREATE TABLE dbo.ActivitySnapshots (
    SnapshotId   INT IDENTITY(1,1) CONSTRAINT PK_ActivitySnapshots PRIMARY KEY,
    ProjectId    INT NOT NULL CONSTRAINT FK_ActivitySnapshots_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
    [Month]      DATE NOT NULL CONSTRAINT CK_ActivitySnapshots_Month CHECK (DAY([Month]) = 1),
    Version      INT NOT NULL CONSTRAINT DF_ActivitySnapshots_Version DEFAULT 1 CONSTRAINT CK_ActivitySnapshots_Version CHECK (Version >= 1),
    IsCurrent    BIT NOT NULL CONSTRAINT DF_ActivitySnapshots_IsCurrent DEFAULT 1,
    FrozenById   INT NOT NULL CONSTRAINT FK_ActivitySnapshots_FrozenBy FOREIGN KEY REFERENCES dbo.Users (UserId),
    FrozenAt     DATETIME2(0) NOT NULL CONSTRAINT DF_ActivitySnapshots_FrozenAt DEFAULT SYSDATETIME(),
    Note         NVARCHAR(1000) NULL,
    Reason       NVARCHAR(500) NULL,
    CONSTRAINT UQ_ActivitySnapshots_Version UNIQUE (ProjectId, [Month], Version),
    CONSTRAINT CK_ActivitySnapshots_Reason CHECK (Version = 1 OR (Reason IS NOT NULL AND LEN(LTRIM(RTRIM(Reason))) > 0))
);
CREATE UNIQUE INDEX UX_ActivitySnapshots_Current ON dbo.ActivitySnapshots (ProjectId, [Month]) WHERE IsCurrent = 1;

-- alter_31: the copy of every budget line and group row at the time of freezing (BudgetLineId has no relation on purpose)
CREATE TABLE dbo.ActivitySnapshotLines (
    SnapshotLineId  INT IDENTITY(1,1) CONSTRAINT PK_ActivitySnapshotLines PRIMARY KEY,
    SnapshotId      INT NOT NULL CONSTRAINT FK_ActivitySnapshotLines_Snapshot FOREIGN KEY REFERENCES dbo.ActivitySnapshots (SnapshotId) ON DELETE CASCADE,
    SortOrder       INT NOT NULL,
    RowLevel        TINYINT NOT NULL CONSTRAINT CK_ActivitySnapshotLines_Level CHECK (RowLevel BETWEEN 0 AND 3),
    Depth           TINYINT NOT NULL CONSTRAINT DF_ActivitySnapshotLines_Depth DEFAULT 0,
    BudgetLineId    INT NULL,
    Code            NVARCHAR(50) NOT NULL CONSTRAINT DF_ActivitySnapshotLines_Code DEFAULT N'',
    Title           NVARCHAR(300) NOT NULL CONSTRAINT DF_ActivitySnapshotLines_Title DEFAULT N'',
    SubActivity     NVARCHAR(300) NOT NULL CONSTRAINT DF_ActivitySnapshotLines_Sub DEFAULT N'',
    Currency        NVARCHAR(10) NOT NULL CONSTRAINT DF_ActivitySnapshotLines_Currency DEFAULT N'',
    Target          DECIMAL(18,3) NULL,
    Unit            NVARCHAR(30) NULL,
    Achieved        DECIMAL(18,3) NULL,
    Approved        DECIMAL(18,2) NULL,
    Committed       DECIMAL(18,2) NULL,
    Spent           DECIMAL(18,2) NULL,
    Stage           VARCHAR(20) NULL,
    PrNumber        NVARCHAR(30) NULL,
    PrDate          DATE NULL,
    PrAmount        DECIMAL(18,2) NULL,
    PrStatus        NVARCHAR(60) NULL,
    PrMore          INT NOT NULL CONSTRAINT DF_ActivitySnapshotLines_PrMore DEFAULT 0,
    PoNumber        NVARCHAR(30) NULL,
    PoDate          DATE NULL,
    PoAmount        DECIMAL(18,2) NULL,
    PoStatus        NVARCHAR(60) NULL,
    PoMore          INT NOT NULL CONSTRAINT DF_ActivitySnapshotLines_PoMore DEFAULT 0,
    Status          VARCHAR(20) NOT NULL,
    StatusReason    NVARCHAR(500) NULL,
    AtRisk          BIT NOT NULL CONSTRAINT DF_ActivitySnapshotLines_AtRisk DEFAULT 0,
    Followers       NVARCHAR(1000) NULL,
    Narratives      NVARCHAR(MAX) NULL,
    OpenIssues      INT NOT NULL CONSTRAINT DF_ActivitySnapshotLines_Issues DEFAULT 0,
    IssueTitles     NVARCHAR(2000) NULL,
    PlannedWeeks    VARCHAR(200) NULL,
    DoneWeeks       VARCHAR(200) NULL,
    OutOfPlan       NVARCHAR(500) NULL,
    IndicatorProgress NVARCHAR(1000) NULL   -- alter_32: linked indicators, latest actual against the target
);
CREATE INDEX IX_ActivitySnapshotLines_Snapshot ON dbo.ActivitySnapshotLines (SnapshotId, SortOrder);

-- alter_31: per project, weekly or monthly reports and whether reminders are sent (no row = weekly, reminders on)
CREATE TABLE dbo.ActivityProjectSettings (
    ProjectId     INT NOT NULL CONSTRAINT PK_ActivityProjectSettings PRIMARY KEY
                  CONSTRAINT FK_ActivityProjectSettings_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
    ReportPeriod  VARCHAR(5) NOT NULL CONSTRAINT DF_ActivityProjectSettings_Period DEFAULT 'Week'
                  CONSTRAINT CK_ActivityProjectSettings_Period CHECK (ReportPeriod IN ('Week','Month')),
    RemindersOn   BIT NOT NULL CONSTRAINT DF_ActivityProjectSettings_Reminders DEFAULT 1,
    UpdatedById   INT NULL CONSTRAINT FK_ActivityProjectSettings_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    UpdatedAt     DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityProjectSettings_At DEFAULT SYSDATETIME()
);
GO

-- ------------------------------------------------------------
-- Inbox view: documents waiting for each employee
-- Use:  SELECT * FROM vInbox WHERE AssignedToId = @UserId ORDER BY Priority DESC, AssignedAt;
-- ------------------------------------------------------------
CREATE VIEW vInbox AS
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

-- ------------------------------------------------------------
-- Report: paid advances (one row per advance whose payment voucher is Paid or Closed)
-- With the state of its settlement: money paid out that has not been accounted for yet. Paying an advance never touches the budget.
-- ------------------------------------------------------------
CREATE VIEW vPaidAdvances AS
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

-- Totals per employee and currency
CREATE VIEW dbo.vPaidAdvancesByEmployee AS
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

-- ------------------------------------------------------------
-- Accounting and goods-receipt views
-- ------------------------------------------------------------
-- Totals of each journal entry; Difference must be zero before an entry can be posted
CREATE VIEW dbo.vJournalBalance AS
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
CREATE VIEW dbo.vLedger AS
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
CREATE VIEW dbo.vTrialBalance AS
SELECT  AccountId, AccountCode, AccountName, AccountType,
        SUM(DebitBase)                AS TotalDebit,
        SUM(CreditBase)               AS TotalCredit,
        SUM(DebitBase) - SUM(CreditBase) AS Balance
FROM    dbo.vLedger
GROUP BY AccountId, AccountCode, AccountName, AccountType;
GO

-- Budget line: spent according to the budget vs. posted in the ledger (line currency).
-- NotYetPosted is paid money that has no posted journal entry yet.
CREATE VIEW dbo.vBudgetReconciliation AS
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

-- Ordered / received / paid per item (PO items and direct-purchase PR items).
-- Quantities are total units: quantity x frequency. A direct purchase counts what was bought.
CREATE VIEW dbo.vPurchaseOrderReceipts AS
SELECT  d.DocumentId, d.DocNumber, d.PayableType, d.Status AS DocStatus,
        i.ItemId, i.LineNumber, i.ItemDescription, i.Unit,
        o.Units                                      AS OrderedQuantity,
        ISNULL(r.Accepted, 0)                        AS ReceivedQuantity,
        ISNULL(r.Rejected, 0)                        AS RejectedQuantity,
        o.Units - ISNULL(r.Accepted, 0)              AS OutstandingQuantity,   -- negative: more received than ordered
        CAST(ROUND(
             CASE WHEN i.ActualQuantity IS NOT NULL THEN i.ActualQuantity * ISNULL(i.ActualFrequency, 1)
                  ELSE i.Quantity * i.Frequency END
             * COALESCE(i.ActualUnitPrice, i.AgreedUnitPrice, i.EstimatedUnitPrice), 2) AS DECIMAL(18,2)) AS ItemValue,
        ISNULL(pd.PaidAmount, 0)                     AS PaidAmount
FROM    dbo.PurchaseDocumentItems i
JOIN    dbo.PurchaseDocuments d ON d.DocumentId = i.DocumentId AND d.PayableType IN ('PO','DP')
CROSS APPLY (
        SELECT CAST(CASE WHEN d.PayableType = 'DP' AND d.Status IN ('Purchased','Closed')
                         THEN ISNULL(i.ActualQuantity, 0) * ISNULL(i.ActualFrequency, 1)
                         ELSE i.Quantity * i.Frequency END AS DECIMAL(18,3)) AS Units) o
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

-- Asset register report. Depreciation is an ESTIMATE for information only (straight line by month
-- from the purchase date to today, or to the disposal date); it does not create journal entries.
CREATE VIEW dbo.vFixedAssets AS
SELECT  a.AssetId, a.AssetTag, a.AssetName,
        a.CategoryId, c.CategoryName,
        a.SerialNumber, a.Brand, a.PurchaseDate,
        a.Currency, a.ExchangeRate, a.Cost, a.CostBase, a.SalvageValue, a.UsefulLifeMonths,
        m.Months                                                  AS MonthsInService,
        d.Accum                                                   AS AccumDepreciation,
        CAST(a.Cost - d.Accum AS DECIMAL(18,2))                   AS NetBookValue,
        CAST(ROUND((a.Cost - d.Accum) * a.ExchangeRate, 2) AS DECIMAL(18,2)) AS NetBookValueBase,
        a.ProjectId, p.ProjectCode,
        a.LocationId, l.LocationName,
        a.CustodianId, u.FullName                                 AS CustodianName,
        s.SupplierName,
        a.OwnershipType, a.Condition, a.Status, a.DisposalDate,
        (SELECT COUNT(*) FROM dbo.Attachments t WHERE t.AssetId = a.AssetId) AS PhotoCount
FROM    dbo.FixedAssets a
JOIN    dbo.AssetCategories c ON c.CategoryId = a.CategoryId
LEFT JOIN dbo.Projects  p ON p.ProjectId  = a.ProjectId
LEFT JOIN dbo.Locations l ON l.LocationId = a.LocationId
LEFT JOIN dbo.Users     u ON u.UserId     = a.CustodianId
LEFT JOIN dbo.Suppliers s ON s.SupplierId = a.SupplierId
CROSS APPLY (SELECT CASE
                 WHEN a.UsefulLifeMonths IS NULL THEN 0
                 WHEN DATEDIFF(MONTH, a.PurchaseDate, ISNULL(a.DisposalDate, CAST(SYSDATETIME() AS DATE))) < 0 THEN 0
                 WHEN DATEDIFF(MONTH, a.PurchaseDate, ISNULL(a.DisposalDate, CAST(SYSDATETIME() AS DATE))) > a.UsefulLifeMonths THEN a.UsefulLifeMonths
                 ELSE DATEDIFF(MONTH, a.PurchaseDate, ISNULL(a.DisposalDate, CAST(SYSDATETIME() AS DATE)))
             END AS Months) m
CROSS APPLY (SELECT CAST(CASE WHEN a.UsefulLifeMonths IS NULL THEN 0
                              ELSE ROUND((a.Cost - a.SalvageValue) * m.Months / a.UsefulLifeMonths, 2) END AS DECIMAL(18,2)) AS Accum) d;
GO

-- Activity tracking (alter_28): procurement and payment stage per budget line
-- Stages in order: None, PrDraft (Draft/Returned), PrInApproval (Submitted), PrApproved, PoIssued (also a direct purchase
-- recorded), PartlyDelivered, Delivered (confirmed receipts), PaymentInProcess (voucher Draft/InApproval/Approved,
-- settlement not closed), Paid (voucher paid, direct purchase closed, PO paid, settlement closed).
-- Rejected and cancelled documents are left out. A PO in draft counts as a PO but does not move the stage past PrApproved.
-- Committed and spent come from BudgetLines, not from this view.
CREATE VIEW dbo.vActivityProcurement AS
SELECT  bl.BudgetLineId,
        ISNULL(pr.PrCount, 0)                       AS PrCount,
        ISNULL(po.PoCount, 0)                       AS PoCount,
        ISNULL(grc.GrCount, 0)                      AS GrCount,
        ISNULL(pv.PvCount, 0)                       AS PvCount,
        ISNULL(se.SeCount, 0)                       AS SettlementCount,
        CAST(ISNULL(pr.OpenEstimate, 0) AS DECIMAL(18,2)) AS OpenPrEstimate,
        (SELECT MAX(x.d) FROM (VALUES (pr.LastDate), (po.LastDate), (grc.LastDate), (pv.LastDate), (se.LastDate)) AS x(d)) AS LastDocumentDate,
        CAST(CASE s.StageRank
                 WHEN 1 THEN 'PrDraft'          WHEN 2 THEN 'PrInApproval'    WHEN 3 THEN 'PrApproved'
                 WHEN 4 THEN 'PoIssued'         WHEN 5 THEN 'PartlyDelivered' WHEN 6 THEN 'Delivered'
                 WHEN 7 THEN 'PaymentInProcess' WHEN 8 THEN 'Paid'            ELSE 'None' END AS VARCHAR(20)) AS FurthestStage
FROM    dbo.BudgetLines bl
OUTER APPLY (
        SELECT COUNT(DISTINCT d.DocumentId) AS PrCount,
               MAX(d.DocDate) AS LastDate,
               MAX(CASE WHEN d.Status IN ('Draft','Returned') THEN 1
                        WHEN d.Status = 'Submitted' THEN 2
                        WHEN d.FulfilmentType = 'DirectPurchase' AND d.Status = 'Closed' THEN 8
                        WHEN d.FulfilmentType = 'DirectPurchase' AND d.Status = 'Purchased' THEN 4
                        ELSE 3 END) AS StageRank,
               SUM(CASE WHEN d.Status IN ('Submitted','Approved')
                        THEN ROUND(CASE WHEN ISNULL(o.Units, 0) >= i.Quantity * i.Frequency THEN 0
                                        ELSE i.Quantity * i.Frequency - ISNULL(o.Units, 0) END * i.EstimatedUnitPrice, 2)
                        ELSE 0 END) AS OpenEstimate
        FROM   dbo.PurchaseDocumentItems i
        JOIN   dbo.PurchaseDocuments d ON d.DocumentId = i.DocumentId AND d.DocType = 'PR' AND d.Status NOT IN ('Rejected','Cancelled')
        OUTER APPLY (
               SELECT SUM(c.Quantity * c.Frequency) AS Units
               FROM   dbo.PurchaseDocumentItems c
               JOIN   dbo.PurchaseDocuments cd ON cd.DocumentId = c.DocumentId AND cd.DocType = 'PO' AND cd.Status <> 'Cancelled'
               WHERE  c.SourceItemId = i.ItemId) o
        WHERE  i.BudgetLineId = bl.BudgetLineId) pr
OUTER APPLY (
        SELECT COUNT(DISTINCT d.DocumentId) AS PoCount,
               MAX(d.DocDate) AS LastDate,
               MAX(CASE WHEN d.Status = 'Draft' THEN 3
                        WHEN d.Status IN ('Paid','Closed') THEN 8
                        ELSE 4 END) AS StageRank
        FROM   dbo.PurchaseDocumentItems i
        JOIN   dbo.PurchaseDocuments d ON d.DocumentId = i.DocumentId AND d.DocType = 'PO' AND d.Status <> 'Cancelled'
        WHERE  i.BudgetLineId = bl.BudgetLineId) po
OUTER APPLY (
        -- what was ordered or bought on this line (issued POs, direct purchases recorded) against what confirmed receipts accepted
        SELECT SUM(CASE WHEN d.DocType = 'PR' THEN ISNULL(i.ActualQuantity, 0) * ISNULL(i.ActualFrequency, 1)
                        ELSE i.Quantity * i.Frequency END) AS Units,
               SUM(ISNULL(r.Accepted, 0)) AS Accepted
        FROM   dbo.PurchaseDocumentItems i
        JOIN   dbo.PurchaseDocuments d ON d.DocumentId = i.DocumentId
               AND ((d.DocType = 'PO' AND d.Status NOT IN ('Draft','Cancelled'))
                 OR (d.DocType = 'PR' AND d.FulfilmentType = 'DirectPurchase' AND d.Status IN ('Purchased','Closed')))
        OUTER APPLY (
               SELECT SUM(l.AcceptedQuantity) AS Accepted
               FROM   dbo.GoodsReceiptLines l
               JOIN   dbo.GoodsReceipts g ON g.GRId = l.GRId AND g.Status = 'Confirmed'
               WHERE  l.ItemId = i.ItemId) r
        WHERE  i.BudgetLineId = bl.BudgetLineId) gr
OUTER APPLY (
        -- confirmed receipts of items on this line (a receipt with several items of the line counts once)
        SELECT COUNT(DISTINCT g.GRId) AS GrCount, MAX(g.ReceiptDate) AS LastDate
        FROM   dbo.GoodsReceiptLines l
        JOIN   dbo.GoodsReceipts g ON g.GRId = l.GRId AND g.Status = 'Confirmed'
        JOIN   dbo.PurchaseDocumentItems i ON i.ItemId = l.ItemId
        WHERE  i.BudgetLineId = bl.BudgetLineId) grc
OUTER APPLY (
        SELECT COUNT(DISTINCT v.PVId) AS PvCount,
               MAX(ISNULL(v.PaymentDate, v.PVDate)) AS LastDate,
               MAX(CASE WHEN v.Status IN ('Paid','Closed') THEN 8 ELSE 7 END) AS StageRank
        FROM   dbo.PaymentVoucherLines l
        JOIN   dbo.PaymentVouchers v ON v.PVId = l.PVId AND v.Status NOT IN ('Rejected','Cancelled')
        WHERE  l.BudgetLineId = bl.BudgetLineId) pv
OUTER APPLY (
        SELECT COUNT(DISTINCT s.SettlementId) AS SeCount,
               MAX(s.SettlementDate) AS LastDate,
               MAX(CASE WHEN s.Status = 'Closed' THEN 8 ELSE 7 END) AS StageRank
        FROM   dbo.AdvanceSettlementLines l
        JOIN   dbo.AdvanceSettlements s ON s.SettlementId = l.SettlementId AND s.Status NOT IN ('Rejected','Cancelled')
        WHERE  l.BudgetLineId = bl.BudgetLineId) se
CROSS APPLY (
        SELECT MAX(x.r) AS StageRank
        FROM (VALUES (ISNULL(pr.StageRank, 0)), (ISNULL(po.StageRank, 0)), (ISNULL(pv.StageRank, 0)), (ISNULL(se.StageRank, 0)),
                     (CASE WHEN gr.Units > 0 AND gr.Accepted >= gr.Units THEN 6
                           WHEN gr.Accepted > 0 THEN 5 ELSE 0 END)) AS x(r)) s;
GO

-- ------------------------------------------------------------
-- Journal entry protection (posted entries are immutable; posting needs a balanced entry)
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
-- Starter data: one route for PR, PO, Payment Voucher (PV), Advance (AD) and Settlement (SE), for all amounts
-- (the stock issue route follows separately)
--   Step 1  Requester (the document's creator signs; shown as "Prepared By" on a payment voucher)
--   Step 2  Budget Approver
--   Step 3  Project Manager or Admin Manager
-- ------------------------------------------------------------
-- Built-in roles. Administrator runs the system and is never an approval-step role.
-- The role names are used by the web application: do not rename or delete them.
INSERT INTO Roles (RoleName)
SELECT v.RoleName
FROM (VALUES (N'Administrator'), (N'Finance Officer'), (N'Procurement Officer'),
             (N'Budget Approver'), (N'Project Manager'), (N'Admin Manager'), (N'Staff'), (N'Store Keeper')) AS v(RoleName)
WHERE NOT EXISTS (SELECT 1 FROM Roles r WHERE r.RoleName = v.RoleName);
GO

-- Default page ticks of the built-in roles (alter_26; the same as Services/AppPages.cs)
INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
SELECT r.RoleId, v.PageKey, v.CanEdit
FROM (VALUES
    (N'projects', N'Finance Officer', 1), (N'projects', N'Budget Approver', 0), (N'projects', N'Project Manager', 0),
    (N'donors', N'Finance Officer', 1), (N'donors', N'Budget Approver', 0), (N'donors', N'Project Manager', 0),
    (N'budget-lines', N'Finance Officer', 1), (N'budget-lines', N'Budget Approver', 0), (N'budget-lines', N'Project Manager', 0),
    (N'sub-budgets', N'Finance Officer', 1), (N'sub-budgets', N'Budget Approver', 1), (N'sub-budgets', N'Project Manager', 1),
    (N'suppliers', N'Finance Officer', 1), (N'suppliers', N'Procurement Officer', 1), (N'suppliers', N'Budget Approver', 0),
    (N'suppliers', N'Project Manager', 0), (N'suppliers', N'Admin Manager', 0), (N'suppliers', N'Staff', 0), (N'suppliers', N'Store Keeper', 0),
    (N'locations', N'Finance Officer', 1),
    (N'chart', N'Finance Officer', 1),
    (N'budget-transactions', N'Finance Officer', 0), (N'office-expenses', N'Finance Officer', 0), (N'branch-cash', N'Finance Officer', 0),
    (N'journal-sheet', N'Finance Officer', 0), (N'paid-vouchers', N'Finance Officer', 0), (N'finance-reports', N'Finance Officer', 0),
    (N'journal', N'Finance Officer', 1), (N'accounting-settings', N'Finance Officer', 1),
    (N'assets', N'Finance Officer', 1), (N'assets', N'Admin Manager', 1), (N'assets', N'Project Manager', 0),
    (N'asset-report', N'Finance Officer', 0), (N'asset-report', N'Admin Manager', 0), (N'asset-report', N'Project Manager', 0),
    (N'stock', N'Store Keeper', 1), (N'stock', N'Finance Officer', 0), (N'stock', N'Procurement Officer', 0), (N'stock', N'Budget Approver', 0),
    (N'stock', N'Project Manager', 0), (N'stock', N'Admin Manager', 0), (N'stock', N'Staff', 0),
    (N'stock-items', N'Finance Officer', 1), (N'stock-items', N'Store Keeper', 1), (N'stock-items', N'Procurement Officer', 0),
    (N'stock-items', N'Budget Approver', 0), (N'stock-items', N'Project Manager', 0), (N'stock-items', N'Admin Manager', 0), (N'stock-items', N'Staff', 0),
    (N'stock-report', N'Finance Officer', 0), (N'stock-report', N'Project Manager', 0), (N'stock-report', N'Admin Manager', 0), (N'stock-report', N'Store Keeper', 0)
) AS v(PageKey, RoleName, CanEdit)
JOIN dbo.Roles r ON r.RoleName = v.RoleName
UNION ALL
SELECT r.RoleId, p.PageKey, p.CanEdit
FROM (VALUES (N'pr', 1), (N'po', 1), (N'receipts', 1), (N'advances', 1), (N'settlements', 1), (N'pv', 1),
             (N'stock-issues', 1), (N'itt', 1), (N'budget-report', 0)) AS p(PageKey, CanEdit)
CROSS JOIN dbo.Roles r
WHERE r.RoleName IN (N'Finance Officer', N'Procurement Officer', N'Budget Approver', N'Project Manager',
                     N'Admin Manager', N'Staff', N'Store Keeper');
GO

-- Who receives each kind of document after its last approval (alter_27)
INSERT INTO dbo.WorkflowQueueRoles (DocType, RoleId)
SELECT v.DocType, r.RoleId
FROM (VALUES ('PR', N'Procurement Officer'), ('PO', N'Store Keeper'), ('PV', N'Finance Officer'),
             ('AD', N'Finance Officer'), ('SE', N'Finance Officer'), ('SI', N'Store Keeper')) AS v(DocType, RoleName)
JOIN dbo.Roles r ON r.RoleName = v.RoleName
WHERE NOT EXISTS (SELECT 1 FROM dbo.WorkflowQueueRoles q WHERE q.DocType = v.DocType AND q.RoleId = r.RoleId);
GO

-- Activity tracking (alter_28): the starter templates, and the page ticks of the two new pages (the same as Services/AppPages.cs)
INSERT INTO dbo.TrackingTemplates (TemplateName, UsesProcurement, UsesPayment, UsesStock, UsesLogistics)
VALUES (N'Salary and incentives',    0, 1, 0, 0),
       (N'Training or meeting',      0, 1, 0, 1),
       (N'Campaign or field event',  0, 1, 1, 1),
       (N'Supplies for sites',       1, 1, 1, 1),
       (N'Services or rent',         1, 1, 0, 0),
       (N'Equipment and assets',     1, 1, 0, 0),
       (N'In-kind distribution',     0, 0, 1, 1);

INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
SELECT r.RoleId, v.PageKey, v.CanEdit
FROM (VALUES
    (N'activity-tracker', N'Finance Officer', 1), (N'activity-tracker', N'Project Manager', 1),
    (N'activity-tracker', N'Budget Approver', 0), (N'activity-tracker', N'Admin Manager', 0), (N'activity-tracker', N'Procurement Officer', 0),
    (N'activity-tracker', N'Staff', 0), (N'activity-tracker', N'Store Keeper', 0),
    (N'project-team', N'Project Manager', 1),
    (N'project-team', N'Finance Officer', 0), (N'project-team', N'Budget Approver', 0), (N'project-team', N'Admin Manager', 0)
) AS v(PageKey, RoleName, CanEdit)
JOIN dbo.Roles r ON r.RoleName = v.RoleName;

-- alter_29: My reports and Reports to review (who may write and review is also decided by the project team)
INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
SELECT r.RoleId, p.PageKey, 1
FROM (VALUES (N'my-reports'), (N'reports-review')) AS p(PageKey)
CROSS JOIN (VALUES (N'Finance Officer'), (N'Project Manager'), (N'Budget Approver'), (N'Admin Manager'),
                   (N'Procurement Officer'), (N'Staff'), (N'Store Keeper')) AS v(RoleName)
JOIN dbo.Roles r ON r.RoleName = v.RoleName;

-- alter_30: Issues (who may act on an issue is decided by the issue itself and the project team)
INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
SELECT r.RoleId, N'issues', 1
FROM (VALUES (N'Finance Officer'), (N'Project Manager'), (N'Budget Approver'), (N'Admin Manager'),
             (N'Procurement Officer'), (N'Staff'), (N'Store Keeper')) AS v(RoleName)
JOIN dbo.Roles r ON r.RoleName = v.RoleName;

-- alter_31: Activity dashboard and Monthly snapshots, View only (freezing a month needs Edit on the Activity tracker)
INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
SELECT r.RoleId, p.PageKey, 0
FROM (VALUES (N'Finance Officer'), (N'Project Manager'), (N'Budget Approver'), (N'Admin Manager'),
             (N'Procurement Officer'), (N'Staff'), (N'Store Keeper')) AS v(RoleName)
JOIN dbo.Roles r ON r.RoleName = v.RoleName
CROSS JOIN (VALUES (N'activity-dashboard'), (N'activity-snapshots')) AS p(PageKey);

-- alter_34: See all projects in the tracking tools (everyone else sees the projects whose team they are on)
INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
SELECT r.RoleId, N'all-projects', 0
FROM (VALUES (N'Finance Officer'), (N'Admin Manager')) AS v(RoleName)
JOIN dbo.Roles r ON r.RoleName = v.RoleName;

-- alter_40: requests to main office (project managers send; finance and admin view and receive)
INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
SELECT r.RoleId, v.PageKey, v.CanEdit
FROM (VALUES (N'Project Manager', N'main-office-requests', 1),
             (N'Finance Officer', N'main-office-requests', 0),
             (N'Admin Manager',   N'main-office-requests', 0),
             (N'Finance Officer', N'main-office-requests-receive', 0),
             (N'Admin Manager',   N'main-office-requests-receive', 0)) AS v(RoleName, PageKey, CanEdit)
JOIN dbo.Roles r ON r.RoleName = v.RoleName;
GO

-- Procurement methods
INSERT INTO ProcurementMethods (MethodName, MinQuotations, IsActive)
SELECT v.Name, v.Quotations, 1
FROM (VALUES (N'Direct Purchase', 0), (N'Three Quotations', 3), (N'RFQ', 3), (N'Open Tender', 3),
             (N'Restricted Tender', 3), (N'Sole Source', 0), (N'Emergency', 0)) AS v(Name, Quotations)
WHERE NOT EXISTS (SELECT 1 FROM ProcurementMethods m WHERE m.MethodName = v.Name);
GO

DECLARE @DocType CHAR(2), @TemplateId INT, @StepId INT;
DECLARE doc_cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT DocType FROM (VALUES ('PR'), ('PO'), ('PV'), ('AD'), ('SE')) AS d(DocType);
OPEN doc_cur;
FETCH NEXT FROM doc_cur INTO @DocType;
WHILE @@FETCH_STATUS = 0
BEGIN
    INSERT INTO WorkflowTemplates (DocType, TemplateName)
    VALUES (@DocType, @DocType + N' standard route');
    SET @TemplateId = SCOPE_IDENTITY();

    -- Step 1: requester (no role rows)
    INSERT INTO WorkflowTemplateSteps (TemplateId, StepOrder, StepName, ActionType)
    VALUES (@TemplateId, 1, CASE WHEN @DocType = 'PV' THEN N'Prepared By' ELSE N'Requester' END, 'Sign');

    -- Step 2: budget approver
    INSERT INTO WorkflowTemplateSteps (TemplateId, StepOrder, StepName, ActionType)
    VALUES (@TemplateId, 2, N'Budget Approver', 'Approve');
    SET @StepId = SCOPE_IDENTITY();
    INSERT INTO WorkflowStepRoles (TemplateStepId, RoleId)
    SELECT @StepId, RoleId FROM Roles WHERE RoleName = N'Budget Approver';

    -- Step 3: project manager or admin manager
    INSERT INTO WorkflowTemplateSteps (TemplateId, StepOrder, StepName, ActionType)
    VALUES (@TemplateId, 3, N'Project Manager / Admin Manager', 'Approve');
    SET @StepId = SCOPE_IDENTITY();
    INSERT INTO WorkflowStepRoles (TemplateStepId, RoleId)
    SELECT @StepId, RoleId FROM Roles WHERE RoleName IN (N'Project Manager', N'Admin Manager');

    FETCH NEXT FROM doc_cur INTO @DocType;
END
CLOSE doc_cur;
DEALLOCATE doc_cur;
GO

-- Stock issue route: the requester signs, then a Project Manager approves.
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
INSERT INTO dbo.AccountingSettings (SettingId, BaseCurrency, RequireSeparatePoster, AdvancesAccountId, WithholdingTaxAccountId, FxGainAccountId, FxLossAccountId)
SELECT 1, N'USD', 1,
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

-- Starter asset categories (useful life in months is only a suggestion; edit freely)
INSERT INTO dbo.AssetCategories (CategoryName, CategoryNameAr, DefaultUsefulLifeMonths)
SELECT v.Name, v.NameAr, v.Months
FROM (VALUES
    (N'Vehicles',                     N'المركبات', 60),
    (N'Furniture and Fixtures',       N'الأثاث والتجهيزات', 60),
    (N'Computers and IT Equipment',   N'أجهزة الحاسوب وتقنية المعلومات', 36),
    (N'Office Equipment',             N'معدات مكتبية', 48),
    (N'Communication Equipment',      N'معدات الاتصالات', 36),
    (N'Generators and Solar Equipment', N'المولدات ومعدات الطاقة الشمسية', 60),
    (N'Medical Equipment',            N'المعدات الطبية', 60),
    (N'Project and Field Equipment',  N'معدات المشاريع والميدان', 48),
    (N'Other Assets',                 N'أصول أخرى', NULL)
) AS v(Name, NameAr, Months)
WHERE NOT EXISTS (SELECT 1 FROM dbo.AssetCategories c WHERE c.CategoryName = v.Name);

-- the accounts of each category (alter_25): asset account by kind, accumulated depreciation 1590, depreciation expense 6300
UPDATE c SET
    AssetAccountId = ISNULL(c.AssetAccountId, (SELECT a.AccountId FROM dbo.ChartOfAccounts a WHERE a.IsPostable = 1 AND a.AccountCode =
        CASE c.CategoryName
            WHEN N'Vehicles'                   THEN N'1510'
            WHEN N'Furniture and Fixtures'     THEN N'1520'
            WHEN N'Computers and IT Equipment' THEN N'1530'
            WHEN N'Office Equipment'           THEN N'1530'
            WHEN N'Communication Equipment'    THEN N'1530'
            ELSE N'1540' END)),
    AccumDepAccountId   = ISNULL(c.AccumDepAccountId,   (SELECT a.AccountId FROM dbo.ChartOfAccounts a WHERE a.IsPostable = 1 AND a.AccountCode = N'1590')),
    DepExpenseAccountId = ISNULL(c.DepExpenseAccountId, (SELECT a.AccountId FROM dbo.ChartOfAccounts a WHERE a.IsPostable = 1 AND a.AccountCode = N'6300'))
FROM dbo.AssetCategories c;

GO

-- Units of measure (starting list; edit them under Administration > Units)
INSERT INTO dbo.Units (UnitName)
SELECT v.Name
FROM (VALUES
    (N'Piece'), (N'Set'), (N'Pair'), (N'Box'), (N'Carton'), (N'Pack'), (N'Bag'), (N'Bundle'), (N'Roll'), (N'Ream'), (N'Dozen'),
    (N'Kilogram'), (N'Metric ton'), (N'Liter'), (N'Cubic meter'), (N'Meter'), (N'Square meter'),
    (N'Person'), (N'Vehicle'), (N'Hall'), (N'Room'), (N'Service'), (N'Lot'),
    (N'Day'), (N'Month'), (N'Trip'), (N'Year'),
    (N'Tablet'), (N'Capsule'), (N'Sachet'), (N'Bottle'), (N'Vial'), (N'Ampoule'), (N'Tube'), (N'Inhaler'), (N'Strip'), (N'Bar')
) AS v(Name)
-- only on the first run, so a unit the administrator removed does not come back
WHERE NOT EXISTS (SELECT 1 FROM dbo.Units);
GO

-- Access by location: starts off
INSERT INTO dbo.AccessSettings (SettingId, LocationRuleOn)
SELECT 1, 0 WHERE NOT EXISTS (SELECT 1 FROM dbo.AccessSettings);
GO

-- ------------------------------------------------------------
-- Final check: every table, view, trigger, index and named rule, all relations, and the starter data
-- ------------------------------------------------------------
DECLARE @expected TABLE (Kind NVARCHAR(20) NOT NULL, Name SYSNAME NOT NULL);
INSERT INTO @expected (Kind, Name) VALUES
    (N'Table', N'Roles'),
    (N'Table', N'RolePageAccess'),
    (N'Table', N'Locations'),
    (N'Table', N'Users'),
    (N'Table', N'AccessSettings'),
    (N'Table', N'Units'),
    (N'Table', N'Donors'),
    (N'Table', N'Projects'),
    (N'Table', N'ChartOfAccounts'),
    (N'Table', N'AccountingSettings'),
    (N'Table', N'PaymentAccounts'),
    (N'Table', N'BudgetLines'),
    (N'Table', N'BudgetImportFormats'),
    (N'Table', N'SubBudgets'),
    (N'Table', N'SubBudgetLines'),
    (N'Table', N'Suppliers'),
    (N'Table', N'PurchaseDocuments'),
    (N'Table', N'PurchaseDocumentItems'),
    (N'Table', N'ProcurementMethods'),
    (N'Table', N'ProcurementDetails'),
    (N'Table', N'ProcurementBids'),
    (N'Table', N'Advances'),
    (N'Table', N'PaymentVouchers'),
    (N'Table', N'PaymentVoucherLines'),
    (N'Table', N'AdvanceSettlements'),
    (N'Table', N'AdvanceSettlementLines'),
    (N'Table', N'GoodsReceipts'),
    (N'Table', N'GoodsReceiptLines'),
    (N'Table', N'JournalEntries'),
    (N'Table', N'JournalEntryLines'),
    (N'Table', N'AssetCategories'),
    (N'Table', N'FixedAssets'),
    (N'Table', N'WorkflowTemplates'),
    (N'Table', N'WorkflowTemplateSteps'),
    (N'Table', N'WorkflowStepRoles'),
    (N'Table', N'WorkflowInstances'),
    (N'Table', N'WorkflowTasks'),
    (N'Table', N'WorkflowHistory'),
    (N'Table', N'WorkflowQueueRoles'),
    (N'Table', N'WorkflowNotices'),
    (N'Table', N'Attachments'),
    (N'Table', N'ApprovalThresholds'),
    (N'Table', N'AuditLog'),
    (N'Table', N'StockItems'),
    (N'Table', N'StockIssues'),
    (N'Table', N'StockIssueLines'),
    (N'Table', N'StockMovements'),
    (N'Table', N'TrackingTemplates'),
    (N'Table', N'ActivityTracking'),
    (N'Table', N'ProjectTeamMembers'),
    (N'Table', N'ActivityFollowers'),
    (N'Table', N'ActivityWeeks'),
    (N'Table', N'ActivityReports'),
    (N'Table', N'ActivityReportLines'),
    (N'Table', N'ActivityNotes'),
    (N'Table', N'ActivityIssues'),
    (N'Table', N'ActivityIssueComments'),
    (N'Table', N'ActivityIssueMentions'),
    (N'Table', N'IssueAttachments'),
    (N'Table', N'ActivitySnapshots'),
    (N'Table', N'ActivitySnapshotLines'),
    (N'Table', N'ActivityProjectSettings');
INSERT INTO @expected (Kind, Name) VALUES
    (N'View', N'vInbox'),
    (N'View', N'vPaidAdvances'),
    (N'View', N'vPaidAdvancesByEmployee'),
    (N'View', N'vJournalBalance'),
    (N'View', N'vLedger'),
    (N'View', N'vTrialBalance'),
    (N'View', N'vBudgetReconciliation'),
    (N'View', N'vPurchaseOrderReceipts'),
    (N'View', N'vFixedAssets'),
    (N'View', N'vActivityProcurement'),
    (N'Trigger', N'TR_JE_Protect'),
    (N'Trigger', N'TR_JEL_Protect');
INSERT INTO @expected (Kind, Name) VALUES
    (N'Index', N'IX_SBL_BudgetLine'),
    (N'Index', N'IX_Projects_Donor'),
    (N'Index', N'IX_PD_CurrentHolder'),
    (N'Index', N'IX_PD_TypeStatus'),
    (N'Index', N'IX_PDI_Source'),
    (N'Index', N'IX_PDI_Budget'),
    (N'Index', N'IX_PDI_SubBudget'),
    (N'Index', N'UX_ProcDetails_Contract'),
    (N'Index', N'IX_Advances_Holder'),
    (N'Index', N'IX_Advances_Requester'),
    (N'Index', N'UX_PV_OnePerAdvance'),
    (N'Index', N'IX_PVL_Item'),
    (N'Index', N'IX_PVL_SubBudget'),
    (N'Index', N'UX_Settlement_OnePerAdvance'),
    (N'Index', N'IX_Settlement_Holder'),
    (N'Index', N'IX_SettlementLine_Budget'),
    (N'Index', N'IX_SettlementLine_SubBudget'),
    (N'Index', N'IX_GR_Document'),
    (N'Index', N'IX_GRL_Item'),
    (N'Index', N'IX_JE_Date'),
    (N'Index', N'UX_JE_OnePerPV'),
    (N'Index', N'UX_JE_OneReversal'),
    (N'Index', N'IX_JEL_Account'),
    (N'Index', N'IX_JEL_Budget'),
    (N'Index', N'IX_FA_Status'),
    (N'Index', N'IX_FA_Location'),
    (N'Index', N'IX_FA_Custodian'),
    (N'Index', N'IX_FA_Project'),
    (N'Index', N'UX_WI_ActivePerDocument'),
    (N'Index', N'UX_WTask_OnePending'),
    (N'Index', N'IX_WTask_Inbox'),
    (N'Index', N'IX_WH_Instance'),
    (N'Index', N'IX_Audit_Record'),
    (N'Index', N'IX_StockMov_Balance'),
    (N'Index', N'IX_StockMov_Date'),
    (N'Index', N'IX_StockMov_Issue');
INSERT INTO @expected (Kind, Name) VALUES
    (N'Rule', N'DF_Locations_IsMainOffice'),
    (N'Rule', N'FK_Users_Location'),
    (N'Rule', N'PK_AccessSettings'),
    (N'Rule', N'CK_AccessSettings_OneRow'),
    (N'Rule', N'DF_AccessSettings_RuleOn'),
    (N'Rule', N'PK_Units'),
    (N'Rule', N'DF_Units_Active'),
    (N'Rule', N'UQ_Units_Name'),
    (N'Rule', N'CK_Units_Name'),
    (N'Rule', N'CK_Projects_Rate'),
    (N'Rule', N'UQ_COA_IdType'),
    (N'Rule', N'CK_COA_Type'),
    (N'Rule', N'CK_COA_Class'),
    (N'Rule', N'CK_AccSettings_One'),
    (N'Rule', N'FK_PaymentAccounts_Location'),
    (N'Rule', N'UQ_PaymentAccounts_Office'),
    (N'Rule', N'CK_PaymentAccounts_OfficeCash'),
    (N'Rule', N'CK_PaymentAccounts_Method'),
    (N'Rule', N'UQ_BudgetLines'),
    (N'Rule', N'UQ_BudgetLines_IdProject'),
    (N'Rule', N'CK_BL_Rate'),
    (N'Rule', N'CK_BL_Details'),
    (N'Rule', N'FK_BL_Location'),
    (N'Rule', N'FK_BL_Unit'),
    (N'Rule', N'CK_BL_AccountType'),
    (N'Rule', N'FK_BL_Account'),
    (N'Rule', N'UQ_SubBudgets_Name'),
    (N'Rule', N'UQ_SubBudgets_IdProject'),
    (N'Rule', N'CK_SubBudgets_Year'),
    (N'Rule', N'CK_SubBudgets_Quarter'),
    (N'Rule', N'CK_SubBudgets_Status'),
    (N'Rule', N'FK_SBL_SubBudget'),
    (N'Rule', N'FK_SBL_BudgetLine'),
    (N'Rule', N'UQ_SBL_Line'),
    (N'Rule', N'UQ_SBL_IdBudgetLine'),
    (N'Rule', N'CK_SBL_Amounts'),
    (N'Rule', N'UQ_PurchaseDocuments_Number'),
    (N'Rule', N'UQ_PD_IdType'),
    (N'Rule', N'UQ_PD_IdPayable'),
    (N'Rule', N'CK_PD_DocType'),
    (N'Rule', N'CK_PD_Priority'),
    (N'Rule', N'CK_PD_Status'),
    (N'Rule', N'CK_PD_Fulfilment'),
    (N'Rule', N'CK_PD_POFields'),
    (N'Rule', N'FK_PDI_Unit'),
    (N'Rule', N'DF_PDI_Frequency'),
    (N'Rule', N'UQ_PDI_Line'),
    (N'Rule', N'UQ_PDI_ItemDoc'),
    (N'Rule', N'UQ_PDI_ItemBudget'),
    (N'Rule', N'FK_PDI_SubBudgetLine'),
    (N'Rule', N'CK_PDI_Qty'),
    (N'Rule', N'CK_PDI_Frequency'),
    (N'Rule', N'CK_PDI_ActualFrequency'),
    (N'Rule', N'UQ_ProcDetails_PO'),
    (N'Rule', N'CK_ProcDetails_Type'),
    (N'Rule', N'FK_ProcDetails_PO'),
    (N'Rule', N'UQ_Bid_Supplier'),
    (N'Rule', N'UQ_Advances_Voucher'),
    (N'Rule', N'CK_Advances_Amount'),
    (N'Rule', N'CK_Advances_Rate'),
    (N'Rule', N'CK_Advances_Priority'),
    (N'Rule', N'CK_Advances_Status'),
    (N'Rule', N'FK_PV_CashLocation'),
    (N'Rule', N'UQ_PV_IdDoc'),
    (N'Rule', N'CK_PV_Status'),
    (N'Rule', N'CK_PV_SourceType'),
    (N'Rule', N'CK_PV_SourceShape'),
    (N'Rule', N'FK_PV_Source'),
    (N'Rule', N'FK_PV_Advance'),
    (N'Rule', N'CK_PVL_Rate'),
    (N'Rule', N'FK_PVL_Voucher'),
    (N'Rule', N'FK_PVL_ItemDoc'),
    (N'Rule', N'FK_PVL_ItemBudget'),
    (N'Rule', N'FK_PVL_SubBudgetLine'),
    (N'Rule', N'FK_SE_RefundCashLocation'),
    (N'Rule', N'UQ_Settlement_IdCur'),
    (N'Rule', N'FK_Settlement_Advance'),
    (N'Rule', N'CK_Settlement_Total'),
    (N'Rule', N'CK_Settlement_Status'),
    (N'Rule', N'CK_Settlement_Method'),
    (N'Rule', N'CK_Settlement_Closed'),
    (N'Rule', N'FK_ASL_Unit'),
    (N'Rule', N'UQ_SettlementLine'),
    (N'Rule', N'FK_ASL_SubBudgetLine'),
    (N'Rule', N'CK_ASL_Units'),
    (N'Rule', N'CK_SettlementLine_Amount'),
    (N'Rule', N'CK_SettlementLine_Rate'),
    (N'Rule', N'UQ_GR_IdDoc'),
    (N'Rule', N'CK_GR_SourceType'),
    (N'Rule', N'CK_GR_Status'),
    (N'Rule', N'CK_GR_Confirmed'),
    (N'Rule', N'FK_GR_Source'),
    (N'Rule', N'FK_GRL_Receipt'),
    (N'Rule', N'FK_GRL_Item'),
    (N'Rule', N'UQ_GRL_ItemPerReceipt'),
    (N'Rule', N'CK_GRL_Qty'),
    (N'Rule', N'CK_JE_Type'),
    (N'Rule', N'CK_JE_Status'),
    (N'Rule', N'CK_JE_Source'),
    (N'Rule', N'CK_JE_Reversal'),
    (N'Rule', N'CK_JE_Posted'),
    (N'Rule', N'CK_JE_AutoReverse'),
    (N'Rule', N'FK_JEL_Location'),
    (N'Rule', N'UQ_JEL_Line'),
    (N'Rule', N'FK_JEL_BudgetProject'),
    (N'Rule', N'CK_JEL_Dim'),
    (N'Rule', N'CK_JEL_Rate'),
    (N'Rule', N'CK_JEL_Side'),
    (N'Rule', N'CK_AssetCat_Life'),
    (N'Rule', N'CK_FA_Cost'),
    (N'Rule', N'CK_FA_Rate'),
    (N'Rule', N'CK_FA_Salvage'),
    (N'Rule', N'CK_FA_Life'),
    (N'Rule', N'CK_FA_Ownership'),
    (N'Rule', N'CK_FA_Condition'),
    (N'Rule', N'CK_FA_Status'),
    (N'Rule', N'CK_FA_Disposal'),
    (N'Rule', N'CK_FA_BudgetProject'),
    (N'Rule', N'FK_FA_BudgetProject'),
    (N'Rule', N'FK_FA_PVLine'),
    (N'Rule', N'FK_AssetCat_AssetAccount'),
    (N'Rule', N'FK_AssetCat_AccumAccount'),
    (N'Rule', N'FK_AssetCat_DepAccount'),
    (N'Rule', N'FK_PDI_AssetCategory'),
    (N'Rule', N'CK_PDI_Asset'),
    (N'Rule', N'FK_JEL_Asset'),
    (N'Index', N'IX_FA_PVLine'),
    (N'Index', N'IX_JEL_Asset'),
    (N'Rule', N'CK_WT_DocType'),
    (N'Rule', N'UQ_WTS_Order'),
    (N'Rule', N'CK_WTS_Action'),
    (N'Rule', N'CK_WI_DocType'),
    (N'Rule', N'CK_WI_Status'),
    (N'Rule', N'CK_WTask_Status'),
    (N'Rule', N'CK_WH_Action'),
    (N'Rule', N'CK_Attach_Owner'),
    (N'Rule', N'CK_Threshold_DocType'),
    (N'Rule', N'FK_StockItems_Unit'),
    (N'Rule', N'UQ_StockItems_Code'),
    (N'Rule', N'CK_StockItems_Category'),
    (N'Rule', N'CK_StockItems_Reorder'),
    (N'Rule', N'UQ_StockIssues_Number'),
    (N'Rule', N'CK_StockIssues_Priority'),
    (N'Rule', N'CK_StockIssues_Status'),
    (N'Rule', N'CK_StockIssues_Issued'),
    (N'Rule', N'UQ_StockIssueLines_Line'),
    (N'Rule', N'UQ_StockIssueLines_Item'),
    (N'Rule', N'CK_StockIssueLines_Qty'),
    (N'Rule', N'CK_StockMov_Type'),
    (N'Rule', N'CK_StockMov_Sign'),
    (N'Rule', N'UQ_TrackingTemplates_Name'),
    (N'Rule', N'CK_TrackingTemplates_Name'),
    (N'Rule', N'FK_ActivityTracking_BudgetLine'),
    (N'Rule', N'FK_ActivityTracking_Template'),
    (N'Rule', N'FK_ActivityTracking_User'),
    (N'Rule', N'FK_ProjectTeamMembers_Project'),
    (N'Rule', N'FK_ProjectTeamMembers_User'),
    (N'Rule', N'FK_ProjectTeamMembers_Supervisor'),
    (N'Rule', N'UQ_ProjectTeamMembers'),
    (N'Rule', N'CK_ProjectTeamMembers_Supervisor'),
    (N'Rule', N'CK_ProjectTeamMembers_Dates'),
    (N'Rule', N'FK_ActivityFollowers_Project'),
    (N'Rule', N'FK_ActivityFollowers_User'),
    (N'Rule', N'FK_ActivityFollowers_BudgetLine'),
    (N'Rule', N'CK_ActivityFollowers_Target'),
    (N'Rule', N'UQ_ActivityFollowers'),
    (N'Index', N'IX_ActivityTracking_Template'),
    (N'Index', N'IX_ProjectTeamMembers_User'),
    (N'Index', N'IX_ActivityFollowers_User'),
    (N'Index', N'IX_ActivityFollowers_Line'),
    (N'Rule', N'CK_ActivityTracking_Status'),
    (N'Rule', N'CK_ActivityTracking_SetBy'),
    (N'Rule', N'FK_ActivityTracking_StatusUser'),
    (N'Rule', N'DF_ActivityTracking_AtRisk'),
    (N'Rule', N'CK_ActivityTracking_Actual'),
    (N'Rule', N'FK_ActivityWeeks_BudgetLine'),
    (N'Rule', N'FK_ActivityWeeks_Location'),
    (N'Rule', N'UQ_ActivityWeeks'),
    (N'Rule', N'CK_ActivityWeeks_Sunday'),
    (N'Rule', N'CK_ActivityWeeks_Qty'),
    (N'Rule', N'FK_ActivityReports_Project'),
    (N'Rule', N'FK_ActivityReports_Writer'),
    (N'Rule', N'FK_ActivityReports_Reviewer'),
    (N'Rule', N'CK_ActivityReports_Kind'),
    (N'Rule', N'CK_ActivityReports_Status'),
    (N'Rule', N'UQ_ActivityReports'),
    (N'Rule', N'CK_ActivityReports_Period'),
    (N'Rule', N'FK_ActivityReportLines_Report'),
    (N'Rule', N'FK_ActivityReportLines_BudgetLine'),
    (N'Rule', N'UQ_ActivityReportLines'),
    (N'Rule', N'CK_ActivityReportLines_Qty'),
    (N'Rule', N'FK_ActivityNotes_Project'),
    (N'Rule', N'FK_ActivityNotes_BudgetLine'),
    (N'Rule', N'FK_ActivityNotes_Writer'),
    (N'Rule', N'CK_ActivityNotes_Body'),
    (N'Rule', N'CK_ActivityNotes_Target'),
    (N'Index', N'IX_ActivityReports_Writer'),
    (N'Index', N'IX_ActivityReportLines_Line'),
    (N'Index', N'IX_ActivityNotes_Project'),
    (N'Rule', N'UQ_ActivityIssues_Number'),
    (N'Rule', N'FK_ActivityIssues_Project'),
    (N'Rule', N'FK_ActivityIssues_BudgetLine'),
    (N'Rule', N'FK_ActivityIssues_RaisedBy'),
    (N'Rule', N'FK_ActivityIssues_Owner'),
    (N'Rule', N'FK_ActivityIssues_Holder'),
    (N'Rule', N'FK_ActivityIssues_ResolvedBy'),
    (N'Rule', N'FK_ActivityIssues_ClosedBy'),
    (N'Rule', N'CK_ActivityIssues_Type'),
    (N'Rule', N'CK_ActivityIssues_Category'),
    (N'Rule', N'CK_ActivityIssues_Severity'),
    (N'Rule', N'CK_ActivityIssues_Likelihood'),
    (N'Rule', N'CK_ActivityIssues_Status'),
    (N'Rule', N'CK_ActivityIssues_Level'),
    (N'Rule', N'CK_ActivityIssues_Title'),
    (N'Rule', N'CK_ActivityIssues_Target'),
    (N'Rule', N'CK_ActivityIssues_RiskOnly'),
    (N'Rule', N'FK_ActivityIssueComments_Issue'),
    (N'Rule', N'FK_ActivityIssueComments_User'),
    (N'Rule', N'CK_ActivityIssueComments_Status'),
    (N'Rule', N'CK_ActivityIssueComments_Body'),
    (N'Rule', N'FK_ActivityIssueMentions_Comment'),
    (N'Rule', N'FK_ActivityIssueMentions_User'),
    (N'Rule', N'FK_IssueAttachments_Issue'),
    (N'Rule', N'FK_IssueAttachments_User'),
    (N'Index', N'IX_ActivityIssues_Project'),
    (N'Index', N'IX_ActivityIssues_Line'),
    (N'Index', N'IX_ActivityIssues_Holder'),
    (N'Index', N'IX_ActivityIssues_Owner'),
    (N'Index', N'IX_ActivityIssueComments_Issue'),
    (N'Index', N'IX_ActivityIssueMentions_User'),
    (N'Index', N'IX_IssueAttachments_Issue'),
    (N'Table', N'IssueVoiceListens'),
    (N'Rule', N'CK_IssueAttachments_Kind'),
    (N'Rule', N'CK_IssueAttachments_Duration'),
    (N'Rule', N'CK_IssueAttachments_Voice'),
    (N'Rule', N'FK_IssueAttachments_Comment'),
    (N'Rule', N'FK_IssueVoiceListens_Attachment'),
    (N'Rule', N'FK_IssueVoiceListens_User'),
    (N'Rule', N'UQ_IssueVoiceListens'),
    (N'Table', N'ActivityIssueSettings'),
    (N'Rule', N'FK_ActivityIssueSettings_UpdatedBy'),
    (N'Rule', N'CK_ActivityIssueSettings_One'),
    (N'Table', N'MainOfficeRequests'),
    (N'Table', N'MainOfficeRequestMessages'),
    (N'Table', N'MainOfficeRequestFiles'),
    (N'Rule', N'FK_MainOfficeRequests_Project'),
    (N'Rule', N'FK_MainOfficeRequests_SourceIssue'),
    (N'Rule', N'FK_MainOfficeRequests_SentBy'),
    (N'Rule', N'FK_MainOfficeRequests_Recipient'),
    (N'Rule', N'FK_MainOfficeRequests_ClosedBy'),
    (N'Rule', N'FK_MainOfficeRequestMessages_Request'),
    (N'Rule', N'FK_MainOfficeRequestMessages_User'),
    (N'Rule', N'FK_MainOfficeRequestMessages_ToUser'),
    (N'Rule', N'FK_MainOfficeRequestMessages_FromUser'),
    (N'Rule', N'FK_MainOfficeRequestFiles_Request'),
    (N'Rule', N'FK_MainOfficeRequestFiles_Message'),
    (N'Rule', N'FK_MainOfficeRequestFiles_User'),
    (N'Rule', N'CK_MainOfficeRequests_Status'),
    (N'Rule', N'CK_MainOfficeRequests_Priority'),
    (N'Rule', N'CK_MainOfficeRequestMessages_Kind'),
    (N'Rule', N'CK_MainOfficeRequestFiles_Kind'),
    (N'Index', N'IX_MainOfficeRequests_Recipient'),
    (N'Index', N'IX_MainOfficeRequests_Project'),
    (N'Index', N'IX_MainOfficeRequests_SourceIssue'),
    (N'Index', N'IX_MainOfficeRequestMessages_Request'),
    (N'Index', N'IX_MainOfficeRequestFiles_Request'),
    (N'Index', N'IX_IssueAttachments_Comment'),
    (N'Rule', N'FK_ActivitySnapshots_Project'),
    (N'Rule', N'FK_ActivitySnapshots_FrozenBy'),
    (N'Rule', N'CK_ActivitySnapshots_Month'),
    (N'Rule', N'CK_ActivitySnapshots_Version'),
    (N'Rule', N'CK_ActivitySnapshots_Reason'),
    (N'Rule', N'UQ_ActivitySnapshots_Version'),
    (N'Rule', N'FK_ActivitySnapshotLines_Snapshot'),
    (N'Rule', N'CK_ActivitySnapshotLines_Level'),
    (N'Rule', N'FK_ActivityProjectSettings_Project'),
    (N'Rule', N'FK_ActivityProjectSettings_User'),
    (N'Rule', N'CK_ActivityProjectSettings_Period'),
    (N'Index', N'UX_ActivitySnapshots_Current'),
    (N'Index', N'IX_ActivitySnapshotLines_Snapshot'),
    (N'Index', N'UX_WorkflowNotices_Reminder');

DECLARE @problems TABLE (Problem NVARCHAR(300) NOT NULL);

INSERT INTO @problems (Problem)
SELECT N'Missing ' + LOWER(e.Kind) + N': ' + e.Name
FROM @expected e
WHERE NOT EXISTS (
    SELECT 1 FROM sys.objects o
    WHERE o.name = e.Name AND ((e.Kind = N'Table' AND o.type = 'U') OR (e.Kind = N'View' AND o.type = 'V')
          OR (e.Kind = N'Trigger' AND o.type = 'TR') OR (e.Kind = N'Rule' AND o.type IN ('PK','UQ','F','C','D')))
    UNION ALL
    SELECT 1 FROM sys.indexes i WHERE e.Kind = N'Index' AND i.name = e.Name);

IF (SELECT COUNT(*) FROM sys.foreign_keys) <> 191  -- 118 + the three of alter_21 (payee user, voucher office, line to voucher) + alter_22 (sub-budget office) + the three donors of alter_24
                                                    -- + the six of alter_25 (three category accounts, item category, asset voucher line, journal line asset) + alter_26 (role page access)
                                                    -- + the three of alter_27 (queue role, notice user, notice instance)
                                                    -- + the nine of alter_28 (tracking: line, template, user; team: project, user, supervisor; followers: project, user, line)
                                                    -- + the eleven of alter_29 (tracking status user; weeks: line, location; reports: project, writer, reviewer;
                                                    --   report lines: report, line; notes: project, line, writer)
                                                    -- + the thirteen of alter_30 (issues: project, line, raised by, owner, holder, resolved by, closed by;
                                                    --   comments: issue, user; mentions: comment, user; issue files: issue, user)
                                                    -- + the five of alter_31 (snapshots: project, frozen by; snapshot lines: snapshot; project settings: project, user)
                                                    -- + the five of alter_33 (progress entered by, reviewed by; issue file: comment; voice listens: file, user)
                                                    -- + alter_39 (issue settings: updated by)
                                                    -- + the twelve of alter_40 (requests: project, source issue, sent by, recipient, closed by;
                                                    --   messages: request, user, to user, from user; files: request, message, user)
    INSERT INTO @problems SELECT N'Relations (foreign keys): expected 191, found ' + CAST((SELECT COUNT(*) FROM sys.foreign_keys) AS NVARCHAR(10));
IF EXISTS (SELECT 1 FROM sys.triggers WHERE parent_class = 1 AND is_disabled = 1)
    INSERT INTO @problems VALUES (N'A trigger is switched off.');

-- starter data (counted with dynamic SQL so that a missing table is reported above instead of stopping this check)
IF NOT EXISTS (SELECT 1 FROM @problems)
BEGIN
    DECLARE @data TABLE (Item NVARCHAR(50), Expected INT, Found INT);
    INSERT INTO @data
    EXEC (N'SELECT N''Roles'', 8, COUNT(*) FROM dbo.Roles
      UNION ALL SELECT N''Page ticks of the roles'', 169, COUNT(*) FROM dbo.RolePageAccess
      UNION ALL SELECT N''Tracking templates'', 7, COUNT(*) FROM dbo.TrackingTemplates
      UNION ALL SELECT N''Procurement methods'', 7, COUNT(*) FROM dbo.ProcurementMethods
      UNION ALL SELECT N''Approval routes'', 6, COUNT(*) FROM dbo.WorkflowTemplates
      UNION ALL SELECT N''Approval steps'', 17, COUNT(*) FROM dbo.WorkflowTemplateSteps
      UNION ALL SELECT N''Step roles'', 16, COUNT(*) FROM dbo.WorkflowStepRoles
      UNION ALL SELECT N''Accounts of the chart'', 72, COUNT(*) FROM dbo.ChartOfAccounts
      UNION ALL SELECT N''Accounting settings'', 1, COUNT(*) FROM dbo.AccountingSettings
      UNION ALL SELECT N''Payment accounts'', 4, COUNT(*) FROM dbo.PaymentAccounts
      UNION ALL SELECT N''Asset categories'', 9, COUNT(*) FROM dbo.AssetCategories
      UNION ALL SELECT N''Units'', 37, COUNT(*) FROM dbo.Units
      UNION ALL SELECT N''Location rule row'', 1, COUNT(*) FROM dbo.AccessSettings');
    INSERT INTO @problems
    SELECT N'Starter data, ' + Item + N': expected ' + CAST(Expected AS NVARCHAR(10)) + N', found ' + CAST(Found AS NVARCHAR(10))
    FROM @data WHERE Expected <> Found;
END

IF EXISTS (SELECT 1 FROM @problems)
    SELECT N'NOT COMPLETE - ' + Problem AS Result FROM @problems;
ELSE
    SELECT N'SUCCESS: the database ' + DB_NAME() + N' was created.' AS Result,
           (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped = 0) AS Tables,
           (SELECT COUNT(*) FROM sys.foreign_keys) AS Relations,
           (SELECT COUNT(*) FROM sys.views WHERE is_ms_shipped = 0) AS Views;
GO
SET NOEXEC OFF;
GO
