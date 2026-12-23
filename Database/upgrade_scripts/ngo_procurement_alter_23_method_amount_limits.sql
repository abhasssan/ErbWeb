/* ============================================================
   Run this after ngo_procurement_alter_22_sub_budget_office.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Amount limits per procurement method: each method (Sole Source, Three Quotations, ...) can have a lowest and a
   highest order total, kept in the existing columns ProcurementMethods.MinAmount and MaxAmount, in the base currency
   (Accounting settings). They are set on the page Administration > Procurement methods.
   A purchase order whose total is outside the limits of its method is NOT blocked: when it is submitted, the warning
   is saved in the new optional column PurchaseDocuments.MethodLimitNote and written to the approval trail, and every
   approver sees it. NULL means the order is within the limits (or its method has none).
   The script also fills ProcurementMethods.Currency with the base currency where a limit is set.
   No limits are set by this script; existing orders are not changed.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF COL_LENGTH(N'dbo.SubBudgets', N'LocationId') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_22_sub_budget_office.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

IF COL_LENGTH(N'dbo.PurchaseDocuments', N'MethodLimitNote') IS NULL
    ALTER TABLE dbo.PurchaseDocuments ADD MethodLimitNote NVARCHAR(1000) NULL;
GO

IF OBJECT_ID(N'dbo.CK_PM_Limits', N'C') IS NULL
    ALTER TABLE dbo.ProcurementMethods WITH CHECK ADD CONSTRAINT CK_PM_Limits CHECK
        ((MinAmount IS NULL OR MinAmount >= 0) AND (MaxAmount IS NULL OR MaxAmount >= 0)
         AND (MinAmount IS NULL OR MaxAmount IS NULL OR MinAmount <= MaxAmount));
GO

UPDATE m SET Currency = s.BaseCurrency
FROM dbo.ProcurementMethods m
CROSS JOIN (SELECT TOP (1) BaseCurrency FROM dbo.AccountingSettings) s
WHERE (m.MinAmount IS NOT NULL OR m.MaxAmount IS NOT NULL) AND (m.Currency IS NULL OR m.Currency <> s.BaseCurrency);
GO

SELECT N'Procurement method limits are ready.' AS Result,
       (SELECT COUNT(*) FROM dbo.ProcurementMethods WHERE MinAmount IS NOT NULL OR MaxAmount IS NOT NULL) AS MethodsWithLimits;
GO

SET NOEXEC OFF;
GO
