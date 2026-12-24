/* ============================================================
   Run this after ngo_procurement_alter_29_activity_plan_status.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Activity tracking, step 3: issues, risks and action points, with escalation.
   It is for REPORTING ONLY: it never changes accounts, budget amounts or documents.
   It only ADDS four new tables and page ticks. No existing row or column is changed or deleted.
   - ActivityIssues: an issue, risk or action point on a budget line, a budget group (the group path) or the whole project.
     The person who raises it gives it to their supervisor (CurrentHolderId), who accepts it and names an owner and a due date.
     Past its due date it is escalated to the next person up the project team (EscalationLevel).
   - ActivityIssueComments: the comments of an issue; a comment can change the status at the same time (StatusChangedTo).
     CreatedById NULL = written by the app (an automatic escalation).
   - ActivityIssueMentions: the people a comment asks to look (they get a notice in their Inbox).
   - IssueAttachments: files of an issue. (The Attachments table is not used: its rule CK_Attach_Owner allows only its
     existing owners, and changing that rule is not an addition.)
   Notices about issues go to the existing WorkflowNotices table with DocType 'IS' (alter_27), nothing new is needed there.
   The page tick of the new Issues page is inserted for the built-in roles when the issue table is created, so running the
   script again never brings back a tick an administrator removed.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.ActivityNotes', N'U') IS NULL OR OBJECT_ID(N'dbo.ProjectTeamMembers', N'U') IS NULL
   OR OBJECT_ID(N'dbo.WorkflowNotices', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_27, alter_28 and alter_29 first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------ issues, risks and action points
IF OBJECT_ID(N'dbo.ActivityIssues', N'U') IS NULL
BEGIN
    BEGIN TRAN;

    CREATE TABLE dbo.ActivityIssues (
        IssueId          INT IDENTITY(1,1) CONSTRAINT PK_ActivityIssues PRIMARY KEY,
        IssueNumber      NVARCHAR(20) NOT NULL CONSTRAINT UQ_ActivityIssues_Number UNIQUE,
        ProjectId        INT NOT NULL CONSTRAINT FK_ActivityIssues_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
        BudgetLineId     INT NULL CONSTRAINT FK_ActivityIssues_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
        BudgetGroup      NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityIssues_G1 DEFAULT N'',
        BudgetGroup2     NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityIssues_G2 DEFAULT N'',
        BudgetGroup3     NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityIssues_G3 DEFAULT N'',
        IssueType        VARCHAR(12) NOT NULL CONSTRAINT CK_ActivityIssues_Type CHECK (IssueType IN ('Issue','Risk','ActionPoint')),
        Category         VARCHAR(20) NOT NULL CONSTRAINT CK_ActivityIssues_Category CHECK (Category IN
                         ('ProcurementDelay','FinanceCash','AccessSecurity','PartnerCoordination','SuppliesStock','StaffingHR',
                          'DonorApproval','Community','Other')),
        Severity         VARCHAR(10) NOT NULL CONSTRAINT CK_ActivityIssues_Severity CHECK (Severity IN ('Low','Medium','High','Critical')),
        Likelihood       VARCHAR(10) NULL CONSTRAINT CK_ActivityIssues_Likelihood CHECK (Likelihood IN ('Low','Medium','High')),
        Title            NVARCHAR(200) NOT NULL,
        Description      NVARCHAR(4000) NULL,
        RaisedById       INT NOT NULL CONSTRAINT FK_ActivityIssues_RaisedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        RaisedAt         DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityIssues_RaisedAt DEFAULT SYSDATETIME(),
        OwnerUserId      INT NULL CONSTRAINT FK_ActivityIssues_Owner FOREIGN KEY REFERENCES dbo.Users (UserId),
        CurrentHolderId  INT NULL CONSTRAINT FK_ActivityIssues_Holder FOREIGN KEY REFERENCES dbo.Users (UserId),
        DueDate          DATE NULL,
        Status           VARCHAR(12) NOT NULL CONSTRAINT DF_ActivityIssues_Status DEFAULT 'Open'
                         CONSTRAINT CK_ActivityIssues_Status CHECK (Status IN
                         ('Open','Accepted','InProgress','Waiting','Escalated','Resolved','Closed','Reopened','WontFix')),
        EscalationLevel  INT NOT NULL CONSTRAINT DF_ActivityIssues_Level DEFAULT 0 CONSTRAINT CK_ActivityIssues_Level CHECK (EscalationLevel >= 0),
        Resolution       NVARCHAR(2000) NULL,
        ResolvedAt       DATETIME2(0) NULL,
        ResolvedById     INT NULL CONSTRAINT FK_ActivityIssues_ResolvedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        ClosedAt         DATETIME2(0) NULL,
        ClosedById       INT NULL CONSTRAINT FK_ActivityIssues_ClosedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
        RowVersion       ROWVERSION NOT NULL,
        CONSTRAINT CK_ActivityIssues_Title CHECK (LEN(LTRIM(RTRIM(Title))) > 0),
        CONSTRAINT CK_ActivityIssues_Target CHECK (BudgetLineId IS NULL OR (BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')),
        CONSTRAINT CK_ActivityIssues_RiskOnly CHECK (Likelihood IS NULL OR IssueType = 'Risk')
    );
    CREATE INDEX IX_ActivityIssues_Project ON dbo.ActivityIssues (ProjectId, Status);
    CREATE INDEX IX_ActivityIssues_Line ON dbo.ActivityIssues (BudgetLineId) WHERE BudgetLineId IS NOT NULL;
    CREATE INDEX IX_ActivityIssues_Holder ON dbo.ActivityIssues (CurrentHolderId, Status);
    CREATE INDEX IX_ActivityIssues_Owner ON dbo.ActivityIssues (OwnerUserId, Status);

    -- Page tick of the new Issues page (the same as Services/AppPages.cs). Who may act on an issue is decided by the issue itself
    -- (the person who raised it, its holder, its owner) and the project team.
    INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
    SELECT r.RoleId, N'issues', 1
    FROM (VALUES (N'Finance Officer'), (N'Project Manager'), (N'Budget Approver'), (N'Admin Manager'),
                 (N'Procurement Officer'), (N'Staff'), (N'Store Keeper')) AS v(RoleName)
    JOIN dbo.Roles r ON r.RoleName = v.RoleName
    WHERE NOT EXISTS (SELECT 1 FROM dbo.RolePageAccess a WHERE a.RoleId = r.RoleId AND a.PageKey = N'issues');

    COMMIT;
END
GO

IF OBJECT_ID(N'dbo.ActivityIssueComments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ActivityIssueComments (
        CommentId        INT IDENTITY(1,1) CONSTRAINT PK_ActivityIssueComments PRIMARY KEY,
        IssueId          INT NOT NULL CONSTRAINT FK_ActivityIssueComments_Issue FOREIGN KEY REFERENCES dbo.ActivityIssues (IssueId) ON DELETE CASCADE,
        Body             NVARCHAR(4000) NOT NULL,
        CreatedById      INT NULL CONSTRAINT FK_ActivityIssueComments_User FOREIGN KEY REFERENCES dbo.Users (UserId),   -- NULL = the app
        CreatedAt        DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityIssueComments_At DEFAULT SYSDATETIME(),
        StatusChangedTo  VARCHAR(12) NULL CONSTRAINT CK_ActivityIssueComments_Status CHECK (StatusChangedTo IN
                         ('Open','Accepted','InProgress','Waiting','Escalated','Resolved','Closed','Reopened','WontFix')),
        CONSTRAINT CK_ActivityIssueComments_Body CHECK (LEN(LTRIM(RTRIM(Body))) > 0)
    );
    CREATE INDEX IX_ActivityIssueComments_Issue ON dbo.ActivityIssueComments (IssueId, CreatedAt);
END
GO

IF OBJECT_ID(N'dbo.ActivityIssueMentions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ActivityIssueMentions (
        CommentId  INT NOT NULL CONSTRAINT FK_ActivityIssueMentions_Comment FOREIGN KEY REFERENCES dbo.ActivityIssueComments (CommentId) ON DELETE CASCADE,
        UserId     INT NOT NULL CONSTRAINT FK_ActivityIssueMentions_User FOREIGN KEY REFERENCES dbo.Users (UserId),
        CONSTRAINT PK_ActivityIssueMentions PRIMARY KEY (CommentId, UserId)
    );
    CREATE INDEX IX_ActivityIssueMentions_User ON dbo.ActivityIssueMentions (UserId);
END
GO

IF OBJECT_ID(N'dbo.IssueAttachments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.IssueAttachments (
        AttachmentId  INT IDENTITY(1,1) CONSTRAINT PK_IssueAttachments PRIMARY KEY,
        IssueId       INT NOT NULL CONSTRAINT FK_IssueAttachments_Issue FOREIGN KEY REFERENCES dbo.ActivityIssues (IssueId) ON DELETE CASCADE,
        FileName      NVARCHAR(260) NOT NULL,
        FilePath      NVARCHAR(500) NOT NULL,
        UploadedById  INT NOT NULL CONSTRAINT FK_IssueAttachments_User FOREIGN KEY REFERENCES dbo.Users (UserId),
        UploadedAt    DATETIME2(0) NOT NULL CONSTRAINT DF_IssueAttachments_At DEFAULT SYSDATETIME()
    );
    CREATE INDEX IX_IssueAttachments_Issue ON dbo.IssueAttachments (IssueId);
END
GO

SET NOEXEC OFF;
GO

-- Quick check: the new tables and the page ticks of the new page
SELECT (SELECT COUNT(*) FROM sys.tables WHERE name IN (N'ActivityIssues', N'ActivityIssueComments', N'ActivityIssueMentions', N'IssueAttachments')) AS NewTables,
       (SELECT COUNT(*) FROM dbo.RolePageAccess WHERE PageKey = N'issues') AS NewPageTicks;
GO
