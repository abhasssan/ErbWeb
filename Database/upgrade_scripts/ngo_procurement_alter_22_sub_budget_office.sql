/* ============================================================
   The office of a sub-budget.

   SubBudgets.LocationId: the office whose staff may take money from the sub-budget.
   Empty (NULL) = every office, which is how every existing sub-budget stays.

   Who sees which sub-budgets when they choose a budget line (purchase request, purchase order, direct payment voucher,
   advance settlement): a user of a branch office sees the sub-budgets of their office and those for every office.
   Users of the main office, administrators and users without an office see them all. The application does this.

   Run this after ngo_procurement_alter_21_direct_payment_vouchers.sql.
   IMPORTANT: the script works on the database named in the USE line below.
   No existing data is changed. Take a backup first. Safe to run twice. Works on SQL Server 2016 SP1.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF COL_LENGTH(N'dbo.SubBudgets', N'LocationId') IS NULL
    ALTER TABLE dbo.SubBudgets ADD LocationId INT NULL
        CONSTRAINT FK_SubBudgets_Location FOREIGN KEY REFERENCES dbo.Locations (LocationId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SubBudgets_Location' AND object_id = OBJECT_ID(N'dbo.SubBudgets'))
    CREATE INDEX IX_SubBudgets_Location ON dbo.SubBudgets (LocationId);
GO

SELECT CASE WHEN COL_LENGTH(N'dbo.SubBudgets', N'LocationId') IS NOT NULL
            THEN N'SUCCESS: sub-budgets can have an office.' ELSE N'NOT COMPLETE' END AS Result;
GO
