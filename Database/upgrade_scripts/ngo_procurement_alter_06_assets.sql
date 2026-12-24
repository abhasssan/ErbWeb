/* ============================================================
   Run this on ERB6 ONLY if the tables already exist, after ngo_procurement_alter_05.
   A fresh database does not need it, because the main script already contains these changes.

   Adds: fixed asset register (AssetCategories, FixedAssets), asset photos/documents
   (Attachments.AssetId), the vFixedAssets report view, starter asset categories, and
   turns on "journal entries must be posted by a different person than the one who prepared them".
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO

IF COL_LENGTH('dbo.BudgetLines', 'AccountId') IS NULL
    THROW 50000, 'Run ngo_procurement_alter_05_accounting_receipts.sql first.', 1;
GO

IF OBJECT_ID('dbo.AssetCategories', 'U') IS NULL
BEGIN
CREATE TABLE dbo.AssetCategories (
    CategoryId      INT IDENTITY(1,1) PRIMARY KEY,
    CategoryName    NVARCHAR(100) NOT NULL UNIQUE,
    CategoryNameAr  NVARCHAR(100) NULL,
    DefaultUsefulLifeMonths INT NULL,                       -- suggested when an asset of this category is added
    IsActive        BIT NOT NULL DEFAULT 1,
    CONSTRAINT CK_AssetCat_Life CHECK (DefaultUsefulLifeMonths IS NULL OR DefaultUsefulLifeMonths > 0)
);
END
GO

IF OBJECT_ID('dbo.FixedAssets', 'U') IS NULL
BEGIN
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
END
GO

IF COL_LENGTH('dbo.Attachments', 'AssetId') IS NULL
    ALTER TABLE dbo.Attachments ADD AssetId INT NULL REFERENCES dbo.FixedAssets(AssetId);
GO

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Attach_Owner')
    ALTER TABLE dbo.Attachments DROP CONSTRAINT CK_Attach_Owner;
ALTER TABLE dbo.Attachments ADD CONSTRAINT CK_Attach_Owner CHECK (
    (CASE WHEN DocumentId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN PVId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN AdvanceId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN GRId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN JEId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN AssetId IS NULL THEN 0 ELSE 1 END) = 1);
GO

-- Asset register report. Depreciation is an ESTIMATE for information only (straight line by month
-- from the purchase date to today, or to the disposal date); it does not create journal entries.
CREATE OR ALTER VIEW dbo.vFixedAssets AS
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
GO

-- Journal entries must be posted by someone other than the person who prepared them
UPDATE dbo.AccountingSettings SET RequireSeparatePoster = 1;
GO
