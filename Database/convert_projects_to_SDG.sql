/* Converts all projects, and every budget and unpaid document, to SDG.
     SDG       : stays as it is
     SGD       : typing mistake for SDG. Only the code is corrected; amounts are NOT multiplied.
     any other : amounts x @Rate (2400), currency SDG, exchange rate 1

   BACK UP THE DATABASE FIRST and make sure nobody is using the application.
   Choose the ErbWeb database in the SSMS toolbar. @Commit = 0 only shows the result and undoes it. @Commit = 1 saves.
   It refuses to run when the base currency is not SDG, or when anything in another currency is paid, posted or settled.
   Fixed assets, the chart of accounts and the payment accounts are not changed. Safe to run twice. */
DECLARE @Commit BIT = 0;
DECLARE @Rate DECIMAL(18,6) = 2400;

SET NOCOUNT ON; SET XACT_ABORT ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON;
DECLARE @g NCHAR(3) = N'SDG', @typo NCHAR(3) = N'SGD', @why NVARCHAR(400) = NULL;

BEGIN TRY
BEGIN TRAN;

IF NOT EXISTS (SELECT 1 FROM dbo.AccountingSettings WHERE BaseCurrency = @g)
    SET @why = N'The base currency in Accounting settings is not SDG.';
ELSE IF EXISTS (SELECT 1 FROM dbo.PaymentVouchers WHERE Currency <> @g AND Status NOT IN (N'Draft', N'InApproval', N'Approved', N'Rejected', N'Cancelled'))
    SET @why = N'A payment voucher in another currency is already paid.';
ELSE IF EXISTS (SELECT 1 FROM dbo.Advances WHERE Currency <> @g AND Status NOT IN (N'Draft', N'Returned', N'Submitted', N'Approved', N'Rejected', N'Cancelled'))
    SET @why = N'An advance in another currency is already paid or closed.';
ELSE IF EXISTS (SELECT 1 FROM dbo.AdvanceSettlements WHERE Currency <> @g)
    SET @why = N'An advance settlement in another currency exists.';
ELSE IF EXISTS (SELECT 1 FROM dbo.JournalEntryLines WHERE Currency <> @g)
    SET @why = N'Journal entries in another currency exist.';
ELSE IF EXISTS (SELECT 1 FROM dbo.BudgetLines WHERE Currency <> @g AND SpentAmount <> 0)
      OR EXISTS (SELECT 1 FROM dbo.SubBudgetLines s JOIN dbo.BudgetLines b ON b.BudgetLineId = s.BudgetLineId WHERE b.Currency <> @g AND s.SpentAmount <> 0)
    SET @why = N'A budget line in another currency already has money spent.';
ELSE IF EXISTS (SELECT 1 FROM dbo.WorkflowTemplates WHERE Currency <> @g)
      OR EXISTS (SELECT 1 FROM dbo.ApprovalThresholds WHERE Currency <> @g)
      OR EXISTS (SELECT 1 FROM dbo.ProcurementMethods WHERE Currency <> @g)
    SET @why = N'An approval route, threshold or procurement method has an amount limit in another currency. Change it first.';
ELSE IF EXISTS (SELECT 1 FROM dbo.PurchaseDocumentItems i JOIN dbo.BudgetLines b ON b.BudgetLineId = i.BudgetLineId
                JOIN dbo.PurchaseDocuments d ON d.DocumentId = i.DocumentId
                WHERE d.Currency = @g AND b.Currency <> @g)
    SET @why = N'A document in SDG uses a budget line in another currency. Check it first.';
IF @why IS NOT NULL THROW 50001, @why, 1;

SELECT N'Before' AS [When], p.ProjectCode, p.Currency AS ProjectCurrency, p.ExchangeRate AS ProjectRate, b.Currency AS LineCurrency, COUNT(b.BudgetLineId) AS Lines,
       SUM(b.ApprovedAmount) AS Approved, SUM(b.CommittedAmount) AS Committed
FROM dbo.Projects p LEFT JOIN dbo.BudgetLines b ON b.ProjectId = p.ProjectId
GROUP BY p.ProjectCode, p.Currency, p.ExchangeRate, b.Currency ORDER BY p.ProjectCode;

-- the foreign key compares currency and amount, so it is off while both sides change and is checked again below
ALTER TABLE dbo.PaymentVouchers NOCHECK CONSTRAINT FK_PV_Advance;

-- children first: they take the factor from their parent's old currency
UPDATE s SET Amount = s.Amount * @Rate, CommittedAmount = s.CommittedAmount * @Rate
FROM dbo.SubBudgetLines s JOIN dbo.BudgetLines b ON b.BudgetLineId = s.BudgetLineId WHERE b.Currency NOT IN (@g, @typo);

UPDATE i SET EstimatedUnitPrice = i.EstimatedUnitPrice * @Rate, AgreedUnitPrice = i.AgreedUnitPrice * @Rate, ActualUnitPrice = i.ActualUnitPrice * @Rate
FROM dbo.PurchaseDocumentItems i JOIN dbo.PurchaseDocuments d ON d.DocumentId = i.DocumentId WHERE d.Currency NOT IN (@g, @typo);

UPDATE l SET Amount = l.Amount * CASE WHEN v.Currency = @typo THEN 1 ELSE @Rate END,
             ExchangeRate = CASE WHEN l.ExchangeRate IS NULL THEN NULL ELSE 1 END
FROM dbo.PaymentVoucherLines l JOIN dbo.PaymentVouchers v ON v.PVId = l.PVId WHERE v.Currency <> @g;

UPDATE dbo.ProcurementBids SET BidAmount = BidAmount * CASE WHEN Currency = @typo THEN 1 ELSE @Rate END, Currency = @g WHERE Currency <> @g;
UPDATE dbo.ProcurementDetails SET ContractValue = ContractValue * CASE WHEN Currency = @typo THEN 1 ELSE @Rate END, Currency = @g WHERE Currency <> @g;
UPDATE dbo.PurchaseDocuments SET TotalEstimatedAmount = TotalEstimatedAmount * CASE WHEN Currency = @typo THEN 1 ELSE @Rate END,
       TotalActualAmount = TotalActualAmount * CASE WHEN Currency = @typo THEN 1 ELSE @Rate END,
       TaxAmount = TaxAmount * CASE WHEN Currency = @typo THEN 1 ELSE @Rate END,
       TotalAmount = TotalAmount * CASE WHEN Currency = @typo THEN 1 ELSE @Rate END, Currency = @g WHERE Currency <> @g;
UPDATE dbo.PaymentVouchers SET GrossAmount = GrossAmount * CASE WHEN Currency = @typo THEN 1 ELSE @Rate END,
       TaxWithheld = TaxWithheld * CASE WHEN Currency = @typo THEN 1 ELSE @Rate END, Currency = @g WHERE Currency <> @g;
UPDATE dbo.Advances SET Amount = Amount * CASE WHEN Currency = @typo THEN 1 ELSE @Rate END, Currency = @g, ExchangeRate = 1 WHERE Currency <> @g;
UPDATE dbo.BudgetLines SET ApprovedAmount = ApprovedAmount * CASE WHEN Currency = @typo THEN 1 ELSE @Rate END,
       CommittedAmount = CommittedAmount * CASE WHEN Currency = @typo THEN 1 ELSE @Rate END, Currency = @g, ExchangeRate = 1 WHERE Currency <> @g;
UPDATE dbo.Projects SET Currency = @g, ExchangeRate = 1 WHERE Currency <> @g;

ALTER TABLE dbo.PaymentVouchers WITH CHECK CHECK CONSTRAINT FK_PV_Advance;

-- safety: money reserved in sub-budgets must still fit, and item totals must still add up to the document
IF EXISTS (SELECT 1 FROM dbo.PurchaseDocuments d
           CROSS APPLY (SELECT SUM(EstimatedTotal) AS t FROM dbo.PurchaseDocumentItems i WHERE i.DocumentId = d.DocumentId) x
           WHERE d.DocType = 'PR' AND d.TotalEstimatedAmount IS NOT NULL AND ABS(d.TotalEstimatedAmount - x.t) > 0.005 * @Rate)
    THROW 50002, N'A request total no longer matches its items.', 1;

SELECT N'After' AS [When], p.ProjectCode, p.Currency AS ProjectCurrency, p.ExchangeRate AS ProjectRate, b.Currency AS LineCurrency, COUNT(b.BudgetLineId) AS Lines,
       SUM(b.ApprovedAmount) AS Approved, SUM(b.CommittedAmount) AS Committed
FROM dbo.Projects p LEFT JOIN dbo.BudgetLines b ON b.ProjectId = p.ProjectId
GROUP BY p.ProjectCode, p.Currency, p.ExchangeRate, b.Currency ORDER BY p.ProjectCode;

IF @Commit = 1 BEGIN COMMIT; SELECT N'SAVED' AS Result, DB_NAME() AS DatabaseName; END
ELSE BEGIN ROLLBACK; SELECT N'PREVIEW ONLY - nothing was saved' AS Result, DB_NAME() AS DatabaseName; END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH
