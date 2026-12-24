/* ============================================================
   ngo_procurement_alter_40_main_office_requests.sql

   1. "Ask the project manager": the holder of an issue passes it to a project manager of the project with a note. The issue gets
      the new status WithPM ("With project manager"); the project manager accepts it as usual. Never automatic.
      The status rules of ActivityIssues and ActivityIssueComments get the value WithPM.
   2. Requests to main office: a project manager of a project (or the System Administrator, as a backup) writes a NEW request to a
      main office person (finance, admin, HR ...). Nothing is copied from an issue: the request has its own title, problem, what is
      needed, priority, needed-by date, files and voice notes. The issue it came from (SourceIssueId) is only shown to the project
      managers of the project and the administrator; the person who receives the request cannot open that issue.
        MainOfficeRequests          the request (Open, Answered, Closed, Reopened)
        MainOfficeRequestMessages   replies, answers, reassignments, closing and reopening, with their text
        MainOfficeRequestFiles      files and voice notes of a request or of a reply
   3. Page ticks (Roles page): "Main office requests" (main-office-requests: Edit for Project Manager, View for Finance Officer and
      Admin Manager) and "Main office requests: receive" (main-office-requests-receive: Finance Officer and Admin Manager).
      Set the first time only: ticks changed later on the Roles page are kept when the script runs again.

   Nothing else changes: no purchasing, budget, voucher, journal or account table is touched, and no existing row is changed
   (issues keep their status; only the list of allowed statuses grows).

   Needs alter_26 (page ticks), alter_27 (notices) and alter_30 (issues). Run after alter_39.
   Relations (foreign keys) added: 12.
   Take a backup first. Safe to run twice.
   A new database made with ERB6_01_full_database.sql already has all of this: do not run this script on it.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.RolePageAccess', N'U') IS NULL OR OBJECT_ID(N'dbo.WorkflowNotices', N'U') IS NULL OR OBJECT_ID(N'dbo.ActivityIssues', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_26, alter_27 and alter_30 first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------ 1. the status WithPM
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_ActivityIssues_Status' AND definition NOT LIKE N'%WithPM%')
    ALTER TABLE dbo.ActivityIssues DROP CONSTRAINT CK_ActivityIssues_Status;
GO
IF OBJECT_ID(N'dbo.CK_ActivityIssues_Status', N'C') IS NULL
    ALTER TABLE dbo.ActivityIssues ADD CONSTRAINT CK_ActivityIssues_Status CHECK (Status IN
        ('Open','Accepted','InProgress','Waiting','Escalated','WithPM','Resolved','Closed','Reopened','WontFix'));
GO
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_ActivityIssueComments_Status' AND definition NOT LIKE N'%WithPM%')
    ALTER TABLE dbo.ActivityIssueComments DROP CONSTRAINT CK_ActivityIssueComments_Status;
GO
IF OBJECT_ID(N'dbo.CK_ActivityIssueComments_Status', N'C') IS NULL
    ALTER TABLE dbo.ActivityIssueComments ADD CONSTRAINT CK_ActivityIssueComments_Status CHECK (StatusChangedTo IN
        ('Open','Accepted','InProgress','Waiting','Escalated','WithPM','Resolved','Closed','Reopened','WontFix'));
GO

-- ------------------------------------------------------------ 3. page ticks, the first time only (before the tables exist)
BEGIN TRAN;
IF OBJECT_ID(N'dbo.MainOfficeRequests', N'U') IS NULL
BEGIN
    INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
    SELECT r.RoleId, v.PageKey, v.CanEdit
    FROM (VALUES (N'Project Manager', N'main-office-requests', 1),
                 (N'Finance Officer', N'main-office-requests', 0),
                 (N'Admin Manager',   N'main-office-requests', 0),
                 (N'Finance Officer', N'main-office-requests-receive', 0),
                 (N'Admin Manager',   N'main-office-requests-receive', 0)) AS v(RoleName, PageKey, CanEdit)
    JOIN dbo.Roles r ON r.RoleName = v.RoleName
    WHERE NOT EXISTS (SELECT 1 FROM dbo.RolePageAccess a WHERE a.RoleId = r.RoleId AND a.PageKey = v.PageKey);
END
COMMIT;
GO

-- ------------------------------------------------------------ 2. the tables
IF OBJECT_ID(N'dbo.MainOfficeRequests', N'U') IS NULL
CREATE TABLE dbo.MainOfficeRequests (
    RequestId     INT IDENTITY(1,1) CONSTRAINT PK_MainOfficeRequests PRIMARY KEY,
    RequestNumber NVARCHAR(20) NOT NULL CONSTRAINT UQ_MainOfficeRequests_Number UNIQUE,
    ProjectId     INT NOT NULL CONSTRAINT FK_MainOfficeRequests_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId),
    SourceIssueId INT NULL CONSTRAINT FK_MainOfficeRequests_SourceIssue FOREIGN KEY REFERENCES dbo.ActivityIssues (IssueId),
    Title         NVARCHAR(200) NOT NULL CONSTRAINT CK_MainOfficeRequests_Title CHECK (LEN(LTRIM(RTRIM(Title))) > 0),
    Problem       NVARCHAR(4000) NOT NULL CONSTRAINT CK_MainOfficeRequests_Problem CHECK (LEN(LTRIM(RTRIM(Problem))) > 0),
    Needed        NVARCHAR(4000) NOT NULL CONSTRAINT CK_MainOfficeRequests_Needed CHECK (LEN(LTRIM(RTRIM(Needed))) > 0),
    Priority      VARCHAR(10) NOT NULL CONSTRAINT DF_MainOfficeRequests_Priority DEFAULT 'Normal'
                  CONSTRAINT CK_MainOfficeRequests_Priority CHECK (Priority IN ('Normal','Urgent')),
    NeededBy      DATE NULL,
    Status        VARCHAR(10) NOT NULL CONSTRAINT DF_MainOfficeRequests_Status DEFAULT 'Open'
                  CONSTRAINT CK_MainOfficeRequests_Status CHECK (Status IN ('Open','Answered','Closed','Reopened')),
    SentById      INT NOT NULL CONSTRAINT FK_MainOfficeRequests_SentBy FOREIGN KEY REFERENCES dbo.Users (UserId),
    SentByAdmin   BIT NOT NULL CONSTRAINT DF_MainOfficeRequests_SentByAdmin DEFAULT 0,
    SentAt        DATETIME2(0) NOT NULL CONSTRAINT DF_MainOfficeRequests_SentAt DEFAULT SYSDATETIME(),
    RecipientId   INT NOT NULL CONSTRAINT FK_MainOfficeRequests_Recipient FOREIGN KEY REFERENCES dbo.Users (UserId),
    AnsweredAt    DATETIME2(0) NULL,
    ClosedAt      DATETIME2(0) NULL,
    ClosedById    INT NULL CONSTRAINT FK_MainOfficeRequests_ClosedBy FOREIGN KEY REFERENCES dbo.Users (UserId),
    RowVersion    ROWVERSION NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MainOfficeRequests_Recipient')
    CREATE INDEX IX_MainOfficeRequests_Recipient ON dbo.MainOfficeRequests (RecipientId, Status);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MainOfficeRequests_Project')
    CREATE INDEX IX_MainOfficeRequests_Project ON dbo.MainOfficeRequests (ProjectId, Status);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MainOfficeRequests_SourceIssue')
    CREATE INDEX IX_MainOfficeRequests_SourceIssue ON dbo.MainOfficeRequests (SourceIssueId) WHERE SourceIssueId IS NOT NULL;
GO

IF OBJECT_ID(N'dbo.MainOfficeRequestMessages', N'U') IS NULL
CREATE TABLE dbo.MainOfficeRequestMessages (
    MessageId  INT IDENTITY(1,1) CONSTRAINT PK_MainOfficeRequestMessages PRIMARY KEY,
    RequestId  INT NOT NULL CONSTRAINT FK_MainOfficeRequestMessages_Request FOREIGN KEY REFERENCES dbo.MainOfficeRequests (RequestId) ON DELETE CASCADE,
    UserId     INT NOT NULL CONSTRAINT FK_MainOfficeRequestMessages_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    Kind       VARCHAR(10) NOT NULL CONSTRAINT CK_MainOfficeRequestMessages_Kind CHECK (Kind IN ('Reply','Answer','Reassign','Close','Reopen')),
    Body       NVARCHAR(4000) NOT NULL CONSTRAINT CK_MainOfficeRequestMessages_Body CHECK (LEN(LTRIM(RTRIM(Body))) > 0),
    -- Reassign: the new receiver
    ToUserId   INT NULL CONSTRAINT FK_MainOfficeRequestMessages_ToUser FOREIGN KEY REFERENCES dbo.Users (UserId),
    -- Reassign: the receiver before (who keeps no access to the issue the request came from)
    FromUserId INT NULL CONSTRAINT FK_MainOfficeRequestMessages_FromUser FOREIGN KEY REFERENCES dbo.Users (UserId),
    CreatedAt  DATETIME2(0) NOT NULL CONSTRAINT DF_MainOfficeRequestMessages_At DEFAULT SYSDATETIME()
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MainOfficeRequestMessages_Request')
    CREATE INDEX IX_MainOfficeRequestMessages_Request ON dbo.MainOfficeRequestMessages (RequestId, CreatedAt);
GO

IF OBJECT_ID(N'dbo.MainOfficeRequestFiles', N'U') IS NULL
CREATE TABLE dbo.MainOfficeRequestFiles (
    FileId          INT IDENTITY(1,1) CONSTRAINT PK_MainOfficeRequestFiles PRIMARY KEY,
    RequestId       INT NOT NULL CONSTRAINT FK_MainOfficeRequestFiles_Request FOREIGN KEY REFERENCES dbo.MainOfficeRequests (RequestId) ON DELETE CASCADE,
    MessageId       INT NULL CONSTRAINT FK_MainOfficeRequestFiles_Message FOREIGN KEY REFERENCES dbo.MainOfficeRequestMessages (MessageId),
    Kind            VARCHAR(5) NOT NULL CONSTRAINT DF_MainOfficeRequestFiles_Kind DEFAULT 'File'
                    CONSTRAINT CK_MainOfficeRequestFiles_Kind CHECK (Kind IN ('File','Voice')),
    FileName        NVARCHAR(260) NOT NULL,
    FilePath        NVARCHAR(500) NOT NULL,
    MimeType        VARCHAR(100) NULL,
    DurationSeconds SMALLINT NULL,
    SizeBytes       INT NULL,
    UploadedById    INT NOT NULL CONSTRAINT FK_MainOfficeRequestFiles_User FOREIGN KEY REFERENCES dbo.Users (UserId),
    UploadedAt      DATETIME2(0) NOT NULL CONSTRAINT DF_MainOfficeRequestFiles_At DEFAULT SYSDATETIME()
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MainOfficeRequestFiles_Request')
    CREATE INDEX IX_MainOfficeRequestFiles_Request ON dbo.MainOfficeRequestFiles (RequestId);
GO

-- quick check: expect 3, 12, 2, 2 and the roles that receive requests
SELECT
    (SELECT COUNT(*) FROM sys.tables WHERE name IN (N'MainOfficeRequests', N'MainOfficeRequestMessages', N'MainOfficeRequestFiles')) AS NewTables,
    (SELECT COUNT(*) FROM sys.foreign_keys WHERE parent_object_id IN (OBJECT_ID(N'dbo.MainOfficeRequests'), OBJECT_ID(N'dbo.MainOfficeRequestMessages'),
                                                                      OBJECT_ID(N'dbo.MainOfficeRequestFiles'))) AS NewForeignKeys,
    (SELECT COUNT(*) FROM sys.check_constraints WHERE name IN (N'CK_ActivityIssues_Status', N'CK_ActivityIssueComments_Status') AND definition LIKE N'%WithPM%') AS WithPMRules,
    (SELECT COUNT(DISTINCT PageKey) FROM dbo.RolePageAccess WHERE PageKey IN (N'main-office-requests', N'main-office-requests-receive')) AS PageKeys,
    ISNULL((SELECT STRING_AGG(r.RoleName, N', ') FROM dbo.RolePageAccess a JOIN dbo.Roles r ON r.RoleId = a.RoleId
            WHERE a.PageKey = N'main-office-requests-receive'), N'') AS ReceiveRequests;
GO
SET NOEXEC OFF;
GO
