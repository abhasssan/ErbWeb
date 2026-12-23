/* ============================================================
   Run this after ngo_procurement_alter_17_budget_line_details.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   1) Saved column maps of the budget upload: users upload their own budget files and choose which file column fills each
      budget line column. A map can be saved by name and used again (new empty table BudgetImportFormats).
   2) Three levels of budget groups for reports: BudgetLines.BudgetGroup is level 1; BudgetGroup2 and BudgetGroup3 are
      levels 2 and 3, optional, and start empty.
   No existing data is changed.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF COL_LENGTH(N'dbo.BudgetLines', N'UnitCost') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_17_budget_line_details.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

IF COL_LENGTH(N'dbo.BudgetLines', N'BudgetGroup2') IS NULL
    ALTER TABLE dbo.BudgetLines ADD BudgetGroup2 NVARCHAR(150) NULL;
GO
IF COL_LENGTH(N'dbo.BudgetLines', N'BudgetGroup3') IS NULL
    ALTER TABLE dbo.BudgetLines ADD BudgetGroup3 NVARCHAR(150) NULL;
GO

IF OBJECT_ID(N'dbo.BudgetImportFormats', N'U') IS NULL
CREATE TABLE dbo.BudgetImportFormats (
    FormatId        INT IDENTITY(1,1) CONSTRAINT PK_BudgetImportFormats PRIMARY KEY,
    FormatName      NVARCHAR(100) NOT NULL,
    SheetName       NVARCHAR(100) NULL,                     -- NULL: the first visible sheet
    HeadingRow      INT NOT NULL CONSTRAINT DF_BudgetImportFormats_Row DEFAULT 1,
    ColumnMap       NVARCHAR(MAX) NOT NULL,                 -- JSON: budget line column -> heading in the file ("@F" = column F)
    UpdatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_BudgetImportFormats_At DEFAULT SYSDATETIME(),
    UpdatedById     INT NULL,                               -- the user who saved it last (no relation: a map outlives its user)
    CONSTRAINT UQ_BudgetImportFormats_Name UNIQUE (FormatName),
    CONSTRAINT CK_BudgetImportFormats_Row CHECK (HeadingRow BETWEEN 1 AND 1000)
);
GO

SELECT N'Saved column maps and group levels are ready.' AS Result, (SELECT COUNT(*) FROM dbo.BudgetImportFormats) AS SavedMaps;
GO

SET NOEXEC OFF;
GO
