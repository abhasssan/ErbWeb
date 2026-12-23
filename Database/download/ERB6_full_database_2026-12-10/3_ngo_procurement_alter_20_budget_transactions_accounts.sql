/* ============================================================
   Budget transactions report, version 2 (page /reports/budget-transactions): view vBudgetTransactionReport.

   Adds to the report of alter_16:
     - the journal entry of each transaction (number, date, status) with its debit and credit accounts;
     - the source type and number (PO, PR direct purchase, advance), who is paid (supplier or employee);
     - the voucher details: invoice, bank account, payment reference, gross / tax withheld / net of the whole voucher;
     - the open commitments: approved PRs not ordered yet, issued POs and purchased PRs not yet on a payment voucher.

   Run it on an existing ERB6 database, and also once after ERB6_01_full_database.sql on a new database.
   It replaces the view of alter_16 (alter_16 does not need to be run first).
   IMPORTANT: the script works on the database named in the USE line below.
   Only creates or replaces one view. No table or data is changed. Safe to run twice. Works on SQL Server 2016 SP1.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
/*
  vBudgetTransactionReport
  One row per transaction line, grouped by budget code (BudgetLines).
  Budget columns repeat on every row (one-to-many).
  Use BudgetFirstRow = 1 to total budget amounts without double counting:
      SUM(CASE WHEN BudgetFirstRow = 1 THEN ApprovedAmount END)
  Budget lines with no transactions still appear (transaction columns are NULL).

  Sources (TxnSource):
    PV  = payment voucher lines against a PO or a direct purchase (PR)
    ADV = advance settlement lines (expenses booked against a budget line)
    CMT = open commitments, by document item, in the budget line's currency:
            PO  issued and not fully on vouchers   : agreed value - amounts on vouchers
            PR  approved, not fully ordered        : estimated value of the units not on an issued PO
            PR  purchased (direct purchase)        : actual value - amounts on vouchers
  Rejected and cancelled vouchers/settlements are excluded.

  Accounts: DebitAccounts = the accounts debited for this budget line in the journal entry (the expense);
            CreditAccounts = every account credited in that entry (bank or cash, tax withheld, staff advances).
            The credit side belongs to the whole entry: it is not split between budget lines.
  VoucherGross / VoucherTax / VoucherNet are for the whole voucher and repeat on each of its lines: do not add them up.
*/
CREATE OR ALTER VIEW dbo.vBudgetTransactionReport
AS
WITH Tx AS
(
    -- 1. Payment voucher lines (PO payments and direct purchases)
    SELECT
        pvl.BudgetLineId,
        pvl.PVLineId                                   AS LineId,
        CAST('PV' AS varchar(3))                       AS TxnSource,
        pr.DocNumber                                   AS PRNumber,
        CASE WHEN src.DocType = 'PO' THEN src.DocNumber END AS PONumber,
        pv.PVNumber                                    AS PVNumber,
        CAST(NULL AS nvarchar(30))                     AS SettlementNumber,
        CAST(NULL AS nvarchar(30))                     AS AdvanceNumber,
        pv.SourceType                                  AS VoucherType,   -- PO = purchase order, DP = direct purchase
        pv.PaymentMethod                               AS PaymentMethod,
        sup.SupplierName                               AS Payee,
        CAST(CASE WHEN sup.SupplierId IS NOT NULL THEN N'Supplier' END AS nvarchar(20)) AS PayToType,
        CAST(pvl.Description AS nvarchar(500))         AS TxnDescription,
        src.DocDate                                    AS DocDate,
        pv.PVDate                                      AS PVDate,
        pv.PaymentDate                                 AS PayDate,
        pv.Currency                                    AS Currency,
        pvl.ExchangeRate                               AS ExchangeRate,
        pvl.Amount                                     AS Amount,
        pvl.AmountBase                                 AS AmountBase,
        loc.LocationName                               AS LocationName,
        sb.BudgetYear                                  AS BudgetYear,
        sb.BudgetQuarter                               AS BudgetQuarter,
        pv.Status                                      AS DocStatus,
        pv.InvoiceNumber                               AS InvoiceNumber,
        pv.InvoiceDate                                 AS InvoiceDate,
        pv.BankAccount                                 AS BankAccount,
        pv.PaymentReference                            AS PaymentReference,
        pv.GrossAmount                                 AS VoucherGross,
        pv.TaxWithheld                                 AS VoucherTax,
        pv.NetAmount                                   AS VoucherNet,
        pv.PVId                                        AS PVId,
        CAST(NULL AS int)                              AS SettlementId,
        CAST(NULL AS int)                              AS AdvanceId,
        pr.DocumentId                                  AS PRId,
        CASE WHEN src.DocType = 'PO' THEN src.DocumentId END AS POId,
        src.LocationId                                 AS OfficeId      -- the office the location rule uses for the voucher
    FROM dbo.PaymentVoucherLines pvl
    JOIN dbo.PaymentVouchers     pv  ON pv.PVId = pvl.PVId
    LEFT JOIN dbo.PurchaseDocuments src ON src.DocumentId = pv.DocumentId          -- the PO, or the direct-purchase PR
    LEFT JOIN dbo.PurchaseDocuments pr  ON pr.DocumentId  =
              CASE WHEN src.DocType = 'PR' THEN src.DocumentId ELSE src.SourceDocumentId END
    LEFT JOIN dbo.Suppliers      sup ON sup.SupplierId = pv.SupplierId
    LEFT JOIN dbo.Locations      loc ON loc.LocationId = COALESCE(src.LocationId, pr.LocationId)
    LEFT JOIN dbo.SubBudgetLines sbl ON sbl.SubBudgetLineId = pvl.SubBudgetLineId
    LEFT JOIN dbo.SubBudgets     sb  ON sb.SubBudgetId = sbl.SubBudgetId
    WHERE pv.Status NOT IN ('Rejected', 'Cancelled')

    UNION ALL

    -- 2. Advance settlement lines
    SELECT
        sl.BudgetLineId,
        sl.SettlementLineId,
        'ADV',
        CAST(NULL AS nvarchar(30)),
        CAST(NULL AS nvarchar(30)),
        apv.PVNumber,                                  -- the PV that paid out the advance
        st.SettlementNumber,
        adv.AdvanceNumber,
        CAST('AD' AS char(2)),                         -- AD = advance
        apv.PaymentMethod,
        req.FullName,                                  -- pay to = the employee holding the advance
        N'Employee',
        sl.Description,
        adv.AdvanceDate,
        apv.PVDate,
        apv.PaymentDate,
        st.Currency,
        sl.ExchangeRate,
        sl.Amount,
        sl.AmountBase,
        loc.LocationName,
        sb.BudgetYear,
        sb.BudgetQuarter,
        st.Status,
        sl.ReceiptNumber,                              -- the receipt behind the expense
        sl.ExpenseDate,
        apv.BankAccount,
        apv.PaymentReference,
        CAST(NULL AS decimal(18,2)),
        CAST(NULL AS decimal(18,2)),
        CAST(NULL AS decimal(18,2)),
        apv.PVId,
        st.SettlementId,
        adv.AdvanceId,
        CAST(NULL AS int),
        CAST(NULL AS int),
        adv.LocationId
    FROM dbo.AdvanceSettlementLines sl
    JOIN dbo.AdvanceSettlements st  ON st.SettlementId = sl.SettlementId
    JOIN dbo.Advances           adv ON adv.AdvanceId   = st.AdvanceId
    JOIN dbo.Users              req ON req.UserId      = adv.RequesterId
    LEFT JOIN dbo.PaymentVouchers apv ON apv.AdvanceId = adv.AdvanceId
                                     AND apv.Status NOT IN ('Rejected', 'Cancelled')
    LEFT JOIN dbo.Locations     loc ON loc.LocationId  = adv.LocationId
    LEFT JOIN dbo.SubBudgetLines sbl ON sbl.SubBudgetLineId = sl.SubBudgetLineId
    LEFT JOIN dbo.SubBudgets     sb  ON sb.SubBudgetId = sbl.SubBudgetId
    WHERE st.Status NOT IN ('Rejected', 'Cancelled')

    UNION ALL

    -- 3. Open commitments of issued purchase orders: the agreed value not yet on a payment voucher
    SELECT
        i.BudgetLineId,
        i.ItemId,
        'CMT',
        pr.DocNumber,
        po.DocNumber,
        CAST(NULL AS nvarchar(30)),
        CAST(NULL AS nvarchar(30)),
        CAST(NULL AS nvarchar(30)),
        CAST('PO' AS char(2)),
        CAST(NULL AS nvarchar(30)),
        sup.SupplierName,
        CASE WHEN sup.SupplierId IS NOT NULL THEN N'Supplier' END,
        i.ItemDescription,
        po.DocDate,
        CAST(NULL AS date),
        CAST(NULL AS date),
        b.Currency,
        b.ExchangeRate,
        o.OpenAmount,
        CAST(ROUND(o.OpenAmount * b.ExchangeRate, 2) AS decimal(18,2)),
        loc.LocationName,
        sb.BudgetYear,
        sb.BudgetQuarter,
        po.Status,
        CAST(NULL AS nvarchar(100)), CAST(NULL AS date), CAST(NULL AS nvarchar(100)), CAST(NULL AS nvarchar(100)),
        CAST(NULL AS decimal(18,2)), CAST(NULL AS decimal(18,2)), CAST(NULL AS decimal(18,2)),
        CAST(NULL AS int),
        CAST(NULL AS int),
        CAST(NULL AS int),
        pr.DocumentId,
        po.DocumentId,
        po.LocationId
    FROM dbo.PurchaseDocumentItems i
    JOIN dbo.PurchaseDocuments po ON po.DocumentId = i.DocumentId
    JOIN dbo.BudgetLines       b  ON b.BudgetLineId = i.BudgetLineId
    LEFT JOIN dbo.PurchaseDocuments pr ON pr.DocumentId = po.SourceDocumentId
    LEFT JOIN dbo.Suppliers    sup ON sup.SupplierId = po.SupplierId
    LEFT JOIN dbo.Locations    loc ON loc.LocationId = COALESCE(po.LocationId, pr.LocationId)
    LEFT JOIN dbo.SubBudgetLines sbl ON sbl.SubBudgetLineId = i.SubBudgetLineId
    LEFT JOIN dbo.SubBudgets   sb  ON sb.SubBudgetId = sbl.SubBudgetId
    CROSS APPLY (SELECT CAST(ROUND(i.Quantity * i.Frequency * ISNULL(i.AgreedUnitPrice, i.EstimatedUnitPrice), 2)
                             - ISNULL((SELECT SUM(pl.Amount)
                                       FROM dbo.PaymentVoucherLines pl
                                       JOIN dbo.PaymentVouchers v ON v.PVId = pl.PVId
                                       WHERE pl.ItemId = i.ItemId AND v.Status NOT IN ('Rejected', 'Cancelled')), 0)
                             AS decimal(18,2)) AS OpenAmount) o
    WHERE po.DocType = 'PO'
      AND po.Status IN ('Issued', 'PartiallyDelivered', 'Delivered', 'Invoiced')
      AND o.OpenAmount > 0

    UNION ALL

    -- 4. Open commitments of purchase requests:
    --    approved, not fully ordered (estimated value of the units not on an issued PO), or
    --    purchased as a direct purchase (actual value not yet on a payment voucher)
    SELECT
        i.BudgetLineId,
        i.ItemId,
        'CMT',
        pr.DocNumber,
        CAST(NULL AS nvarchar(30)),
        CAST(NULL AS nvarchar(30)),
        CAST(NULL AS nvarchar(30)),
        CAST(NULL AS nvarchar(30)),
        CAST(CASE WHEN pr.Status = 'Purchased' THEN 'DP' ELSE 'PR' END AS char(2)),
        CAST(NULL AS nvarchar(30)),
        sup.SupplierName,
        CASE WHEN sup.SupplierId IS NOT NULL THEN N'Supplier' END,
        i.ItemDescription,
        pr.DocDate,
        CAST(NULL AS date),
        CAST(NULL AS date),
        b.Currency,
        b.ExchangeRate,
        o.OpenAmount,
        CAST(ROUND(o.OpenAmount * b.ExchangeRate, 2) AS decimal(18,2)),
        loc.LocationName,
        sb.BudgetYear,
        sb.BudgetQuarter,
        pr.Status,
        CAST(NULL AS nvarchar(100)), CAST(NULL AS date), CAST(NULL AS nvarchar(100)), CAST(NULL AS nvarchar(100)),
        CAST(NULL AS decimal(18,2)), CAST(NULL AS decimal(18,2)), CAST(NULL AS decimal(18,2)),
        CAST(NULL AS int),
        CAST(NULL AS int),
        CAST(NULL AS int),
        pr.DocumentId,
        CAST(NULL AS int),
        pr.LocationId
    FROM dbo.PurchaseDocumentItems i
    JOIN dbo.PurchaseDocuments pr ON pr.DocumentId = i.DocumentId
    JOIN dbo.BudgetLines       b  ON b.BudgetLineId = i.BudgetLineId
    LEFT JOIN dbo.Suppliers    sup ON sup.SupplierId = COALESCE(i.ActualSupplierId, pr.SupplierId)
    LEFT JOIN dbo.Locations    loc ON loc.LocationId = pr.LocationId
    LEFT JOIN dbo.SubBudgetLines sbl ON sbl.SubBudgetLineId = i.SubBudgetLineId
    LEFT JOIN dbo.SubBudgets   sb  ON sb.SubBudgetId = sbl.SubBudgetId
    CROSS APPLY (SELECT i.Quantity * i.Frequency AS Units,
                        ISNULL((SELECT SUM(pi.Quantity * pi.Frequency)
                                FROM dbo.PurchaseDocumentItems pi
                                JOIN dbo.PurchaseDocuments pd ON pd.DocumentId = pi.DocumentId
                                WHERE pi.SourceItemId = i.ItemId
                                  AND pd.Status IN ('Issued', 'PartiallyDelivered', 'Delivered', 'Invoiced', 'Paid', 'Closed')), 0) AS Ordered,
                        ISNULL((SELECT SUM(pl.Amount)
                                FROM dbo.PaymentVoucherLines pl
                                JOIN dbo.PaymentVouchers v ON v.PVId = pl.PVId
                                WHERE pl.ItemId = i.ItemId AND v.Status NOT IN ('Rejected', 'Cancelled')), 0) AS OnVouchers) q
    CROSS APPLY (SELECT CAST(CASE
                    WHEN pr.Status = 'Approved'
                        THEN ROUND(q.Units * i.EstimatedUnitPrice, 2)
                           - ROUND(CASE WHEN q.Ordered < q.Units THEN q.Ordered ELSE q.Units END * i.EstimatedUnitPrice, 2)
                    WHEN i.ActualQuantity IS NOT NULL AND i.ActualUnitPrice IS NOT NULL
                        THEN ROUND(i.ActualQuantity * ISNULL(i.ActualFrequency, 1) * i.ActualUnitPrice, 2) - q.OnVouchers
                    ELSE 0 END AS decimal(18,2)) AS OpenAmount) o
    WHERE pr.DocType = 'PR'
      AND pr.Status IN ('Approved', 'Purchased')
      AND o.OpenAmount > 0
)
SELECT
    -- Budget (the "one" side)
    bl.BudgetLineId,
    prj.ProjectCode,
    prj.ProjectName,
    bl.BudgetCode,
    bl.BudgetGroup,
    bl.SubActivity,
    bl.Description        AS BudgetDescription,
    bl.Currency           AS BudgetCurrency,
    bl.ExchangeRate       AS BudgetExchangeRate,
    bl.ApprovedAmount,
    bl.CommittedAmount,
    bl.SpentAmount,
    bl.ApprovedAmount - bl.CommittedAmount - bl.SpentAmount AS RemainingAmount,

    -- Transaction (the "many" side)
    t.TxnSource,
    t.PRNumber,
    t.PONumber,
    t.PVNumber,
    t.SettlementNumber,
    t.AdvanceNumber,
    t.VoucherType,
    t.PaymentMethod,
    t.Payee,
    t.PayToType,
    t.TxnDescription,
    t.DocDate,
    t.PVDate,
    t.PayDate,
    t.Currency,
    t.ExchangeRate,
    t.Amount,
    t.AmountBase,
    t.LocationName,
    t.BudgetYear,
    t.BudgetQuarter,
    t.DocStatus,
    t.InvoiceNumber,
    t.InvoiceDate,
    t.BankAccount,
    t.PaymentReference,
    t.VoucherGross,
    t.VoucherTax,
    t.VoucherNet,

    -- Accounting: the journal entry made from the voucher or the settlement
    je.JEId,
    je.JENumber,
    je.EntryDate          AS JEDate,
    je.Status             AS JEStatus,
    dr.Accounts           AS DebitAccounts,
    cr.Accounts           AS CreditAccounts,

    -- 1 on the first row of each budget line, so budget totals can be taken once
    CASE WHEN ROW_NUMBER() OVER (
                  PARTITION BY bl.BudgetLineId
                  ORDER BY t.PayDate, t.TxnSource, t.LineId) = 1
         THEN 1 ELSE 0 END AS BudgetFirstRow,

    -- ids for the page: links, filters, attachments and the limit by office
    bl.ProjectId,
    t.LineId,
    t.PVId,
    t.SettlementId,
    t.AdvanceId,
    t.PRId,
    t.POId,
    t.OfficeId
FROM dbo.BudgetLines bl
JOIN dbo.Projects    prj ON prj.ProjectId = bl.ProjectId
LEFT JOIN Tx         t   ON t.BudgetLineId = bl.BudgetLineId
-- the live entry (a reversed one only when there is no other)
OUTER APPLY (SELECT TOP (1) x.JEId, x.JENumber, x.EntryDate, x.Status
             FROM (SELECT j.JEId, j.JENumber, j.EntryDate, j.Status FROM dbo.JournalEntries j
                   WHERE t.TxnSource = 'PV' AND j.PVId = t.PVId
                   UNION ALL
                   SELECT j.JEId, j.JENumber, j.EntryDate, j.Status FROM dbo.JournalEntries j
                   WHERE t.TxnSource = 'ADV' AND j.SettlementId = t.SettlementId) x
             ORDER BY CASE WHEN x.Status = 'Reversed' THEN 1 ELSE 0 END, x.JEId DESC) je
OUTER APPLY (SELECT STUFF((SELECT N'; ' + a.AccountCode + N' ' + a.AccountName
                           FROM dbo.JournalEntryLines l
                           JOIN dbo.ChartOfAccounts a ON a.AccountId = l.AccountId
                           WHERE l.JEId = je.JEId AND l.BudgetLineId = bl.BudgetLineId AND l.DebitAmount > 0
                           GROUP BY a.AccountCode, a.AccountName
                           ORDER BY a.AccountCode
                           FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, N'') AS Accounts) dr
OUTER APPLY (SELECT STUFF((SELECT N'; ' + a.AccountCode + N' ' + a.AccountName
                           FROM dbo.JournalEntryLines l
                           JOIN dbo.ChartOfAccounts a ON a.AccountId = l.AccountId
                           WHERE l.JEId = je.JEId AND l.CreditAmount > 0
                           GROUP BY a.AccountCode, a.AccountName
                           ORDER BY a.AccountCode
                           FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, N'') AS Accounts) cr;
GO

SELECT CASE WHEN COL_LENGTH(N'dbo.vBudgetTransactionReport', N'CreditAccounts') IS NOT NULL THEN N'SUCCESS' ELSE N'NOT COMPLETE' END AS Result;
GO
