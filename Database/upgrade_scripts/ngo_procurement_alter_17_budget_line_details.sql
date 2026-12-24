/* ============================================================
   Run this after ngo_procurement_alter_14_supplier_group_position.sql. It does not depend on alter_15 or alter_16.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Budget line details (all optional, used by the master budget upload from Excel):
     1) LocationId    : the location of the line (Locations)
     2) FundCode      : the donor's fund code
     3) Activity      : the activity the sub-activity belongs to
     4) UnitId        : unit of measure (Units)
     5) UnitQuantity  : number of units
     6) Duration      : how many times the units are needed (blank counts as 1)
     7) UnitCost      : cost of one unit
     8) Note          : free text

   Existing budget lines keep every value; the new columns start empty. No amount is changed.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.Units', N'U') IS NULL OR COL_LENGTH(N'dbo.Suppliers', N'SupplierGroup') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_14_supplier_group_position.sql (and the scripts before it) first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

IF COL_LENGTH(N'dbo.BudgetLines', N'LocationId') IS NULL
    ALTER TABLE dbo.BudgetLines ADD LocationId INT NULL CONSTRAINT FK_BL_Location FOREIGN KEY REFERENCES dbo.Locations (LocationId);
GO
IF COL_LENGTH(N'dbo.BudgetLines', N'FundCode') IS NULL
    ALTER TABLE dbo.BudgetLines ADD FundCode NVARCHAR(50) NULL;
GO
IF COL_LENGTH(N'dbo.BudgetLines', N'Activity') IS NULL
    ALTER TABLE dbo.BudgetLines ADD Activity NVARCHAR(300) NULL;
GO
IF COL_LENGTH(N'dbo.BudgetLines', N'UnitId') IS NULL
    ALTER TABLE dbo.BudgetLines ADD UnitId INT NULL CONSTRAINT FK_BL_Unit FOREIGN KEY REFERENCES dbo.Units (UnitId);
GO
IF COL_LENGTH(N'dbo.BudgetLines', N'UnitQuantity') IS NULL
    ALTER TABLE dbo.BudgetLines ADD UnitQuantity DECIMAL(18,3) NULL;
GO
IF COL_LENGTH(N'dbo.BudgetLines', N'Duration') IS NULL
    ALTER TABLE dbo.BudgetLines ADD Duration DECIMAL(9,2) NULL;
GO
IF COL_LENGTH(N'dbo.BudgetLines', N'UnitCost') IS NULL
    ALTER TABLE dbo.BudgetLines ADD UnitCost DECIMAL(18,2) NULL;
GO
IF COL_LENGTH(N'dbo.BudgetLines', N'Note') IS NULL
    ALTER TABLE dbo.BudgetLines ADD Note NVARCHAR(1000) NULL;
GO

IF OBJECT_ID(N'dbo.CK_BL_Details', N'C') IS NULL
    ALTER TABLE dbo.BudgetLines ADD CONSTRAINT CK_BL_Details CHECK
        ((UnitQuantity IS NULL OR UnitQuantity > 0) AND (Duration IS NULL OR Duration > 0) AND (UnitCost IS NULL OR UnitCost >= 0));
GO

SELECT N'Budget line details are ready.' AS Result,
       (SELECT COUNT(*) FROM dbo.BudgetLines) AS BudgetLines;
GO

SET NOEXEC OFF;
GO
