/* ============================================================
   Budget transactions report (page /reports/budget-transactions): view vBudgetTransactionReport.

   Run it on an existing ERB6 database, and also once after ERB6_01_full_database.sql on a new database.
   IMPORTANT: the script works on the database named in the USE line below.
   Only creates or replaces one view. No table or data is changed. Safe to run twice.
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

  Sources:
    1. PV  = payment voucher lines against a PO or a direct purchase (PR)
    2. ADV = advance settlement lines (expenses booked against a budget line)
  Rejected and cancelled vouchers/settlements are excluded.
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
        pv.SourceType                                  AS VoucherType,   -- PO = purchase order, DP = direct purchase
        pv.PaymentMethod                               AS PaymentMethod,
        sup.SupplierName                               AS Payee,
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
        pv.PVId                                        AS PVId,
        CAST(NULL AS int)                              AS SettlementId,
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
        CAST('AD' AS char(2)),                         -- AD = advance
        apv.PaymentMethod,
        req.FullName,                                  -- payee = employee holding the advance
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
        apv.PVId,
        st.SettlementId,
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
    t.VoucherType,
    t.PaymentMethod,
    t.Payee,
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

    -- 1 on the first row of each budget line, so budget totals can be taken once
    CASE WHEN ROW_NUMBER() OVER (
                  PARTITION BY bl.BudgetLineId
                  ORDER BY t.PayDate, t.TxnSource, t.LineId) = 1
         THEN 1 ELSE 0 END AS BudgetFirstRow,

    -- ids for the page: links, filters and the limit by office
    bl.ProjectId,
    t.LineId,
    t.PVId,
    t.SettlementId,
    t.PRId,
    t.POId,
    t.OfficeId
FROM dbo.BudgetLines bl
JOIN dbo.Projects    prj ON prj.ProjectId = bl.ProjectId
LEFT JOIN Tx         t   ON t.BudgetLineId = bl.BudgetLineId;
GO

SELECT CASE WHEN OBJECT_ID(N'dbo.vBudgetTransactionReport', N'V') IS NOT NULL THEN N'SUCCESS' ELSE N'NOT COMPLETE' END AS Result;
GO
