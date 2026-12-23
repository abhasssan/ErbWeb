/* ============================================================
   Run this after ngo_procurement_alter_18_budget_import_formats.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Over-budget mark on purchase requests: a request that goes over the budget amount or the budgeted quantity is
   no longer blocked. It is saved with a short note (new optional column PurchaseDocuments.OverBudgetNote) and the
   approvers see "Over budget" on the list and on the request. NULL means the request is within budget.
   No existing data is changed.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.BudgetImportFormats', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_18_budget_import_formats.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

IF COL_LENGTH(N'dbo.PurchaseDocuments', N'OverBudgetNote') IS NULL
    ALTER TABLE dbo.PurchaseDocuments ADD OverBudgetNote NVARCHAR(1000) NULL;
GO

SELECT N'Over-budget note is ready.' AS Result,
       (SELECT COUNT(*) FROM dbo.PurchaseDocuments WHERE OverBudgetNote IS NOT NULL) AS RequestsMarkedOverBudget;
GO

SET NOEXEC OFF;
GO
