/* ============================================================
   Run this after ngo_procurement_alter_38_hr_page_access.sql (and after alter_39 and alter_40 when they are used).

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Payroll: settings, pay rules with a start date, allowance and deduction types, amounts per employee, pay details (bank),
   payroll months, the pay sheet of each employee and month, and the part of a salary charge that is held back for tax and insurance.
   The lists and the pay rules come from the old payroll system. No employee data is copied.
   Overtime, arrears and the import of employees are left out on purpose.

   Corrected against the old system:
     - Cost of living and transport showed 2.5% in the list, while the calculation used 8.5%. There is one value now: 8.5%.
     - A standing order was never deducted (saved under one type, read from another). Every deduction type counts now.
     - Amounts of some types were never paid or deducted (meal, accommodation, hardship deduction, insurance for days). They exist
       here but are off: finance decides if they are taxed and turns them on.
   The pay rules must be checked by finance (Payroll settings page) before a month can be approved.
   Nothing existing is changed. Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.HrSalaryCharges', N'U') IS NULL OR OBJECT_ID(N'dbo.RolePageAccess', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_37_hr_module.sql and ngo_procurement_alter_38_hr_page_access.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------ Settings (one row)
IF OBJECT_ID(N'dbo.PayrollSettings', N'U') IS NULL
    CREATE TABLE dbo.PayrollSettings (
        SettingId         TINYINT NOT NULL CONSTRAINT PK_PayrollSettings PRIMARY KEY CONSTRAINT CK_PayrollSettings_OneRow CHECK (SettingId = 1),
        Currency          NCHAR(3) NOT NULL,                  -- of the default amounts and of the month's exchange rate
        -- proposed for the first payroll month; later months propose the values of the month before
        StartExchangeRate DECIMAL(18,6) NOT NULL,             -- base-currency units for 1 unit
        StartNissab       DECIMAL(18,2) NOT NULL,             -- base currency
        StartBasicNeeds   DECIMAL(18,2) NOT NULL,             -- base currency
        PayableAccountId  INT NULL CONSTRAINT FK_PayrollSettings_Payable FOREIGN KEY REFERENCES dbo.ChartOfAccounts (AccountId),
                          -- tax, zakat, insurance and other deductions that still have to be paid
        UpdatedById       INT NULL CONSTRAINT FK_PayrollSettings_UpdatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        UpdatedAt         DATETIME2 NULL,
        RowVersion        ROWVERSION NOT NULL,
        CONSTRAINT CK_PayrollSettings_Values CHECK (StartExchangeRate > 0 AND StartNissab >= 0 AND StartBasicNeeds >= 0)
    );
GO
INSERT INTO dbo.PayrollSettings (SettingId, Currency, StartExchangeRate, StartNissab, StartBasicNeeds, PayableAccountId)
SELECT 1, N'USD', 3585, 2975000, 885000,
       (SELECT AccountId FROM dbo.ChartOfAccounts WHERE AccountCode = N'2140' AND AccountType = N'Liability' AND IsPostable = 1 AND IsActive = 1)
       -- 2140 Social Insurance and Payroll Taxes Payable in the starter chart; choose another one on the Payroll settings page
WHERE NOT EXISTS (SELECT 1 FROM dbo.PayrollSettings);
GO

-- ------------------------------------------------------------ Pay rules, valid from a month
IF OBJECT_ID(N'dbo.PayrollRules', N'U') IS NULL
    CREATE TABLE dbo.PayrollRules (
        RuleId              INT IDENTITY(1,1) CONSTRAINT PK_PayrollRules PRIMARY KEY,
        EffectiveFrom       DATE NOT NULL CONSTRAINT UQ_PayrollRules_From UNIQUE,      -- first day of a month
        CostOfLivingPercent DECIMAL(7,4) NOT NULL,            -- part of the gross salary
        TransportPercent    DECIMAL(7,4) NOT NULL,            -- part of the gross salary
        EmployeeNsiPercent  DECIMAL(7,4) NOT NULL,            -- social insurance, of the gross salary
        EmployerNsiPercent  DECIMAL(7,4) NOT NULL,
        TaxPercent          DECIMAL(7,4) NOT NULL,            -- of basic salary less insurance less the exempt amount
        TaxExemptAmount     DECIMAL(18,2) NOT NULL,           -- base currency, per month
        TaxFixedAmount      DECIMAL(18,2) NOT NULL,           -- base currency, per month: added to the tax
        AllowanceTaxPercent DECIMAL(7,4) NOT NULL,            -- of the taxed allowances
        ZakatPercent        DECIMAL(7,4) NOT NULL,            -- of gross less basic needs, when that reaches the nissab
        CheckedById         INT NULL CONSTRAINT FK_PayrollRules_CheckedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        CheckedAt           DATETIME2 NULL,                   -- finance checked the values; a month cannot be approved before
        UpdatedById         INT NULL CONSTRAINT FK_PayrollRules_UpdatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        UpdatedAt           DATETIME2 NULL,
        RowVersion          ROWVERSION NOT NULL,
        CONSTRAINT CK_PayrollRules_From CHECK (DAY(EffectiveFrom) = 1),
        CONSTRAINT CK_PayrollRules_Checked CHECK ((CheckedById IS NULL AND CheckedAt IS NULL) OR (CheckedById IS NOT NULL AND CheckedAt IS NOT NULL)),
        CONSTRAINT CK_PayrollRules_Values CHECK (
            CostOfLivingPercent >= 0 AND TransportPercent >= 0 AND CostOfLivingPercent + TransportPercent <= 100
            AND EmployeeNsiPercent BETWEEN 0 AND 100 AND EmployerNsiPercent BETWEEN 0 AND 100 AND TaxPercent BETWEEN 0 AND 100
            AND AllowanceTaxPercent BETWEEN 0 AND 100 AND ZakatPercent BETWEEN 0 AND 100 AND TaxExemptAmount >= 0 AND TaxFixedAmount >= 0)
    );
GO
INSERT INTO dbo.PayrollRules (EffectiveFrom, CostOfLivingPercent, TransportPercent, EmployeeNsiPercent, EmployerNsiPercent, TaxPercent, TaxExemptAmount,
                              TaxFixedAmount, AllowanceTaxPercent, ZakatPercent)
SELECT '20260101', 8.5, 8.5, 8, 17, 20, 100000, 7500, 5, 2.5 WHERE NOT EXISTS (SELECT 1 FROM dbo.PayrollRules);
GO

-- ------------------------------------------------------------ Allowance and deduction types
IF OBJECT_ID(N'dbo.PayrollItems', N'U') IS NULL
    CREATE TABLE dbo.PayrollItems (
        ItemId        INT IDENTITY(1,1) CONSTRAINT PK_PayrollItems PRIMARY KEY,
        Kind          VARCHAR(10) NOT NULL,                   -- Allowance or Deduction
        Name          NVARCHAR(100) NOT NULL,
        NameAr        NVARCHAR(100) NULL,
        DefaultAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_PayrollItems_Amount DEFAULT 0,   -- in the payroll currency, per month
        IsForAll      BIT NOT NULL CONSTRAINT DF_PayrollItems_All DEFAULT 0,        -- everybody gets the default amount unless they have their own
        IsTaxed       BIT NOT NULL CONSTRAINT DF_PayrollItems_Taxed DEFAULT 0,      -- allowances: the allowance tax applies
        IsProrated    BIT NOT NULL CONSTRAINT DF_PayrollItems_Prorated DEFAULT 0,   -- less in a month with fewer paid days
        IsTax         BIT NOT NULL CONSTRAINT DF_PayrollItems_Tax DEFAULT 0,        -- deductions: a tax, shown with the taxes
        ReducesCost   BIT NOT NULL CONSTRAINT DF_PayrollItems_Cost DEFAULT 0,       -- deductions: corrects the pay, so the projects pay less too
        IsActive      BIT NOT NULL CONSTRAINT DF_PayrollItems_Active DEFAULT 1,
        SortOrder     INT NOT NULL CONSTRAINT DF_PayrollItems_Sort DEFAULT 100,
        OldId         INT NULL,                               -- the number in the old payroll system
        UpdatedById   INT NULL CONSTRAINT FK_PayrollItems_UpdatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        UpdatedAt     DATETIME2 NULL,
        RowVersion    ROWVERSION NOT NULL,
        CONSTRAINT UQ_PayrollItems_Name UNIQUE (Kind, Name),
        CONSTRAINT CK_PayrollItems_Kind CHECK (Kind IN ('Allowance', 'Deduction')),
        CONSTRAINT CK_PayrollItems_Flags CHECK ((Kind = 'Allowance' AND IsTax = 0 AND ReducesCost = 0) OR (Kind = 'Deduction' AND IsTaxed = 0)),
        CONSTRAINT CK_PayrollItems_Amount CHECK (DefaultAmount >= 0)
    );
GO
-- Cost of living, transport, income tax, the two insurances and zakat are worked out from the pay rules, so they are not types with amounts.
INSERT INTO dbo.PayrollItems (Kind, Name, NameAr, DefaultAmount, IsForAll, IsTaxed, IsProrated, IsTax, ReducesCost, IsActive, SortOrder, OldId)
SELECT v.Kind, v.Name, v.NameAr, v.Amount, v.ForAll, v.Taxed, v.Prorated, v.Tax, v.Cost, v.Active, v.Sort, v.OldId
FROM (VALUES
    ('Allowance', N'Medical allowance',            N'بدل علاج',            80, 1, 1, 0, 0, 0, 1,  10,   3),
    ('Allowance', N'Housing allowance',            N'بدل سكن',            120, 0, 1, 1, 0, 0, 1,  20,   4),
    ('Allowance', N'Hardship allowance',           N'بدل مشقة',             0, 0, 1, 1, 0, 0, 1,  30,   7),
    ('Allowance', N'Exceptional allowance',        N'بدل استثنائي',       120, 1, 1, 1, 0, 0, 1,  40,  12),
    ('Allowance', N'Airtime',                      N'رصيد اتصالات',         0, 1, 1, 0, 0, 0, 1,  50,  15),
    ('Allowance', N'Other allowance',              N'بدلات أخرى',           0, 0, 1, 0, 0, 0, 1,  60,  13),
    ('Allowance', N'Annual bonus',                 N'مكافأة سنوية',         0, 0, 0, 0, 0, 0, 1,  70,  11),
    ('Allowance', N'Direct allowance',             N'بدل مباشر',            0, 0, 0, 0, 0, 0, 1,  80,   8),
    ('Allowance', N'Meal allowance',               N'بدل وجبة',             0, 0, 1, 0, 0, 0, 0,  90,   5),
    ('Allowance', N'Accommodation',                N'بدل إقامة',            0, 0, 1, 0, 0, 0, 0, 100,   6),
    ('Deduction', N'Standing order',               N'أمر استقطاع دائم',     0, 0, 0, 0, 0, 0, 1, 210, 106),
    ('Deduction', N'Other deductions',             N'استقطاعات أخرى',       0, 0, 0, 0, 0, 0, 1, 220, 105),
    ('Deduction', N'Direct deduction',             N'استقطاع مباشر',        0, 0, 0, 0, 0, 1, 1, 230, 115),
    ('Deduction', N'Annual bonus tax',             N'ضريبة المكافأة السنوية', 0, 0, 0, 0, 1, 0, 1, 240, 108),
    ('Deduction', N'Hardship deduction',           N'استقطاع بدل المشقة',   0, 0, 0, 0, 0, 1, 0, 250, 113),
    ('Deduction', N'Insurance for days (8%)',      N'تأمين أيام 8%',        0, 0, 0, 0, 0, 0, 0, 260, 114)
) AS v (Kind, Name, NameAr, Amount, ForAll, Taxed, Prorated, Tax, Cost, Active, Sort, OldId)
WHERE NOT EXISTS (SELECT 1 FROM dbo.PayrollItems);
GO

-- ------------------------------------------------------------ Pay details of an employee (bank data: only roles that see salaries)
IF OBJECT_ID(N'dbo.PayrollEmployees', N'U') IS NULL
    CREATE TABLE dbo.PayrollEmployees (
        UserId        INT NOT NULL CONSTRAINT PK_PayrollEmployees PRIMARY KEY
                      CONSTRAINT FK_PayrollEmp_Employee FOREIGN KEY REFERENCES dbo.HrEmployeeProfiles (UserId),
        StaffGroup    VARCHAR(20) NOT NULL CONSTRAINT DF_PayrollEmp_Group DEFAULT 'Programme',
        OnPayroll     BIT NOT NULL CONSTRAINT DF_PayrollEmp_On DEFAULT 1,
        HasInsurance  BIT NOT NULL CONSTRAINT DF_PayrollEmp_Nsi DEFAULT 1,
        PaysZakat     BIT NOT NULL CONSTRAINT DF_PayrollEmp_Zakat DEFAULT 0,
        BankName      NVARCHAR(100) NULL,
        BankBranch    NVARCHAR(100) NULL,
        BankAccount   NVARCHAR(50) NULL,
        AccountHolder NVARCHAR(150) NULL,                     -- when it is not the employee
        UpdatedById   INT NULL CONSTRAINT FK_PayrollEmp_UpdatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        UpdatedAt     DATETIME2 NULL,
        RowVersion    ROWVERSION NOT NULL,
        CONSTRAINT CK_PayrollEmp_Group CHECK (StaffGroup IN ('Programme', 'Service'))
    );
GO

-- ------------------------------------------------------------ Amounts per employee, in the employee's salary currency
-- A standing amount counts from its month until a later one replaces it (0 stops it). An amount for one month wins over it in that month.
IF OBJECT_ID(N'dbo.PayrollAmounts', N'U') IS NULL
    CREATE TABLE dbo.PayrollAmounts (
        AmountId    INT IDENTITY(1,1) CONSTRAINT PK_PayrollAmounts PRIMARY KEY,
        UserId      INT NOT NULL CONSTRAINT FK_PayrollAmount_Employee FOREIGN KEY REFERENCES dbo.HrEmployeeProfiles (UserId),
        ItemId      INT NOT NULL CONSTRAINT FK_PayrollAmount_Item FOREIGN KEY REFERENCES dbo.PayrollItems (ItemId),
        FromMonth   DATE NOT NULL,
        OneMonth    BIT NOT NULL CONSTRAINT DF_PayrollAmount_One DEFAULT 0,
        Amount      DECIMAL(18,2) NOT NULL,
        UpdatedById INT NOT NULL CONSTRAINT FK_PayrollAmount_UpdatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        UpdatedAt   DATETIME2 NOT NULL CONSTRAINT DF_PayrollAmount_At DEFAULT SYSDATETIME(),
        RowVersion  ROWVERSION NOT NULL,
        CONSTRAINT UQ_PayrollAmount UNIQUE (UserId, ItemId, FromMonth, OneMonth),
        CONSTRAINT CK_PayrollAmount_Values CHECK (Amount >= 0 AND DAY(FromMonth) = 1)
    );
GO

-- ------------------------------------------------------------ Payroll months
IF OBJECT_ID(N'dbo.PayrollMonths', N'U') IS NULL
    CREATE TABLE dbo.PayrollMonths (
        MonthId        INT IDENTITY(1,1) CONSTRAINT PK_PayrollMonths PRIMARY KEY,
        MonthStart     DATE NOT NULL CONSTRAINT UQ_PayrollMonths_Month UNIQUE,
        Currency       NCHAR(3) NOT NULL,
        ExchangeRate   DECIMAL(18,6) NOT NULL,                -- base-currency units for 1 unit
        Nissab         DECIMAL(18,2) NOT NULL,                -- base currency
        BasicNeeds     DECIMAL(18,2) NOT NULL,                -- base currency
        Status         VARCHAR(20) NOT NULL CONSTRAINT DF_PayrollMonths_Status DEFAULT 'Draft',
        CalculatedById INT NULL CONSTRAINT FK_PayrollMonths_CalculatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        CalculatedAt   DATETIME2 NULL,
        ApprovedById   INT NULL CONSTRAINT FK_PayrollMonths_ApprovedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        ApprovedAt     DATETIME2 NULL,
        ReopenedById   INT NULL CONSTRAINT FK_PayrollMonths_ReopenedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        ReopenedAt     DATETIME2 NULL,
        ReopenReason   NVARCHAR(500) NULL,
        CreatedById    INT NOT NULL CONSTRAINT FK_PayrollMonths_CreatedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        CreatedAt      DATETIME2 NOT NULL CONSTRAINT DF_PayrollMonths_At DEFAULT SYSDATETIME(),
        RowVersion     ROWVERSION NOT NULL,
        CONSTRAINT CK_PayrollMonths_Start CHECK (DAY(MonthStart) = 1),
        CONSTRAINT CK_PayrollMonths_Values CHECK (ExchangeRate > 0 AND Nissab >= 0 AND BasicNeeds >= 0),
        CONSTRAINT CK_PayrollMonths_Status CHECK (Status IN ('Draft', 'Calculated', 'Approved')),
        CONSTRAINT CK_PayrollMonths_Calculated CHECK (Status = 'Draft' OR (CalculatedById IS NOT NULL AND CalculatedAt IS NOT NULL)),
        CONSTRAINT CK_PayrollMonths_Approved CHECK ((Status = 'Approved' AND ApprovedById IS NOT NULL AND ApprovedAt IS NOT NULL)
                                                 OR (Status <> 'Approved' AND ApprovedById IS NULL AND ApprovedAt IS NULL)),
        CONSTRAINT CK_PayrollMonths_NotOwn CHECK (ApprovedById IS NULL OR ApprovedById <> CalculatedById)
    );
GO

-- ------------------------------------------------------------ Pay sheets: one per employee and month, a copy of everything it was worked out from
IF OBJECT_ID(N'dbo.PayrollSheets', N'U') IS NULL
    CREATE TABLE dbo.PayrollSheets (
        SheetId         INT IDENTITY(1,1) CONSTRAINT PK_PayrollSheets PRIMARY KEY,
        MonthId         INT NOT NULL CONSTRAINT FK_PayrollSheet_Month FOREIGN KEY REFERENCES dbo.PayrollMonths (MonthId) ON DELETE CASCADE,
        UserId          INT NOT NULL CONSTRAINT FK_PayrollSheet_Employee FOREIGN KEY REFERENCES dbo.HrEmployeeProfiles (UserId),
        EmployeeCode    NVARCHAR(20) NOT NULL,
        EmployeeName    NVARCHAR(200) NOT NULL,
        JobTitle        NVARCHAR(150) NULL,
        LocationId      INT NULL CONSTRAINT FK_PayrollSheet_Location FOREIGN KEY REFERENCES dbo.Locations (LocationId),
        StaffGroup      VARCHAR(20) NOT NULL,
        BankName        NVARCHAR(100) NULL,
        BankBranch      NVARCHAR(100) NULL,
        BankAccount     NVARCHAR(50) NULL,
        AccountHolder   NVARCHAR(150) NULL,
        Currency        NCHAR(3) NOT NULL,                    -- all amounts below are in this currency
        ExchangeRate    DECIMAL(18,6) NOT NULL,
        MonthlySalary   DECIMAL(18,2) NOT NULL,
        PaidDays        INT NOT NULL,                         -- of 30
        Gross           DECIMAL(18,2) NOT NULL,
        CostOfLiving    DECIMAL(18,2) NOT NULL,               -- inside gross
        Transport       DECIMAL(18,2) NOT NULL,               -- inside gross
        Basic           DECIMAL(18,2) NOT NULL,
        Allowances      DECIMAL(18,2) NOT NULL,
        EmployeeNsi     DECIMAL(18,2) NOT NULL,
        EmployerNsi     DECIMAL(18,2) NOT NULL,
        TaxableAmount   DECIMAL(18,2) NOT NULL,
        IncomeTax       DECIMAL(18,2) NOT NULL,
        AllowanceTax    DECIMAL(18,2) NOT NULL,
        OtherTax        DECIMAL(18,2) NOT NULL,
        Zakat           DECIMAL(18,2) NOT NULL,
        TaxToPay        DECIMAL(18,2) NOT NULL,               -- the taxes less zakat
        OtherDeductions DECIMAL(18,2) NOT NULL,
        TotalDeductions DECIMAL(18,2) NOT NULL,
        Net             DECIMAL(18,2) NOT NULL,
        Cost            DECIMAL(18,2) NOT NULL,               -- charged to the budgets
        CONSTRAINT UQ_PayrollSheet UNIQUE (MonthId, UserId),
        CONSTRAINT CK_PayrollSheet_Values CHECK (ExchangeRate > 0 AND PaidDays BETWEEN 0 AND 30 AND Gross >= 0 AND Allowances >= 0 AND TotalDeductions >= 0),
        CONSTRAINT CK_PayrollSheet_Net CHECK (Net = Gross + Allowances - TotalDeductions)
    );
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PayrollSheet_Employee')
    CREATE INDEX IX_PayrollSheet_Employee ON dbo.PayrollSheets (UserId);
GO

IF OBJECT_ID(N'dbo.PayrollSheetItems', N'U') IS NULL
    CREATE TABLE dbo.PayrollSheetItems (
        SheetItemId INT IDENTITY(1,1) CONSTRAINT PK_PayrollSheetItems PRIMARY KEY,
        SheetId     INT NOT NULL CONSTRAINT FK_PayrollSheetItem_Sheet FOREIGN KEY REFERENCES dbo.PayrollSheets (SheetId) ON DELETE CASCADE,
        ItemId      INT NOT NULL CONSTRAINT FK_PayrollSheetItem_Item FOREIGN KEY REFERENCES dbo.PayrollItems (ItemId),
        Kind        VARCHAR(10) NOT NULL CONSTRAINT CK_PayrollSheetItem_Kind CHECK (Kind IN ('Allowance', 'Deduction', 'Tax')),
        Name        NVARCHAR(100) NOT NULL,                   -- as it was called in that month
        Amount      DECIMAL(18,2) NOT NULL,
        CONSTRAINT UQ_PayrollSheetItem UNIQUE (SheetId, ItemId),
        CONSTRAINT CK_PayrollSheetItem_Amount CHECK (Amount > 0)
    );
GO

-- ------------------------------------------------------------ A salary charge that was made from a payroll month
-- The charge holds the full cost; HeldBack is the part not paid to the employee (tax, zakat, insurance, other deductions).
IF OBJECT_ID(N'dbo.PayrollCharges', N'U') IS NULL
    CREATE TABLE dbo.PayrollCharges (
        ChargeId INT NOT NULL CONSTRAINT PK_PayrollCharges PRIMARY KEY
                 CONSTRAINT FK_PayrollCharge_Charge FOREIGN KEY REFERENCES dbo.HrSalaryCharges (ChargeId),
        MonthId  INT NOT NULL CONSTRAINT FK_PayrollCharge_Month FOREIGN KEY REFERENCES dbo.PayrollMonths (MonthId),
        HeldBack DECIMAL(18,2) NOT NULL CONSTRAINT CK_PayrollCharge_HeldBack CHECK (HeldBack >= 0)
    );
GO

-- ------------------------------------------------------------ First page ticks (the keys are in AppPages.cs). Only the first time.
IF NOT EXISTS (SELECT 1 FROM dbo.RolePageAccess WHERE PageKey LIKE N'hr-pay%')
    INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
    SELECT r.RoleId, t.PageKey, t.CanEdit
    FROM (VALUES
        (N'hr-payroll',          N'Finance Officer', 1), (N'hr-payroll', N'Admin Manager', 0),
        (N'hr-payroll-approve',  N'Admin Manager', 0),                       -- a tick: may approve and reopen a payroll month
        (N'hr-payroll-settings', N'Finance Officer', 1), (N'hr-payroll-settings', N'Admin Manager', 0),
        (N'hr-payslips', N'Staff', 0), (N'hr-payslips', N'Store Keeper', 0), (N'hr-payslips', N'Procurement Officer', 0),
        (N'hr-payslips', N'Budget Approver', 0), (N'hr-payslips', N'Project Manager', 0), (N'hr-payslips', N'Finance Officer', 0), (N'hr-payslips', N'Admin Manager', 0)
    ) AS t (PageKey, RoleName, CanEdit)
    JOIN dbo.Roles r ON r.RoleName = t.RoleName;
GO

DECLARE @missing NVARCHAR(400) = N'';
SELECT @missing = @missing + N' ' + v.Name
FROM (VALUES (N'PayrollSettings'), (N'PayrollRules'), (N'PayrollItems'), (N'PayrollEmployees'), (N'PayrollAmounts'), (N'PayrollMonths'),
             (N'PayrollSheets'), (N'PayrollSheetItems'), (N'PayrollCharges')) AS v(Name)
WHERE OBJECT_ID(N'dbo.' + v.Name) IS NULL;
SELECT CASE WHEN @missing = N'' THEN N'Payroll tables are ready.' ELSE N'NOT COMPLETE, missing:' + @missing END AS Result,
       (SELECT COUNT(*) FROM dbo.PayrollItems) AS PayTypes,
       (SELECT COUNT(*) FROM dbo.PayrollRules) AS PayRules,
       (SELECT COUNT(*) FROM dbo.RolePageAccess WHERE PageKey LIKE N'hr-pay%') AS PageTicks;
GO

SET NOEXEC OFF;
GO
