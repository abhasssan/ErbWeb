/* ============================================================
   Run this after ngo_procurement_alter_35_tracked_lines.sql.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Permanent company budget. It is an ordinary project with an ordinary master budget, so its approved, committed, spent and
   available amounts work like any other budget. What is new:
     - the project COMPANY ("Company budget") in the base currency, with one budget line, SALARIES;
     - the one-row table CompanyBudget, which says which project is the company budget and which line takes salaries by default.
   The foreign keys from CompanyBudget stop SQL Server from deleting that project or that line, and the trigger on
   CompanyBudget stops anyone from removing the row or pointing it at another project.
   There is deliberately no trigger on Projects or BudgetLines: the application saves those tables with an OUTPUT clause,
   which SQL Server refuses on a table with a trigger for the same action.

   The approved amount of SALARIES starts at 0. Enter the real amount on the Master budget page.
   No existing row is changed. Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.Projects', N'U') IS NULL OR OBJECT_ID(N'dbo.BudgetLines', N'U') IS NULL
   OR NOT EXISTS (SELECT 1 FROM dbo.AccountingSettings)
BEGIN
    RAISERROR(N'Projects, BudgetLines or the AccountingSettings row is missing. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO
IF OBJECT_ID(N'dbo.CompanyBudget', N'U') IS NULL AND EXISTS (SELECT 1 FROM dbo.Projects WHERE ProjectCode = N'COMPANY')
BEGIN
    RAISERROR(N'A project with the code COMPANY already exists. Rename that project first, or change the code in this script. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

IF OBJECT_ID(N'dbo.CompanyBudget', N'U') IS NULL
    CREATE TABLE dbo.CompanyBudget (
        SettingId          TINYINT NOT NULL CONSTRAINT PK_CompanyBudget PRIMARY KEY
                           CONSTRAINT CK_CompanyBudget_OneRow CHECK (SettingId = 1),
        ProjectId          INT NOT NULL CONSTRAINT FK_CompanyBudget_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId),
        SalaryBudgetLineId INT NOT NULL,                    -- salaries go here when no other line is chosen
        CONSTRAINT FK_CompanyBudget_SalaryLine FOREIGN KEY (SalaryBudgetLineId, ProjectId)
            REFERENCES dbo.BudgetLines (BudgetLineId, ProjectId)     -- the line must belong to the company budget
    );
GO

IF NOT EXISTS (SELECT 1 FROM dbo.CompanyBudget)
BEGIN
    BEGIN TRANSACTION;
    DECLARE @base NCHAR(3) = (SELECT BaseCurrency FROM dbo.AccountingSettings);
    DECLARE @project INT, @line INT;

    INSERT INTO dbo.Projects (ProjectCode, ProjectName, Currency, ExchangeRate)
    VALUES (N'COMPANY', N'Company budget', @base, 1);
    SET @project = SCOPE_IDENTITY();

    INSERT INTO dbo.BudgetLines (ProjectId, BudgetCode, BudgetGroup, Description, ApprovedAmount, Currency, ExchangeRate, AccountId)
    VALUES (@project, N'SALARIES', N'Staff', N'Staff salaries not charged to a project', 0, @base, 1,
            (SELECT AccountId FROM dbo.ChartOfAccounts
             WHERE AccountCode = N'6100' AND AccountType = N'Expense' AND IsPostable = 1 AND IsActive = 1));
    SET @line = SCOPE_IDENTITY();

    INSERT INTO dbo.CompanyBudget (SettingId, ProjectId, SalaryBudgetLineId) VALUES (1, @project, @line);
    COMMIT TRANSACTION;
END
GO

CREATE OR ALTER TRIGGER dbo.TR_CompanyBudget_Protect ON dbo.CompanyBudget
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    -- the default salary line may change (inside the company budget); the row and its project may not
    IF EXISTS (SELECT 1 FROM deleted d LEFT JOIN inserted i ON i.SettingId = d.SettingId
               WHERE i.SettingId IS NULL OR i.ProjectId <> d.ProjectId)
    BEGIN
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW 50040, 'The company budget is permanent. It cannot be removed or moved to another project.', 1;
    END
END
GO

SELECT CASE WHEN c.SettingId IS NULL THEN N'NOT COMPLETE: the company budget row is missing.' ELSE N'Company budget is ready.' END AS Result,
       p.ProjectCode, p.ProjectName, p.Currency, b.BudgetCode, b.ApprovedAmount,
       ISNULL(a.AccountCode, N'none: choose an expense account on the Master budget page') AS ExpenseAccount
FROM (SELECT 1 AS One) x
LEFT JOIN dbo.CompanyBudget c ON c.SettingId = x.One
LEFT JOIN dbo.Projects p ON p.ProjectId = c.ProjectId
LEFT JOIN dbo.BudgetLines b ON b.BudgetLineId = c.SalaryBudgetLineId
LEFT JOIN dbo.ChartOfAccounts a ON a.AccountId = b.AccountId;
GO

SET NOEXEC OFF;
GO
