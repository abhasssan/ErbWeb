/* ============================================================
   Run this after ngo_procurement_alter_13_office_cash.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Suppliers:
     1) Suppliers.SupplierGroup   : the group of the supplier (for example Stationery, Construction). Free text, optional.
     2) Suppliers.ContactPosition : the position (job title) of the contact person. Optional.

   Both columns start empty for existing suppliers. No other data is changed.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.Suppliers', N'U') IS NULL
BEGIN
    RAISERROR(N'The Suppliers table was not found. Check the database name in the USE line. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

IF COL_LENGTH(N'dbo.Suppliers', N'SupplierGroup') IS NULL
    ALTER TABLE dbo.Suppliers ADD SupplierGroup NVARCHAR(150) NULL;
GO

IF COL_LENGTH(N'dbo.Suppliers', N'ContactPosition') IS NULL
    ALTER TABLE dbo.Suppliers ADD ContactPosition NVARCHAR(150) NULL;
GO

SELECT N'Supplier group and contact position are ready.' AS Result,
       (SELECT COUNT(*) FROM dbo.Suppliers) AS Suppliers;
GO

SET NOEXEC OFF;
GO
