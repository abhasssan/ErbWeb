/* ============================================================
   Run this after ngo_procurement_alter_12_locations_access.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Office on journal lines and branch cash boxes:
     1) JournalEntryLines.LocationId       : the office of the line (blank = main office)
     2) PaymentAccounts.LocationId         : the branch whose cash box the account is (Cash only; blank = main office / shared)
     3) PaymentVouchers.CashLocationId     : whose cash paid a cash voucher (blank = main office)
     4) AdvanceSettlements.RefundCashLocationId : whose cash received a cash refund (blank = main office)

   Existing journal lines made from a voucher or a settlement (and their reversals) get the office of the
   source document. This is done ONLY when the column is first added. No amount is changed.

   The database normally refuses any change to the lines of a posted journal entry (trigger TR_JEL_Protect).
   To fill the new, empty office column, step 1 switches that one trigger off and on again inside a single
   transaction. The table stays locked until the end, and if anything fails, everything is rolled back,
   including the switch-off. Run the script when nobody is using the system. The last result shows the
   state of the trigger: it must say ON.
   Earlier cash payments stay in the accounts they were booked to.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.AccessSettings', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_12_locations_access.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

/* 1) Office of each journal line, filled once from the source document. One transaction: all or nothing. */
IF COL_LENGTH(N'dbo.JournalEntryLines', N'LocationId') IS NULL
BEGIN
    BEGIN TRANSACTION;

    EXEC (N'ALTER TABLE dbo.JournalEntryLines ADD LocationId INT NULL
            CONSTRAINT FK_JEL_Location FOREIGN KEY REFERENCES dbo.Locations (LocationId);');

    -- one-time fill of the new column only: the protection of posted lines is off just for the three updates below
    IF OBJECT_ID(N'dbo.TR_JEL_Protect', N'TR') IS NOT NULL
        EXEC (N'DISABLE TRIGGER dbo.TR_JEL_Protect ON dbo.JournalEntryLines;');

    -- entries made from a payment voucher (of an order, a direct purchase or an advance)
    EXEC (N'UPDATE l SET l.LocationId = COALESCE(d.LocationId, a.LocationId)
            FROM dbo.JournalEntryLines l
            JOIN dbo.JournalEntries j ON j.JEId = l.JEId
            JOIN dbo.PaymentVouchers v ON v.PVId = j.PVId
            LEFT JOIN dbo.PurchaseDocuments d ON d.DocumentId = v.DocumentId
            LEFT JOIN dbo.Advances a ON a.AdvanceId = v.AdvanceId;');

    -- entries made from an advance settlement
    EXEC (N'UPDATE l SET l.LocationId = a.LocationId
            FROM dbo.JournalEntryLines l
            JOIN dbo.JournalEntries j ON j.JEId = l.JEId
            JOIN dbo.AdvanceSettlements s ON s.SettlementId = j.SettlementId
            JOIN dbo.Advances a ON a.AdvanceId = s.AdvanceId;');

    -- reversals: the same office as the line they reverse
    EXEC (N'UPDATE rl SET rl.LocationId = ol.LocationId
            FROM dbo.JournalEntryLines rl
            JOIN dbo.JournalEntries r ON r.JEId = rl.JEId
            JOIN dbo.JournalEntryLines ol ON ol.JEId = r.ReversalOfJEId
                 AND ol.LineNumber = rl.LineNumber AND ol.AccountId = rl.AccountId;');

    IF OBJECT_ID(N'dbo.TR_JEL_Protect', N'TR') IS NOT NULL
        EXEC (N'ENABLE TRIGGER dbo.TR_JEL_Protect ON dbo.JournalEntryLines;');

    COMMIT TRANSACTION;
END
GO

/* 2) Cash boxes: a payment account row may belong to one branch */
IF COL_LENGTH(N'dbo.PaymentAccounts', N'LocationId') IS NULL
    ALTER TABLE dbo.PaymentAccounts ADD LocationId INT NULL
        CONSTRAINT FK_PaymentAccounts_Location FOREIGN KEY REFERENCES dbo.Locations (LocationId);
GO

IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_PaymentAccounts' AND parent_object_id = OBJECT_ID(N'dbo.PaymentAccounts'))
    ALTER TABLE dbo.PaymentAccounts DROP CONSTRAINT UQ_PaymentAccounts;
GO

-- one account per method, currency and office (SQL Server allows only one blank office per method and currency)
IF NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_PaymentAccounts_Office' AND parent_object_id = OBJECT_ID(N'dbo.PaymentAccounts'))
    ALTER TABLE dbo.PaymentAccounts ADD CONSTRAINT UQ_PaymentAccounts_Office UNIQUE (PaymentMethod, Currency, LocationId);
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_PaymentAccounts_OfficeCash' AND parent_object_id = OBJECT_ID(N'dbo.PaymentAccounts'))
    ALTER TABLE dbo.PaymentAccounts ADD CONSTRAINT CK_PaymentAccounts_OfficeCash CHECK (LocationId IS NULL OR PaymentMethod = N'Cash');
GO

/* 3) and 4) Whose cash was used */
IF COL_LENGTH(N'dbo.PaymentVouchers', N'CashLocationId') IS NULL
    ALTER TABLE dbo.PaymentVouchers ADD CashLocationId INT NULL
        CONSTRAINT FK_PV_CashLocation FOREIGN KEY REFERENCES dbo.Locations (LocationId);
GO

IF COL_LENGTH(N'dbo.AdvanceSettlements', N'RefundCashLocationId') IS NULL
    ALTER TABLE dbo.AdvanceSettlements ADD RefundCashLocationId INT NULL
        CONSTRAINT FK_SE_RefundCashLocation FOREIGN KEY REFERENCES dbo.Locations (LocationId);
GO

SELECT N'Office reports and branch cash boxes are ready. Add each branch cash account under Accounting settings.' AS Result,
       CASE WHEN EXISTS (SELECT 1 FROM sys.triggers WHERE name = N'TR_JEL_Protect' AND parent_id = OBJECT_ID(N'dbo.JournalEntryLines') AND is_disabled = 0)
            THEN N'ON' ELSE N'OFF - check before using the system' END AS PostedLineProtection;
GO

SET NOEXEC OFF;
GO
