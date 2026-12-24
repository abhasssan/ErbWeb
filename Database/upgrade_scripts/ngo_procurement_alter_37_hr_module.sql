/* ============================================================
   Run this after ngo_procurement_alter_36_company_budget.sql.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   HR module: settings, employee profiles and files, leave, promotions, monthly timesheets with daily hours, the split of each
   month's salary between budgets, and the salary charges made to budget lines.
   Name, email, role, office and active stay in Users. Nothing existing is changed.
   No foreign key deletes HR history when a user is deleted: a user with an HR profile is made inactive instead.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.CompanyBudget', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_36_company_budget.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------ Settings (one row)
IF OBJECT_ID(N'dbo.HrSettings', N'U') IS NULL
    CREATE TABLE dbo.HrSettings (
        SettingId              TINYINT NOT NULL CONSTRAINT PK_HrSettings PRIMARY KEY CONSTRAINT CK_HrSettings_OneRow CHECK (SettingId = 1),
        AnnualLeaveDays        DECIMAL(5,1) NOT NULL CONSTRAINT DF_HrSettings_Leave DEFAULT 21,
        WeekendDays            VARCHAR(60)  NOT NULL CONSTRAINT DF_HrSettings_Weekend DEFAULT 'Friday,Saturday',  -- English day names
        StandardMonthlyHours   DECIMAL(6,2) NOT NULL CONSTRAINT DF_HrSettings_Hours DEFAULT 160,
        WeeklyTolerancePercent DECIMAL(5,2) NOT NULL CONSTRAINT DF_HrSettings_Tolerance DEFAULT 5,
        UpdatedById            INT NULL CONSTRAINT FK_HrSettings_UpdatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        UpdatedAt              DATETIME2 NULL,
        RowVersion             ROWVERSION NOT NULL,
        CONSTRAINT CK_HrSettings_Values CHECK (AnnualLeaveDays >= 0 AND StandardMonthlyHours > 0 AND WeeklyTolerancePercent BETWEEN 0 AND 100)
    );
GO
INSERT INTO dbo.HrSettings (SettingId) SELECT 1 WHERE NOT EXISTS (SELECT 1 FROM dbo.HrSettings);
GO

-- ------------------------------------------------------------ Employees
IF OBJECT_ID(N'dbo.HrEmployeeProfiles', N'U') IS NULL
    CREATE TABLE dbo.HrEmployeeProfiles (
        UserId             INT NOT NULL CONSTRAINT PK_HrEmployeeProfiles PRIMARY KEY
                           CONSTRAINT FK_HrProfile_User FOREIGN KEY REFERENCES dbo.Users (UserId),
        EmployeeCode       NVARCHAR(20) NOT NULL CONSTRAINT UQ_HrProfile_Code UNIQUE,
        SupervisorUserId   INT NULL CONSTRAINT FK_HrProfile_Supervisor FOREIGN KEY REFERENCES dbo.Users (UserId),
                           -- leave and timesheets; activity reports use ProjectTeamMembers
        JobTitle           NVARCHAR(150) NULL,
        Department         NVARCHAR(150) NULL,
        Phone              NVARCHAR(50) NULL,
        NationalId         NVARCHAR(50) NULL,
        DateOfBirth        DATE NULL,
        Gender             NVARCHAR(10) NULL,
        HireDate           DATE NULL,
        EndDate            DATE NULL,                       -- last working day
        MonthlySalary      DECIMAL(18,2) NOT NULL CONSTRAINT DF_HrProfile_Salary DEFAULT 0,   -- 0 = not entered yet, or unpaid
        SalaryCurrency     NCHAR(3) NOT NULL,
        SalaryExchangeRate DECIMAL(18,6) NOT NULL CONSTRAINT DF_HrProfile_Rate DEFAULT 1,     -- base-currency units for 1 unit
        UpdatedById        INT NULL CONSTRAINT FK_HrProfile_UpdatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        UpdatedAt          DATETIME2 NULL,
        RowVersion         ROWVERSION NOT NULL,
        CONSTRAINT CK_HrProfile_Supervisor CHECK (SupervisorUserId IS NULL OR SupervisorUserId <> UserId),
        CONSTRAINT CK_HrProfile_Gender CHECK (Gender IS NULL OR Gender IN (N'Male', N'Female')),
        CONSTRAINT CK_HrProfile_Dates CHECK (EndDate IS NULL OR HireDate IS NULL OR EndDate >= HireDate),
        CONSTRAINT CK_HrProfile_Salary CHECK (MonthlySalary >= 0 AND SalaryExchangeRate > 0)
    );
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_HrProfile_Supervisor')
    CREATE INDEX IX_HrProfile_Supervisor ON dbo.HrEmployeeProfiles (SupervisorUserId);
GO

IF OBJECT_ID(N'dbo.HrEmployeeFiles', N'U') IS NULL
    CREATE TABLE dbo.HrEmployeeFiles (
        FileId       INT IDENTITY(1,1) CONSTRAINT PK_HrEmployeeFiles PRIMARY KEY,
        UserId       INT NOT NULL CONSTRAINT FK_HrFiles_Employee FOREIGN KEY REFERENCES dbo.HrEmployeeProfiles (UserId),
        Category     NVARCHAR(30) NOT NULL CONSTRAINT DF_HrFiles_Category DEFAULT N'Other',
        FileName     NVARCHAR(260) NOT NULL,
        FilePath     NVARCHAR(500) NOT NULL,
        ContentType  NVARCHAR(100) NULL,
        SizeBytes    BIGINT NOT NULL CONSTRAINT DF_HrFiles_Size DEFAULT 0,
        UploadedById INT NOT NULL CONSTRAINT FK_HrFiles_UploadedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        UploadedAt   DATETIME2 NOT NULL CONSTRAINT DF_HrFiles_At DEFAULT SYSDATETIME(),
        CONSTRAINT CK_HrFiles_Category CHECK (Category IN (N'Contract', N'ID', N'Certificate', N'CV', N'Medical', N'Other'))
    );
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_HrFiles_Employee')
    CREATE INDEX IX_HrFiles_Employee ON dbo.HrEmployeeFiles (UserId);
GO

-- ------------------------------------------------------------ Leave
IF OBJECT_ID(N'dbo.HrVacations', N'U') IS NULL
    CREATE TABLE dbo.HrVacations (
        VacationId      INT IDENTITY(1,1) CONSTRAINT PK_HrVacations PRIMARY KEY,
        UserId          INT NOT NULL CONSTRAINT FK_HrVac_Employee FOREIGN KEY REFERENCES dbo.HrEmployeeProfiles (UserId),
        LeaveType       VARCHAR(20) NOT NULL CONSTRAINT DF_HrVac_Type DEFAULT 'Annual',
        StartDate       DATE NOT NULL,
        EndDate         DATE NOT NULL,
        Days            DECIMAL(5,1) NOT NULL,                -- working days, weekend left out
        Reason          NVARCHAR(500) NULL,
        Status          VARCHAR(20) NOT NULL CONSTRAINT DF_HrVac_Status DEFAULT 'Pending',
        DecidedById     INT NULL CONSTRAINT FK_HrVac_DecidedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        DecidedAt       DATETIME2 NULL,
        DecisionComment NVARCHAR(500) NULL,
        CreatedById     INT NOT NULL CONSTRAINT FK_HrVac_CreatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        CreatedAt       DATETIME2 NOT NULL CONSTRAINT DF_HrVac_At DEFAULT SYSDATETIME(),
        RowVersion      ROWVERSION NOT NULL,
        CONSTRAINT CK_HrVac_Type CHECK (LeaveType IN ('Annual', 'Sick', 'Unpaid', 'Emergency', 'Maternity', 'Other')),
        CONSTRAINT CK_HrVac_Status CHECK (Status IN ('Pending', 'Approved', 'Rejected', 'Cancelled')),
        CONSTRAINT CK_HrVac_Days CHECK (Days > 0),
        -- one calendar year per request, so the yearly balance is always right
        CONSTRAINT CK_HrVac_Dates CHECK (EndDate >= StartDate AND YEAR(StartDate) = YEAR(EndDate)),
        CONSTRAINT CK_HrVac_Decided CHECK (Status NOT IN ('Approved', 'Rejected') OR (DecidedById IS NOT NULL AND DecidedAt IS NOT NULL)),
        CONSTRAINT CK_HrVac_NotOwn CHECK (DecidedById IS NULL OR DecidedById <> UserId),
        CONSTRAINT CK_HrVac_RejectReason CHECK (Status <> 'Rejected' OR LEN(LTRIM(RTRIM(ISNULL(DecisionComment, N'')))) > 0)
    );
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_HrVac_Employee')
    CREATE INDEX IX_HrVac_Employee ON dbo.HrVacations (UserId, StartDate);
GO

-- ------------------------------------------------------------ Promotions
IF OBJECT_ID(N'dbo.HrPromotions', N'U') IS NULL
    CREATE TABLE dbo.HrPromotions (
        PromotionId   INT IDENTITY(1,1) CONSTRAINT PK_HrPromotions PRIMARY KEY,
        UserId        INT NOT NULL CONSTRAINT FK_HrProm_Employee FOREIGN KEY REFERENCES dbo.HrEmployeeProfiles (UserId),
        EffectiveDate DATE NOT NULL,
        OldJobTitle   NVARCHAR(150) NULL,
        NewJobTitle   NVARCHAR(150) NULL,
        OldSalary     DECIMAL(18,2) NOT NULL,                 -- both in the profile's salary currency
        NewSalary     DECIMAL(18,2) NOT NULL,
        Reason        NVARCHAR(500) NULL,
        AppliedAt     DATETIME2 NULL,                         -- when the profile was changed; NULL = waiting for its date
        CreatedById   INT NOT NULL CONSTRAINT FK_HrProm_CreatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        CreatedAt     DATETIME2 NOT NULL CONSTRAINT DF_HrProm_At DEFAULT SYSDATETIME(),
        RowVersion    ROWVERSION NOT NULL,
        CONSTRAINT UQ_HrProm_Date UNIQUE (UserId, EffectiveDate),
        CONSTRAINT CK_HrProm_Salary CHECK (OldSalary >= 0 AND NewSalary > 0)
    );
GO

-- ------------------------------------------------------------ Timesheets
IF OBJECT_ID(N'dbo.TsTimesheets', N'U') IS NULL
    CREATE TABLE dbo.TsTimesheets (
        TimesheetId        INT IDENTITY(1,1) CONSTRAINT PK_TsTimesheets PRIMARY KEY,
        UserId             INT NOT NULL CONSTRAINT FK_Ts_Employee FOREIGN KEY REFERENCES dbo.HrEmployeeProfiles (UserId),
        [Year]             INT NOT NULL,
        [Month]            INT NOT NULL,
        SalarySnapshot     DECIMAL(18,2) NOT NULL,            -- the salary of that month; fixed when submitted
        SalaryCurrency     NCHAR(3) NOT NULL,
        SalaryExchangeRate DECIMAL(18,6) NOT NULL,
        Status             VARCHAR(20) NOT NULL CONSTRAINT DF_Ts_Status DEFAULT 'Draft',
        SubmittedAt        DATETIME2 NULL,
        DecidedById        INT NULL CONSTRAINT FK_Ts_DecidedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        DecidedAt          DATETIME2 NULL,
        RejectionComment   NVARCHAR(500) NULL,
        SignedFilePath     NVARCHAR(500) NULL,                -- scan of the signed sheet; Locked needs it
        CreatedAt          DATETIME2 NOT NULL CONSTRAINT DF_Ts_At DEFAULT SYSDATETIME(),
        UpdatedAt          DATETIME2 NULL,
        RowVersion         ROWVERSION NOT NULL,
        CONSTRAINT UQ_Ts_OnePerMonth UNIQUE (UserId, [Year], [Month]),
        CONSTRAINT CK_Ts_Period CHECK ([Year] BETWEEN 2000 AND 2100 AND [Month] BETWEEN 1 AND 12),
        CONSTRAINT CK_Ts_Salary CHECK (SalarySnapshot >= 0 AND SalaryExchangeRate > 0),
        CONSTRAINT CK_Ts_Status CHECK (Status IN ('Draft', 'Submitted', 'Approved', 'Rejected', 'Locked')),
        CONSTRAINT CK_Ts_Decided CHECK (Status NOT IN ('Approved', 'Rejected', 'Locked') OR (DecidedById IS NOT NULL AND DecidedAt IS NOT NULL)),
        CONSTRAINT CK_Ts_NotOwn CHECK (DecidedById IS NULL OR DecidedById <> UserId),
        CONSTRAINT CK_Ts_RejectReason CHECK (Status <> 'Rejected' OR LEN(LTRIM(RTRIM(ISNULL(RejectionComment, N'')))) > 0),
        CONSTRAINT CK_Ts_Locked CHECK (Status <> 'Locked' OR SignedFilePath IS NOT NULL)
    );
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Ts_Period')
    CREATE INDEX IX_Ts_Period ON dbo.TsTimesheets ([Year], [Month], Status);
GO

-- How the month's salary is split. The rows add up to SalarySnapshot; what is not given to a project goes to the company budget.
IF OBJECT_ID(N'dbo.TsAllocations', N'U') IS NULL
    CREATE TABLE dbo.TsAllocations (
        AllocationId    INT IDENTITY(1,1) CONSTRAINT PK_TsAllocations PRIMARY KEY,
        TimesheetId     INT NOT NULL CONSTRAINT FK_TsAlloc_Timesheet FOREIGN KEY REFERENCES dbo.TsTimesheets (TimesheetId) ON DELETE CASCADE,
        ProjectId       INT NOT NULL CONSTRAINT FK_TsAlloc_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId),
        BudgetLineId    INT NULL,                             -- may be chosen later, but the salary cannot be charged without it
        SubBudgetLineId INT NULL,
        Amount          DECIMAL(18,2) NOT NULL,               -- in the timesheet's salary currency
        Percentage      DECIMAL(7,2) NOT NULL,
        CONSTRAINT UQ_TsAlloc_Line UNIQUE (TimesheetId, ProjectId, BudgetLineId, SubBudgetLineId),
        CONSTRAINT CK_TsAlloc_Values CHECK (Amount >= 0 AND Percentage BETWEEN 0 AND 100),
        CONSTRAINT CK_TsAlloc_Sub CHECK (SubBudgetLineId IS NULL OR BudgetLineId IS NOT NULL),
        CONSTRAINT FK_TsAlloc_BudgetLine FOREIGN KEY (BudgetLineId, ProjectId) REFERENCES dbo.BudgetLines (BudgetLineId, ProjectId),
        CONSTRAINT FK_TsAlloc_SubBudgetLine FOREIGN KEY (SubBudgetLineId, BudgetLineId) REFERENCES dbo.SubBudgetLines (SubBudgetLineId, BudgetLineId)
    );
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TsAlloc_BudgetLine')
    CREATE INDEX IX_TsAlloc_BudgetLine ON dbo.TsAllocations (BudgetLineId);
GO

IF OBJECT_ID(N'dbo.TsDailyEntries', N'U') IS NULL
    CREATE TABLE dbo.TsDailyEntries (
        EntryId     INT IDENTITY(1,1) CONSTRAINT PK_TsDailyEntries PRIMARY KEY,
        TimesheetId INT NOT NULL CONSTRAINT FK_TsEntry_Timesheet FOREIGN KEY REFERENCES dbo.TsTimesheets (TimesheetId) ON DELETE CASCADE,
        ProjectId   INT NOT NULL CONSTRAINT FK_TsEntry_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId),
        EntryDate   DATE NOT NULL,
        Hours       DECIMAL(5,2) NOT NULL,
        CONSTRAINT UQ_TsEntry_Day UNIQUE (TimesheetId, ProjectId, EntryDate),
        CONSTRAINT CK_TsEntry_Hours CHECK (Hours > 0 AND Hours <= 24)
    );
GO

-- ------------------------------------------------------------ Salary charges: what was really added to Spent on a budget line
IF OBJECT_ID(N'dbo.HrSalaryCharges', N'U') IS NULL
    CREATE TABLE dbo.HrSalaryCharges (
        ChargeId           INT IDENTITY(1,1) CONSTRAINT PK_HrSalaryCharges PRIMARY KEY,
        TimesheetId        INT NOT NULL CONSTRAINT FK_HrCharge_Timesheet FOREIGN KEY REFERENCES dbo.TsTimesheets (TimesheetId),
        ProjectId          INT NOT NULL,
        BudgetLineId       INT NOT NULL,
        SubBudgetLineId    INT NULL,
        Amount             DECIMAL(18,2) NOT NULL,            -- in the salary currency
        SalaryCurrency     NCHAR(3) NOT NULL,
        SalaryExchangeRate DECIMAL(18,6) NOT NULL,
        AmountBase         AS CAST(ROUND(Amount * SalaryExchangeRate, 2) AS DECIMAL(18,2)) PERSISTED,
        LineCurrency       NCHAR(3) NOT NULL,                 -- copied from the budget line when charged
        LineExchangeRate   DECIMAL(18,6) NOT NULL,
        LineAmount         DECIMAL(18,2) NOT NULL,            -- added to SpentAmount, in the line's currency
        PaymentDate        DATE NOT NULL,                     -- cash basis: the day the salary was paid
        ChargedById        INT NOT NULL CONSTRAINT FK_HrCharge_ChargedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        ChargedAt          DATETIME2 NOT NULL CONSTRAINT DF_HrCharge_At DEFAULT SYSDATETIME(),
        JEId               INT NULL CONSTRAINT FK_HrCharge_Journal FOREIGN KEY REFERENCES dbo.JournalEntries (JEId),
        ReversedById       INT NULL CONSTRAINT FK_HrCharge_ReversedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        ReversedAt         DATETIME2 NULL,
        ReversalReason     NVARCHAR(500) NULL,
        RowVersion         ROWVERSION NOT NULL,
        CONSTRAINT CK_HrCharge_Values CHECK (Amount > 0 AND LineAmount > 0 AND SalaryExchangeRate > 0 AND LineExchangeRate > 0),
        CONSTRAINT CK_HrCharge_Reversed CHECK (
            (ReversedAt IS NULL AND ReversedById IS NULL AND ReversalReason IS NULL)
         OR (ReversedAt IS NOT NULL AND ReversedById IS NOT NULL AND LEN(LTRIM(RTRIM(ISNULL(ReversalReason, N'')))) > 0)),
        CONSTRAINT FK_HrCharge_BudgetLine FOREIGN KEY (BudgetLineId, ProjectId) REFERENCES dbo.BudgetLines (BudgetLineId, ProjectId),
        CONSTRAINT FK_HrCharge_SubBudgetLine FOREIGN KEY (SubBudgetLineId, BudgetLineId) REFERENCES dbo.SubBudgetLines (SubBudgetLineId, BudgetLineId)
    );
GO
-- the same month's salary cannot be charged twice to a line; a reversed charge frees it
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_HrCharge_Live')
    CREATE UNIQUE INDEX UX_HrCharge_Live ON dbo.HrSalaryCharges (TimesheetId, BudgetLineId, SubBudgetLineId) WHERE ReversedAt IS NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_HrCharge_BudgetLine')
    CREATE INDEX IX_HrCharge_BudgetLine ON dbo.HrSalaryCharges (BudgetLineId);
GO

-- ------------------------------------------------------------ Reports
-- Approved leave by employee and year. Employees with no leave have no row: the page adds them.
CREATE OR ALTER VIEW dbo.vHrLeaveUsage AS
SELECT v.UserId, YEAR(v.StartDate) AS LeaveYear,
       SUM(CASE WHEN v.LeaveType = 'Annual' THEN v.Days ELSE 0 END) AS AnnualUsed,
       SUM(CASE WHEN v.LeaveType = 'Sick'   THEN v.Days ELSE 0 END) AS SickUsed,
       SUM(CASE WHEN v.LeaveType = 'Unpaid' THEN v.Days ELSE 0 END) AS UnpaidUsed,
       SUM(CASE WHEN v.LeaveType NOT IN ('Annual', 'Sick', 'Unpaid') THEN v.Days ELSE 0 END) AS OtherUsed
FROM dbo.HrVacations v
WHERE v.Status = 'Approved'
GROUP BY v.UserId, YEAR(v.StartDate);
GO

-- Salary cost by month, project and budget line, in the base currency. Approved and locked timesheets only.
CREATE OR ALTER VIEW dbo.vHrProjectSalaryCosts AS
SELECT t.[Year], t.[Month], a.ProjectId, a.BudgetLineId,
       COUNT(DISTINCT t.UserId) AS Employees,
       SUM(CAST(ROUND(a.Amount * t.SalaryExchangeRate, 2) AS DECIMAL(18,2))) AS AllocatedBase,
       SUM(ISNULL(c.ChargedBase, 0)) AS ChargedBase
FROM dbo.TsAllocations a
JOIN dbo.TsTimesheets t ON t.TimesheetId = a.TimesheetId
OUTER APPLY (SELECT SUM(x.AmountBase) AS ChargedBase FROM dbo.HrSalaryCharges x
             WHERE x.TimesheetId = a.TimesheetId AND x.BudgetLineId = a.BudgetLineId AND x.ReversedAt IS NULL
               AND (x.SubBudgetLineId = a.SubBudgetLineId OR (x.SubBudgetLineId IS NULL AND a.SubBudgetLineId IS NULL))) c
WHERE t.Status IN ('Approved', 'Locked')
GROUP BY t.[Year], t.[Month], a.ProjectId, a.BudgetLineId;
GO

DECLARE @missing NVARCHAR(400) = N'';
SELECT @missing = @missing + N' ' + v.Name
FROM (VALUES (N'HrSettings'), (N'HrEmployeeProfiles'), (N'HrEmployeeFiles'), (N'HrVacations'), (N'HrPromotions'), (N'TsTimesheets'),
             (N'TsAllocations'), (N'TsDailyEntries'), (N'HrSalaryCharges'), (N'vHrLeaveUsage'), (N'vHrProjectSalaryCosts')) AS v(Name)
WHERE OBJECT_ID(N'dbo.' + v.Name) IS NULL;
SELECT CASE WHEN @missing = N'' THEN N'HR module tables are ready.' ELSE N'NOT COMPLETE, missing:' + @missing END AS Result,
       (SELECT COUNT(*) FROM dbo.HrEmployeeProfiles) AS EmployeeProfiles,
       (SELECT COUNT(*) FROM dbo.Users WHERE IsActive = 1) AS ActiveUsers;
GO

SET NOEXEC OFF;
GO
