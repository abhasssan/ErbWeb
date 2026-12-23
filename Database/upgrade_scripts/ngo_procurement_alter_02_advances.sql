/* ============================================================
   Run this on ERB6 ONLY if the tables already exist from an earlier version of
   ngo_procurement_schema.sql. A fresh database does not need it, because the
   main script already contains these changes.

   Adds: Advances, the AD workflow type and route, the advance link on
   PaymentVouchers and Attachments, and advances in vInbox.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO

-- ------------------------------------------------------------
-- 1) Advances
-- ------------------------------------------------------------
IF OBJECT_ID('dbo.Advances', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Advances (
        AdvanceId       INT IDENTITY(1,1) PRIMARY KEY,
        AdvanceNumber   NVARCHAR(30) NOT NULL UNIQUE,
        RequesterId     INT NOT NULL REFERENCES dbo.Users(UserId),
        LocationId      INT NULL REFERENCES dbo.Locations(LocationId),
        ProjectId       INT NULL REFERENCES dbo.Projects(ProjectId),
        Purpose         NVARCHAR(4000) NOT NULL,
        AdvanceDate     DATE NOT NULL DEFAULT CAST(SYSDATETIME() AS DATE),
        RequiredByDate  DATE NULL,
        Amount          DECIMAL(18,2) NOT NULL,
        Currency        NCHAR(3) NOT NULL,
        Priority        NVARCHAR(10) NOT NULL DEFAULT 'Normal',
        Status          NVARCHAR(20) NOT NULL DEFAULT 'Draft',
        CurrentHolderId INT NULL REFERENCES dbo.Users(UserId),
        CreatedAt       DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
        UpdatedAt       DATETIME2 NULL,
        RowVersion      ROWVERSION NOT NULL,
        CONSTRAINT UQ_Advances_Voucher UNIQUE (AdvanceId, Currency, Amount),
        CONSTRAINT CK_Advances_Amount   CHECK (Amount > 0),
        CONSTRAINT CK_Advances_Priority CHECK (Priority IN ('Normal','Urgent')),
        CONSTRAINT CK_Advances_Status   CHECK (Status IN ('Draft','Submitted','Returned','Approved','Paid','Closed','Rejected','Cancelled'))
    );
    CREATE INDEX IX_Advances_Holder    ON dbo.Advances (CurrentHolderId, Status);
    CREATE INDEX IX_Advances_Requester ON dbo.Advances (RequesterId, Status);
END
GO

-- ------------------------------------------------------------
-- 2) Workflow engine accepts document type AD
-- ------------------------------------------------------------
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_WT_DocType' AND parent_object_id = OBJECT_ID('dbo.WorkflowTemplates'))
    ALTER TABLE dbo.WorkflowTemplates DROP CONSTRAINT CK_WT_DocType;
ALTER TABLE dbo.WorkflowTemplates ADD CONSTRAINT CK_WT_DocType CHECK (DocType IN ('PR','PO','PV','AD'));

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_WI_DocType' AND parent_object_id = OBJECT_ID('dbo.WorkflowInstances'))
    ALTER TABLE dbo.WorkflowInstances DROP CONSTRAINT CK_WI_DocType;
ALTER TABLE dbo.WorkflowInstances ADD CONSTRAINT CK_WI_DocType CHECK (DocType IN ('PR','PO','PV','AD'));
GO

-- ------------------------------------------------------------
-- 3) PaymentVouchers: third source (advance), supplier optional
--    Drop the constraints that touch DocumentId, change the columns, add them back.
-- ------------------------------------------------------------
IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PVL_Voucher')
    ALTER TABLE dbo.PaymentVoucherLines DROP CONSTRAINT FK_PVL_Voucher;
IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PV_Source')
    ALTER TABLE dbo.PaymentVouchers DROP CONSTRAINT FK_PV_Source;
IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = 'UQ_PV_IdDoc')
    ALTER TABLE dbo.PaymentVouchers DROP CONSTRAINT UQ_PV_IdDoc;
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_PV_SourceType')
    ALTER TABLE dbo.PaymentVouchers DROP CONSTRAINT CK_PV_SourceType;
GO

ALTER TABLE dbo.PaymentVouchers ALTER COLUMN DocumentId INT NULL;
ALTER TABLE dbo.PaymentVouchers ALTER COLUMN SupplierId INT NULL;
GO

IF COL_LENGTH('dbo.PaymentVouchers', 'AdvanceId') IS NULL
    ALTER TABLE dbo.PaymentVouchers ADD AdvanceId INT NULL;
GO

ALTER TABLE dbo.PaymentVouchers ADD CONSTRAINT UQ_PV_IdDoc UNIQUE (PVId, DocumentId);

ALTER TABLE dbo.PaymentVouchers ADD CONSTRAINT FK_PV_Source FOREIGN KEY (DocumentId, SourceType)
    REFERENCES dbo.PurchaseDocuments (DocumentId, PayableType);

ALTER TABLE dbo.PaymentVoucherLines ADD CONSTRAINT FK_PVL_Voucher FOREIGN KEY (PVId, DocumentId)
    REFERENCES dbo.PaymentVouchers (PVId, DocumentId) ON DELETE CASCADE;

ALTER TABLE dbo.PaymentVouchers ADD CONSTRAINT CK_PV_SourceType CHECK (SourceType IN ('PO','DP','AD'));

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_PV_SourceShape')
    ALTER TABLE dbo.PaymentVouchers DROP CONSTRAINT CK_PV_SourceShape;
ALTER TABLE dbo.PaymentVouchers ADD CONSTRAINT CK_PV_SourceShape CHECK (
    (SourceType IN ('PO','DP') AND DocumentId IS NOT NULL AND AdvanceId IS NULL AND SupplierId IS NOT NULL)
 OR (SourceType = 'AD' AND AdvanceId IS NOT NULL AND DocumentId IS NULL AND SupplierId IS NULL AND TaxWithheld = 0)
);

IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PV_Advance')
    ALTER TABLE dbo.PaymentVouchers DROP CONSTRAINT FK_PV_Advance;
ALTER TABLE dbo.PaymentVouchers ADD CONSTRAINT FK_PV_Advance FOREIGN KEY (AdvanceId, Currency, GrossAmount)
    REFERENCES dbo.Advances (AdvanceId, Currency, Amount);
GO

-- One voucher per advance; a rejected or cancelled voucher frees the advance
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_PV_OnePerAdvance' AND object_id = OBJECT_ID('dbo.PaymentVouchers'))
    CREATE UNIQUE INDEX UX_PV_OnePerAdvance ON dbo.PaymentVouchers (AdvanceId)
        WHERE AdvanceId IS NOT NULL AND Status <> 'Rejected' AND Status <> 'Cancelled';
GO

-- ------------------------------------------------------------
-- 4) Attachments can belong to an advance
-- ------------------------------------------------------------
IF COL_LENGTH('dbo.Attachments', 'AdvanceId') IS NULL
    ALTER TABLE dbo.Attachments ADD AdvanceId INT NULL REFERENCES dbo.Advances(AdvanceId);
GO

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Attach_Owner')
    ALTER TABLE dbo.Attachments DROP CONSTRAINT CK_Attach_Owner;
ALTER TABLE dbo.Attachments ADD CONSTRAINT CK_Attach_Owner CHECK (
    (CASE WHEN DocumentId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN PVId IS NULL THEN 0 ELSE 1 END
   + CASE WHEN AdvanceId IS NULL THEN 0 ELSE 1 END) = 1);
GO

-- ------------------------------------------------------------
-- 5) Inbox view shows advances
-- ------------------------------------------------------------
CREATE OR ALTER VIEW dbo.vInbox AS
SELECT  t.TaskId,
        t.AssignedToId,
        i.InstanceId,
        i.DocType,
        i.DocumentId,
        COALESCE(pd.DocNumber, pv.PVNumber, ad.AdvanceNumber) AS DocNumber,
        COALESCE(pd.Priority, ad.Priority, 'Normal')         AS Priority,
        COALESCE(pd.Currency, pv.Currency, ad.Currency)      AS Currency,
        COALESCE(pd.TotalEstimatedAmount, pv.GrossAmount, ad.Amount) AS Amount,
        t.StepName,
        sender.FullName                                      AS SentBy,
        t.AssignedAt,
        t.DueAt,
        CASE WHEN t.OpenedAt IS NULL THEN 0 ELSE 1 END       AS IsRead,
        CASE WHEN t.DueAt < SYSDATETIME() THEN 1 ELSE 0 END  AS IsOverdue
FROM    dbo.WorkflowTasks t
JOIN    dbo.WorkflowInstances i ON i.InstanceId = t.InstanceId
JOIN    dbo.Users sender        ON sender.UserId = t.AssignedById
LEFT JOIN dbo.PurchaseDocuments pd ON i.DocType IN ('PR','PO') AND pd.DocumentId = i.DocumentId
LEFT JOIN dbo.PaymentVouchers   pv ON i.DocType = 'PV'        AND pv.PVId = i.DocumentId
LEFT JOIN dbo.Advances          ad ON i.DocType = 'AD'        AND ad.AdvanceId = i.DocumentId
WHERE   t.Status = 'Pending'
  AND   i.Status = 'InProgress';
GO

-- ------------------------------------------------------------
-- 6) Approval route for advances: same three steps as the PR, all amounts
-- ------------------------------------------------------------
INSERT INTO dbo.Roles (RoleName)
SELECT v.RoleName
FROM (VALUES (N'Budget Approver'), (N'Project Manager'), (N'Admin Manager')) AS v(RoleName)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Roles r WHERE r.RoleName = v.RoleName);
GO

IF NOT EXISTS (SELECT 1 FROM dbo.WorkflowTemplates WHERE DocType = 'AD')
BEGIN
    DECLARE @TemplateId INT, @StepId INT;

    INSERT INTO dbo.WorkflowTemplates (DocType, TemplateName) VALUES ('AD', N'AD standard route');
    SET @TemplateId = SCOPE_IDENTITY();

    INSERT INTO dbo.WorkflowTemplateSteps (TemplateId, StepOrder, StepName, ActionType)
    VALUES (@TemplateId, 1, N'Requester', 'Sign');

    INSERT INTO dbo.WorkflowTemplateSteps (TemplateId, StepOrder, StepName, ActionType)
    VALUES (@TemplateId, 2, N'Budget Approver', 'Approve');
    SET @StepId = SCOPE_IDENTITY();
    INSERT INTO dbo.WorkflowStepRoles (TemplateStepId, RoleId)
    SELECT @StepId, RoleId FROM dbo.Roles WHERE RoleName = N'Budget Approver';

    INSERT INTO dbo.WorkflowTemplateSteps (TemplateId, StepOrder, StepName, ActionType)
    VALUES (@TemplateId, 3, N'Project Manager / Admin Manager', 'Approve');
    SET @StepId = SCOPE_IDENTITY();
    INSERT INTO dbo.WorkflowStepRoles (TemplateStepId, RoleId)
    SELECT @StepId, RoleId FROM dbo.Roles WHERE RoleName IN (N'Project Manager', N'Admin Manager');
END
GO
