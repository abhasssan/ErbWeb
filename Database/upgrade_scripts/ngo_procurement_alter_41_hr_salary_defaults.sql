USE ERB6;
SET XACT_ABORT ON;
GO
/* HR payroll defaults (alter_41): per-employee default salary split (project + budget line + percent/amount),
   shown as the default on a new timesheet. Safe to run twice. */
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.HrSalaryDefaults', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.HrSalaryDefaults
    (
        DefaultId        INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_HrSalaryDefaults PRIMARY KEY,
        UserId           INT NOT NULL,
        ProjectId        INT NOT NULL,
        BudgetLineId     INT NULL,
        SubBudgetLineId  INT NULL,
        Percentage       DECIMAL(9,2)  NOT NULL CONSTRAINT DF_HrSalaryDefaults_Pct DEFAULT (0),
        Amount           DECIMAL(18,2) NULL,
        UpdatedById      INT NULL,
        UpdatedAt        DATETIME2(0)  NOT NULL CONSTRAINT DF_HrSalaryDefaults_At DEFAULT (SYSDATETIME()),
        RowVersion       ROWVERSION,
        CONSTRAINT FK_HrSalaryDefaults_User   FOREIGN KEY (UserId)          REFERENCES dbo.Users(UserId),
        CONSTRAINT FK_HrSalaryDefaults_Proj   FOREIGN KEY (ProjectId)       REFERENCES dbo.Projects(ProjectId),
        CONSTRAINT FK_HrSalaryDefaults_Line   FOREIGN KEY (BudgetLineId)    REFERENCES dbo.BudgetLines(BudgetLineId),
        CONSTRAINT FK_HrSalaryDefaults_Sub    FOREIGN KEY (SubBudgetLineId) REFERENCES dbo.SubBudgetLines(SubBudgetLineId),
        CONSTRAINT FK_HrSalaryDefaults_By     FOREIGN KEY (UpdatedById)     REFERENCES dbo.Users(UserId),
        CONSTRAINT CK_HrSalaryDefaults_Pct    CHECK (Percentage >= 0 AND Percentage <= 100),
        CONSTRAINT CK_HrSalaryDefaults_Amount CHECK (Amount IS NULL OR Amount >= 0)
    );
    CREATE UNIQUE INDEX UX_HrSalaryDefaults_UserProject ON dbo.HrSalaryDefaults(UserId, ProjectId);
END
COMMIT TRANSACTION;
GO
IF OBJECT_ID(N'dbo.HrSalaryDefaults', N'U') IS NOT NULL PRINT 'SUCCESS';
ELSE PRINT 'NOT COMPLETE: HrSalaryDefaults';
GO
