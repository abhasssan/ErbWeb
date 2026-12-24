/* ============================================================
   Run this after ngo_procurement_alter_26_role_page_access.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Where a document goes after its last approval:
   - New table WorkflowQueueRoles: for each kind of document, the role(s) that do the next step. An approved document
     shows in the Inbox of everyone with that role (at its location or a main office) under "Approved, waiting for your team",
     until the next step is done (the order is made, the voucher is paid, the items are handed out ...).
     Administrators change it on the Approval routes page.
   - New table WorkflowNotices: read-only notices. The person who prepared the document gets one when it is approved.
   The default roles below are inserted only when the table is created, so running the script again never brings back a role
   an administrator removed. Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.RolePageAccess', N'U') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_26_role_page_access.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

IF OBJECT_ID(N'dbo.WorkflowQueueRoles', N'U') IS NULL
BEGIN
    BEGIN TRAN;

    CREATE TABLE dbo.WorkflowQueueRoles (
        DocType  CHAR(2) NOT NULL,                      -- PR, PO, PV, AD, SE, SI
        RoleId   INT NOT NULL CONSTRAINT FK_WorkflowQueueRoles_Role FOREIGN KEY REFERENCES dbo.Roles (RoleId) ON DELETE CASCADE,
        CONSTRAINT PK_WorkflowQueueRoles PRIMARY KEY (DocType, RoleId),
        CONSTRAINT CK_WorkflowQueueRoles_DocType CHECK (DocType IN ('PR', 'PO', 'PV', 'AD', 'SE', 'SI'))
    );

    -- Default: the role that can do the next step
    INSERT INTO dbo.WorkflowQueueRoles (DocType, RoleId)
    SELECT v.DocType, r.RoleId
    FROM (VALUES
        ('PR', N'Procurement Officer'),   -- makes the purchase order or records the direct purchase
        ('PO', N'Store Keeper'),          -- receives the goods
        ('PV', N'Finance Officer'),       -- pays the voucher
        ('AD', N'Finance Officer'),       -- prepares the advance's payment voucher
        ('SE', N'Finance Officer'),       -- closes the settlement
        ('SI', N'Store Keeper')           -- hands out the items
    ) AS v(DocType, RoleName)
    JOIN dbo.Roles r ON r.RoleName = v.RoleName;

    COMMIT;
END
GO

IF OBJECT_ID(N'dbo.WorkflowNotices', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.WorkflowNotices (
        NoticeId    INT IDENTITY(1,1) CONSTRAINT PK_WorkflowNotices PRIMARY KEY,
        UserId      INT NOT NULL CONSTRAINT FK_WorkflowNotices_User FOREIGN KEY REFERENCES dbo.Users (UserId),
        InstanceId  INT NULL CONSTRAINT FK_WorkflowNotices_Instance FOREIGN KEY REFERENCES dbo.WorkflowInstances (InstanceId),
        DocType     CHAR(2) NOT NULL,
        DocumentId  INT NOT NULL,
        Message     NVARCHAR(500) NOT NULL,
        CreatedAt   DATETIME2 NOT NULL CONSTRAINT DF_WorkflowNotices_CreatedAt DEFAULT SYSDATETIME(),
        ReadAt      DATETIME2 NULL
    );
    CREATE INDEX IX_WorkflowNotices_User ON dbo.WorkflowNotices (UserId, ReadAt) INCLUDE (CreatedAt);
END
GO

SET NOEXEC OFF;
GO

-- Quick check: who receives each kind of document after its last approval
SELECT q.DocType, r.RoleName FROM dbo.WorkflowQueueRoles q JOIN dbo.Roles r ON r.RoleId = q.RoleId ORDER BY q.DocType, r.RoleName;
GO
