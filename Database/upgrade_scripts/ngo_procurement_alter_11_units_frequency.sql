/* ============================================================
   Run this after ngo_procurement_alter_10_stock.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Units and frequency:
     1) Units table, with a starting list
     2) Purchase request / order items : UnitId, Frequency, ActualFrequency
     3) Advance settlement lines       : Unit, UnitId, Quantity, Frequency, UnitCost
     4) Stock items                    : UnitId
     5) Old unit names that match the list exactly are linked. The text itself is not changed.
        The names that do not match are listed at the end; link them on the Units page.
     6) vPurchaseOrderReceipts counts total units (quantity x frequency)

   Existing items get frequency 1, so their totals do not change.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.StockItems', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_10_stock.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------
-- 1) Units
-- ------------------------------------------------------------
IF OBJECT_ID(N'dbo.Units', N'U') IS NULL
CREATE TABLE dbo.Units (
    UnitId          INT IDENTITY(1,1) CONSTRAINT PK_Units PRIMARY KEY,
    UnitName        NVARCHAR(30) NOT NULL,                  -- 30: the size of StockItems.Unit
    IsActive        BIT NOT NULL CONSTRAINT DF_Units_Active DEFAULT 1,
    RowVersion      ROWVERSION NOT NULL,
    CONSTRAINT UQ_Units_Name UNIQUE (UnitName),
    CONSTRAINT CK_Units_Name CHECK (LEN(LTRIM(RTRIM(UnitName))) > 0)
);
GO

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

-- ------------------------------------------------------------
-- 2) Purchase request and order items
-- ------------------------------------------------------------
IF COL_LENGTH(N'dbo.PurchaseDocumentItems', N'UnitId') IS NULL
    ALTER TABLE dbo.PurchaseDocumentItems ADD UnitId INT NULL
        CONSTRAINT FK_PDI_Unit FOREIGN KEY REFERENCES dbo.Units (UnitId);
GO
IF COL_LENGTH(N'dbo.PurchaseDocumentItems', N'Frequency') IS NULL
    ALTER TABLE dbo.PurchaseDocumentItems ADD Frequency DECIMAL(9,2) NOT NULL CONSTRAINT DF_PDI_Frequency DEFAULT 1;
GO
IF COL_LENGTH(N'dbo.PurchaseDocumentItems', N'ActualFrequency') IS NULL
    ALTER TABLE dbo.PurchaseDocumentItems ADD ActualFrequency DECIMAL(9,2) NULL;
GO
UPDATE dbo.PurchaseDocumentItems SET ActualFrequency = 1 WHERE ActualQuantity IS NOT NULL AND ActualFrequency IS NULL;
GO
-- quantity x frequency must have at most 3 decimals: receipts and vouchers record total units with 3 decimals
IF OBJECT_ID(N'dbo.CK_PDI_Frequency', N'C') IS NULL
    ALTER TABLE dbo.PurchaseDocumentItems ADD CONSTRAINT CK_PDI_Frequency
        CHECK (Frequency > 0 AND Quantity * Frequency = ROUND(Quantity * Frequency, 3));
GO
IF OBJECT_ID(N'dbo.CK_PDI_ActualFrequency', N'C') IS NULL
    ALTER TABLE dbo.PurchaseDocumentItems ADD CONSTRAINT CK_PDI_ActualFrequency
        CHECK (ActualFrequency IS NULL OR ActualFrequency > 0);
GO

-- the computed totals now include the frequency
IF NOT EXISTS (SELECT 1 FROM sys.computed_columns
               WHERE object_id = OBJECT_ID(N'dbo.PurchaseDocumentItems') AND name = N'EstimatedTotal' AND definition LIKE N'%Frequency%')
BEGIN
    IF COL_LENGTH(N'dbo.PurchaseDocumentItems', N'EstimatedTotal') IS NOT NULL
        ALTER TABLE dbo.PurchaseDocumentItems DROP COLUMN EstimatedTotal;
    ALTER TABLE dbo.PurchaseDocumentItems ADD EstimatedTotal AS
        CAST(ROUND(Quantity * Frequency * EstimatedUnitPrice, 2) AS DECIMAL(18,2)) PERSISTED;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.computed_columns
               WHERE object_id = OBJECT_ID(N'dbo.PurchaseDocumentItems') AND name = N'ActualTotal' AND definition LIKE N'%ActualFrequency%')
BEGIN
    IF COL_LENGTH(N'dbo.PurchaseDocumentItems', N'ActualTotal') IS NOT NULL
        ALTER TABLE dbo.PurchaseDocumentItems DROP COLUMN ActualTotal;
    ALTER TABLE dbo.PurchaseDocumentItems ADD ActualTotal AS
        CAST(ROUND(ActualQuantity * ISNULL(ActualFrequency, 1) * ActualUnitPrice, 2) AS DECIMAL(18,2)) PERSISTED;
END
GO

-- ------------------------------------------------------------
-- 3) Advance settlement lines (older lines keep only their amount)
-- ------------------------------------------------------------
IF COL_LENGTH(N'dbo.AdvanceSettlementLines', N'UnitId') IS NULL
    ALTER TABLE dbo.AdvanceSettlementLines ADD UnitId INT NULL
        CONSTRAINT FK_ASL_Unit FOREIGN KEY REFERENCES dbo.Units (UnitId);
GO
IF COL_LENGTH(N'dbo.AdvanceSettlementLines', N'Unit') IS NULL
    ALTER TABLE dbo.AdvanceSettlementLines ADD Unit NVARCHAR(30) NULL;
GO
IF COL_LENGTH(N'dbo.AdvanceSettlementLines', N'Quantity') IS NULL
    ALTER TABLE dbo.AdvanceSettlementLines ADD Quantity DECIMAL(18,3) NULL, Frequency DECIMAL(9,2) NULL, UnitCost DECIMAL(18,2) NULL;
GO
IF OBJECT_ID(N'dbo.CK_ASL_Units', N'C') IS NULL
    ALTER TABLE dbo.AdvanceSettlementLines ADD CONSTRAINT CK_ASL_Units CHECK (
        (Quantity IS NULL AND Frequency IS NULL AND UnitCost IS NULL)
     OR (Quantity IS NOT NULL AND Frequency IS NOT NULL AND UnitCost IS NOT NULL
         AND Quantity > 0 AND Frequency > 0 AND UnitCost > 0
         AND Quantity * Frequency = ROUND(Quantity * Frequency, 3)
         AND Amount = ROUND(Quantity * Frequency * UnitCost, 2)));
GO

-- ------------------------------------------------------------
-- 4) Stock items
-- ------------------------------------------------------------
IF COL_LENGTH(N'dbo.StockItems', N'UnitId') IS NULL
    ALTER TABLE dbo.StockItems ADD UnitId INT NULL
        CONSTRAINT FK_StockItems_Unit FOREIGN KEY REFERENCES dbo.Units (UnitId);
GO

-- ------------------------------------------------------------
-- 5) Link old unit names that match the list (spaces around the name and upper/lower case are ignored).
--    The saved text is not changed.
-- ------------------------------------------------------------
UPDATE i SET UnitId = u.UnitId
FROM dbo.PurchaseDocumentItems i
JOIN dbo.Units u ON u.UnitName = LTRIM(RTRIM(i.Unit))
WHERE i.UnitId IS NULL;
GO
UPDATE s SET UnitId = u.UnitId
FROM dbo.StockItems s
JOIN dbo.Units u ON u.UnitName = LTRIM(RTRIM(s.Unit))
WHERE s.UnitId IS NULL;
GO

-- ------------------------------------------------------------
-- 6) Ordered / received / paid per item. Quantities are total units: quantity x frequency.
--    A direct purchase counts what was bought.
-- ------------------------------------------------------------
CREATE OR ALTER VIEW dbo.vPurchaseOrderReceipts AS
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

-- ------------------------------------------------------------
-- Unit names that are not linked yet (link them on the Units page)
-- ------------------------------------------------------------
SELECT x.Source, x.UnitText, COUNT(*) AS Records
FROM (
    SELECT N'Request and order items' AS Source, LTRIM(RTRIM(Unit)) AS UnitText
    FROM dbo.PurchaseDocumentItems WHERE UnitId IS NULL AND LTRIM(RTRIM(ISNULL(Unit, N''))) <> N''
    UNION ALL
    SELECT N'Stock items', LTRIM(RTRIM(Unit))
    FROM dbo.StockItems WHERE UnitId IS NULL AND LTRIM(RTRIM(ISNULL(Unit, N''))) <> N''
) x
GROUP BY x.Source, x.UnitText
ORDER BY x.Source, x.UnitText;
GO

SET NOEXEC OFF;
GO
