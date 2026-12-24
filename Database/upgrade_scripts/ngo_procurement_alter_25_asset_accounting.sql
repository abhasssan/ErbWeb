/* ============================================================
   Run this after ngo_procurement_alter_24_donors.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Assets in the accounts (step 1: buying an asset):
   - AssetCategories: the asset account, the accumulated depreciation account and the depreciation expense account
     of each category. Filled in from the standard chart (1510-1540, 1590, 6300) when those accounts exist.
   - PurchaseDocumentItems.AssetCategoryId and AssetOwnership: the person preparing a request or order marks an item
     as a fixed asset, chooses its category and who owns it (Organisation or Donor). Empty = not an asset.
   - FixedAssets.PVLineId: the voucher line that paid for the asset. When a voucher is paid, one asset is added to
     the register for each unit of an item marked as an asset.
   - JournalEntryLines.AssetId: the asset a journal line is about. The journal entry of a paid voucher debits the
     category's asset account (one line per asset) for items owned by the organisation; items the donor owns stay
     an expense of the budget line.
   No existing data is changed apart from filling in the category accounts. Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.Donors', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_24_donors.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- 1. The accounts of each asset category -------------------------------------------------------
IF COL_LENGTH(N'dbo.AssetCategories', N'AssetAccountId') IS NULL
    ALTER TABLE dbo.AssetCategories ADD AssetAccountId INT NULL
        CONSTRAINT FK_AssetCat_AssetAccount FOREIGN KEY REFERENCES dbo.ChartOfAccounts (AccountId);
GO
IF COL_LENGTH(N'dbo.AssetCategories', N'AccumDepAccountId') IS NULL
    ALTER TABLE dbo.AssetCategories ADD AccumDepAccountId INT NULL
        CONSTRAINT FK_AssetCat_AccumAccount FOREIGN KEY REFERENCES dbo.ChartOfAccounts (AccountId);
GO
IF COL_LENGTH(N'dbo.AssetCategories', N'DepExpenseAccountId') IS NULL
    ALTER TABLE dbo.AssetCategories ADD DepExpenseAccountId INT NULL
        CONSTRAINT FK_AssetCat_DepAccount FOREIGN KEY REFERENCES dbo.ChartOfAccounts (AccountId);
GO

-- 2. An item of a request or order marked as a fixed asset ---------------------------------------
IF COL_LENGTH(N'dbo.PurchaseDocumentItems', N'AssetCategoryId') IS NULL
    ALTER TABLE dbo.PurchaseDocumentItems ADD AssetCategoryId INT NULL
        CONSTRAINT FK_PDI_AssetCategory FOREIGN KEY REFERENCES dbo.AssetCategories (CategoryId);
GO
IF COL_LENGTH(N'dbo.PurchaseDocumentItems', N'AssetOwnership') IS NULL
    ALTER TABLE dbo.PurchaseDocumentItems ADD AssetOwnership NVARCHAR(20) NULL;
GO
IF OBJECT_ID(N'dbo.CK_PDI_Asset', N'C') IS NULL
    ALTER TABLE dbo.PurchaseDocumentItems WITH CHECK ADD CONSTRAINT CK_PDI_Asset CHECK (
        (AssetCategoryId IS NULL AND AssetOwnership IS NULL)
     OR (AssetCategoryId IS NOT NULL AND AssetOwnership IN (N'Organisation', N'Donor')));
GO

-- 3. The voucher line that paid for an asset ----------------------------------------------------
IF COL_LENGTH(N'dbo.FixedAssets', N'PVLineId') IS NULL
    ALTER TABLE dbo.FixedAssets ADD PVLineId INT NULL
        CONSTRAINT FK_FA_PVLine FOREIGN KEY REFERENCES dbo.PaymentVoucherLines (PVLineId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FA_PVLine')
    CREATE INDEX IX_FA_PVLine ON dbo.FixedAssets (PVLineId) WHERE PVLineId IS NOT NULL;
GO

-- 4. The asset of a journal line ----------------------------------------------------------------
IF COL_LENGTH(N'dbo.JournalEntryLines', N'AssetId') IS NULL
    ALTER TABLE dbo.JournalEntryLines ADD AssetId INT NULL
        CONSTRAINT FK_JEL_Asset FOREIGN KEY REFERENCES dbo.FixedAssets (AssetId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JEL_Asset')
    CREATE INDEX IX_JEL_Asset ON dbo.JournalEntryLines (AssetId) WHERE AssetId IS NOT NULL;
GO

-- 5. Starting accounts of the categories (only where still empty, and only accounts that take entries) ------
UPDATE c SET
    AssetAccountId = ISNULL(c.AssetAccountId, (SELECT a.AccountId FROM dbo.ChartOfAccounts a WHERE a.IsPostable = 1 AND a.AccountCode =
        CASE c.CategoryName
            WHEN N'Vehicles'                       THEN N'1510'
            WHEN N'Furniture and Fixtures'         THEN N'1520'
            WHEN N'Computers and IT Equipment'     THEN N'1530'
            WHEN N'Office Equipment'               THEN N'1530'
            WHEN N'Communication Equipment'        THEN N'1530'
            ELSE N'1540' END)),
    AccumDepAccountId   = ISNULL(c.AccumDepAccountId,   (SELECT a.AccountId FROM dbo.ChartOfAccounts a WHERE a.IsPostable = 1 AND a.AccountCode = N'1590')),
    DepExpenseAccountId = ISNULL(c.DepExpenseAccountId, (SELECT a.AccountId FROM dbo.ChartOfAccounts a WHERE a.IsPostable = 1 AND a.AccountCode = N'6300'))
FROM dbo.AssetCategories c;
GO

SELECT CASE WHEN COL_LENGTH(N'dbo.PurchaseDocumentItems', N'AssetCategoryId') IS NOT NULL
             AND COL_LENGTH(N'dbo.JournalEntryLines', N'AssetId') IS NOT NULL
             AND COL_LENGTH(N'dbo.FixedAssets', N'PVLineId') IS NOT NULL
             AND OBJECT_ID(N'dbo.CK_PDI_Asset', N'C') IS NOT NULL
            THEN N'SUCCESS: assets can be recorded from vouchers.' ELSE N'NOT COMPLETE' END AS Result,
       (SELECT COUNT(*) FROM dbo.AssetCategories WHERE AssetAccountId IS NOT NULL) AS CategoriesWithAccount,
       (SELECT COUNT(*) FROM dbo.AssetCategories) AS Categories;
GO

SET NOEXEC OFF;
GO
