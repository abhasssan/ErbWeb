/* ============================================================
   Run this after ngo_procurement_alter_27_work_queues_notices.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Activity tracking, step 1 (read-only tracker). It is for REPORTING ONLY: it never changes accounts, budget amounts
   or documents. It only ADDS four tables and one view; no existing table or row is changed.
   - TrackingTemplates: what kind of follow-up a budget line needs (procurement, payment, stock, logistics).
     Seven starter templates are inserted when the table is created.
   - ActivityTracking: one optional row per budget line: its template (later steps add the plan and status here).
   - ProjectTeamMembers: the employees who follow a project, their role and their supervisor.
   - ActivityFollowers: who follows which budget line, or which budget group (a group path).
   - View vActivityProcurement: per budget line, the requests, orders, receipts, vouchers and settlements on it
     and the furthest stage they reached (read from the documents; nothing is stored).
   The page ticks of the two new pages (Activity tracker, Project team) are inserted for the built-in roles when the
   tables are created, so running the script again never brings back a tick an administrator removed.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.RolePageAccess', N'U') IS NULL OR COL_LENGTH(N'dbo.BudgetLines', N'BudgetGroup3') IS NULL
BEGIN
    RAISERROR(N'Run the earlier upgrade scripts first (alter_18 and alter_26 are needed). Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

-- ------------------------------------------------------------ templates
IF OBJECT_ID(N'dbo.TrackingTemplates', N'U') IS NULL
BEGIN
    BEGIN TRAN;

    CREATE TABLE dbo.TrackingTemplates (
        TemplateId      INT IDENTITY(1,1) CONSTRAINT PK_TrackingTemplates PRIMARY KEY,
        TemplateName    NVARCHAR(100) NOT NULL,
        UsesProcurement BIT NOT NULL CONSTRAINT DF_TrackingTemplates_Proc DEFAULT 0,   -- requests and orders
        UsesPayment     BIT NOT NULL CONSTRAINT DF_TrackingTemplates_Pay DEFAULT 0,    -- payment vouchers, advance settlements
        UsesStock       BIT NOT NULL CONSTRAINT DF_TrackingTemplates_Stock DEFAULT 0,  -- stock requests and issues (later step)
        UsesLogistics   BIT NOT NULL CONSTRAINT DF_TrackingTemplates_Log DEFAULT 0,    -- transport, venue, delivery (later step)
        IsActive        BIT NOT NULL CONSTRAINT DF_TrackingTemplates_Active DEFAULT 1,
        RowVersion      ROWVERSION NOT NULL,
        CONSTRAINT UQ_TrackingTemplates_Name UNIQUE (TemplateName),
        CONSTRAINT CK_TrackingTemplates_Name CHECK (LEN(LTRIM(RTRIM(TemplateName))) > 0)
    );

    INSERT INTO dbo.TrackingTemplates (TemplateName, UsesProcurement, UsesPayment, UsesStock, UsesLogistics)
    VALUES (N'Salary and incentives',    0, 1, 0, 0),
           (N'Training or meeting',      0, 1, 0, 1),
           (N'Campaign or field event',  0, 1, 1, 1),
           (N'Supplies for sites',       1, 1, 1, 1),
           (N'Services or rent',         1, 1, 0, 0),
           (N'Equipment and assets',     1, 1, 0, 0),
           (N'In-kind distribution',     0, 0, 1, 1);

    -- Page ticks of the two new pages (the same as Services/AppPages.cs)
    INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
    SELECT r.RoleId, v.PageKey, v.CanEdit
    FROM (VALUES
        (N'activity-tracker', N'Finance Officer', 1), (N'activity-tracker', N'Project Manager', 1),
        (N'activity-tracker', N'Budget Approver', 0), (N'activity-tracker', N'Admin Manager', 0), (N'activity-tracker', N'Procurement Officer', 0),
        (N'activity-tracker', N'Staff', 0), (N'activity-tracker', N'Store Keeper', 0),
        (N'project-team', N'Project Manager', 1),
        (N'project-team', N'Finance Officer', 0), (N'project-team', N'Budget Approver', 0), (N'project-team', N'Admin Manager', 0)
    ) AS v(PageKey, RoleName, CanEdit)
    JOIN dbo.Roles r ON r.RoleName = v.RoleName
    WHERE NOT EXISTS (SELECT 1 FROM dbo.RolePageAccess a WHERE a.RoleId = r.RoleId AND a.PageKey = v.PageKey);

    COMMIT;
END
GO

-- ------------------------------------------------------------ one row per tracked budget line
IF OBJECT_ID(N'dbo.ActivityTracking', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ActivityTracking (
        BudgetLineId    INT NOT NULL CONSTRAINT PK_ActivityTracking PRIMARY KEY
                        CONSTRAINT FK_ActivityTracking_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
        TemplateId      INT NULL CONSTRAINT FK_ActivityTracking_Template FOREIGN KEY REFERENCES dbo.TrackingTemplates (TemplateId),
        UpdatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityTracking_At DEFAULT SYSDATETIME(),
        UpdatedById     INT NULL CONSTRAINT FK_ActivityTracking_User FOREIGN KEY REFERENCES dbo.Users (UserId),
        RowVersion      ROWVERSION NOT NULL
        -- later steps add the plan (start, end, target), the status and the notes here
    );
    CREATE INDEX IX_ActivityTracking_Template ON dbo.ActivityTracking (TemplateId);
END
GO

-- ------------------------------------------------------------ the employees who follow a project
IF OBJECT_ID(N'dbo.ProjectTeamMembers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProjectTeamMembers (
        TeamMemberId     INT IDENTITY(1,1) CONSTRAINT PK_ProjectTeamMembers PRIMARY KEY,
        ProjectId        INT NOT NULL CONSTRAINT FK_ProjectTeamMembers_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
        UserId           INT NOT NULL CONSTRAINT FK_ProjectTeamMembers_User FOREIGN KEY REFERENCES dbo.Users (UserId),
        TeamRole         NVARCHAR(100) NULL,                -- e.g. Field officer, M&E officer
        SupervisorUserId INT NULL CONSTRAINT FK_ProjectTeamMembers_Supervisor FOREIGN KEY REFERENCES dbo.Users (UserId),
        StartDate        DATE NOT NULL CONSTRAINT DF_ProjectTeamMembers_Start DEFAULT CAST(SYSDATETIME() AS DATE),
        EndDate          DATE NULL,
        IsActive         BIT NOT NULL CONSTRAINT DF_ProjectTeamMembers_Active DEFAULT 1,
        RowVersion       ROWVERSION NOT NULL,
        CONSTRAINT UQ_ProjectTeamMembers UNIQUE (ProjectId, UserId),
        CONSTRAINT CK_ProjectTeamMembers_Supervisor CHECK (SupervisorUserId IS NULL OR SupervisorUserId <> UserId),
        CONSTRAINT CK_ProjectTeamMembers_Dates CHECK (EndDate IS NULL OR EndDate >= StartDate)
    );
    CREATE INDEX IX_ProjectTeamMembers_User ON dbo.ProjectTeamMembers (UserId);
END
GO

-- ------------------------------------------------------------ who follows which line or group
-- Either a budget line, or a group path: the budget group levels of the group followed, '' below its level
-- (and '' for an empty level above it, which the tracker skips).
IF OBJECT_ID(N'dbo.ActivityFollowers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ActivityFollowers (
        FollowerId      INT IDENTITY(1,1) CONSTRAINT PK_ActivityFollowers PRIMARY KEY,
        ProjectId       INT NOT NULL CONSTRAINT FK_ActivityFollowers_Project FOREIGN KEY REFERENCES dbo.Projects (ProjectId) ON DELETE CASCADE,
        UserId          INT NOT NULL CONSTRAINT FK_ActivityFollowers_User FOREIGN KEY REFERENCES dbo.Users (UserId),
        BudgetLineId    INT NULL CONSTRAINT FK_ActivityFollowers_BudgetLine FOREIGN KEY REFERENCES dbo.BudgetLines (BudgetLineId) ON DELETE CASCADE,
        BudgetGroup     NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityFollowers_G1 DEFAULT N'',
        BudgetGroup2    NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityFollowers_G2 DEFAULT N'',
        BudgetGroup3    NVARCHAR(150) NOT NULL CONSTRAINT DF_ActivityFollowers_G3 DEFAULT N'',
        CreatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_ActivityFollowers_At DEFAULT SYSDATETIME(),
        CONSTRAINT CK_ActivityFollowers_Target CHECK (
            (BudgetLineId IS NOT NULL AND BudgetGroup = N'' AND BudgetGroup2 = N'' AND BudgetGroup3 = N'')
         OR (BudgetLineId IS NULL AND (BudgetGroup <> N'' OR BudgetGroup2 <> N'' OR BudgetGroup3 <> N''))),
        CONSTRAINT UQ_ActivityFollowers UNIQUE (ProjectId, UserId, BudgetLineId, BudgetGroup, BudgetGroup2, BudgetGroup3)
    );
    CREATE INDEX IX_ActivityFollowers_User ON dbo.ActivityFollowers (UserId);
    CREATE INDEX IX_ActivityFollowers_Line ON dbo.ActivityFollowers (BudgetLineId) WHERE BudgetLineId IS NOT NULL;
END
GO

-- ------------------------------------------------------------ procurement and payment stage per budget line
-- Stages in order: None, PrDraft (Draft/Returned), PrInApproval (Submitted), PrApproved, PoIssued (also a direct purchase
-- recorded), PartlyDelivered, Delivered (confirmed receipts), PaymentInProcess (voucher Draft/InApproval/Approved,
-- settlement not closed), Paid (voucher paid, direct purchase closed, PO paid, settlement closed).
-- Rejected and cancelled documents are left out. A PO in draft counts as a PO but does not move the stage past PrApproved.
-- Committed and spent come from BudgetLines, not from this view.
CREATE OR ALTER VIEW dbo.vActivityProcurement AS
SELECT  bl.BudgetLineId,
        ISNULL(pr.PrCount, 0)                       AS PrCount,
        ISNULL(po.PoCount, 0)                       AS PoCount,
        ISNULL(grc.GrCount, 0)                      AS GrCount,
        ISNULL(pv.PvCount, 0)                       AS PvCount,
        ISNULL(se.SeCount, 0)                       AS SettlementCount,
        CAST(ISNULL(pr.OpenEstimate, 0) AS DECIMAL(18,2)) AS OpenPrEstimate,
        (SELECT MAX(x.d) FROM (VALUES (pr.LastDate), (po.LastDate), (grc.LastDate), (pv.LastDate), (se.LastDate)) AS x(d)) AS LastDocumentDate,
        CAST(CASE s.StageRank
                 WHEN 1 THEN 'PrDraft'          WHEN 2 THEN 'PrInApproval'    WHEN 3 THEN 'PrApproved'
                 WHEN 4 THEN 'PoIssued'         WHEN 5 THEN 'PartlyDelivered' WHEN 6 THEN 'Delivered'
                 WHEN 7 THEN 'PaymentInProcess' WHEN 8 THEN 'Paid'            ELSE 'None' END AS VARCHAR(20)) AS FurthestStage
FROM    dbo.BudgetLines bl
OUTER APPLY (
        SELECT COUNT(DISTINCT d.DocumentId) AS PrCount,
               MAX(d.DocDate) AS LastDate,
               MAX(CASE WHEN d.Status IN ('Draft','Returned') THEN 1
                        WHEN d.Status = 'Submitted' THEN 2
                        WHEN d.FulfilmentType = 'DirectPurchase' AND d.Status = 'Closed' THEN 8
                        WHEN d.FulfilmentType = 'DirectPurchase' AND d.Status = 'Purchased' THEN 4
                        ELSE 3 END) AS StageRank,
               SUM(CASE WHEN d.Status IN ('Submitted','Approved')
                        THEN ROUND(CASE WHEN ISNULL(o.Units, 0) >= i.Quantity * i.Frequency THEN 0
                                        ELSE i.Quantity * i.Frequency - ISNULL(o.Units, 0) END * i.EstimatedUnitPrice, 2)
                        ELSE 0 END) AS OpenEstimate
        FROM   dbo.PurchaseDocumentItems i
        JOIN   dbo.PurchaseDocuments d ON d.DocumentId = i.DocumentId AND d.DocType = 'PR' AND d.Status NOT IN ('Rejected','Cancelled')
        OUTER APPLY (
               SELECT SUM(c.Quantity * c.Frequency) AS Units
               FROM   dbo.PurchaseDocumentItems c
               JOIN   dbo.PurchaseDocuments cd ON cd.DocumentId = c.DocumentId AND cd.DocType = 'PO' AND cd.Status <> 'Cancelled'
               WHERE  c.SourceItemId = i.ItemId) o
        WHERE  i.BudgetLineId = bl.BudgetLineId) pr
OUTER APPLY (
        SELECT COUNT(DISTINCT d.DocumentId) AS PoCount,
               MAX(d.DocDate) AS LastDate,
               MAX(CASE WHEN d.Status = 'Draft' THEN 3
                        WHEN d.Status IN ('Paid','Closed') THEN 8
                        ELSE 4 END) AS StageRank
        FROM   dbo.PurchaseDocumentItems i
        JOIN   dbo.PurchaseDocuments d ON d.DocumentId = i.DocumentId AND d.DocType = 'PO' AND d.Status <> 'Cancelled'
        WHERE  i.BudgetLineId = bl.BudgetLineId) po
OUTER APPLY (
        -- what was ordered or bought on this line (issued POs, direct purchases recorded) against what confirmed receipts accepted
        SELECT SUM(CASE WHEN d.DocType = 'PR' THEN ISNULL(i.ActualQuantity, 0) * ISNULL(i.ActualFrequency, 1)
                        ELSE i.Quantity * i.Frequency END) AS Units,
               SUM(ISNULL(r.Accepted, 0)) AS Accepted
        FROM   dbo.PurchaseDocumentItems i
        JOIN   dbo.PurchaseDocuments d ON d.DocumentId = i.DocumentId
               AND ((d.DocType = 'PO' AND d.Status NOT IN ('Draft','Cancelled'))
                 OR (d.DocType = 'PR' AND d.FulfilmentType = 'DirectPurchase' AND d.Status IN ('Purchased','Closed')))
        OUTER APPLY (
               SELECT SUM(l.AcceptedQuantity) AS Accepted
               FROM   dbo.GoodsReceiptLines l
               JOIN   dbo.GoodsReceipts g ON g.GRId = l.GRId AND g.Status = 'Confirmed'
               WHERE  l.ItemId = i.ItemId) r
        WHERE  i.BudgetLineId = bl.BudgetLineId) gr
OUTER APPLY (
        -- confirmed receipts of items on this line (a receipt with several items of the line counts once)
        SELECT COUNT(DISTINCT g.GRId) AS GrCount, MAX(g.ReceiptDate) AS LastDate
        FROM   dbo.GoodsReceiptLines l
        JOIN   dbo.GoodsReceipts g ON g.GRId = l.GRId AND g.Status = 'Confirmed'
        JOIN   dbo.PurchaseDocumentItems i ON i.ItemId = l.ItemId
        WHERE  i.BudgetLineId = bl.BudgetLineId) grc
OUTER APPLY (
        SELECT COUNT(DISTINCT v.PVId) AS PvCount,
               MAX(ISNULL(v.PaymentDate, v.PVDate)) AS LastDate,
               MAX(CASE WHEN v.Status IN ('Paid','Closed') THEN 8 ELSE 7 END) AS StageRank
        FROM   dbo.PaymentVoucherLines l
        JOIN   dbo.PaymentVouchers v ON v.PVId = l.PVId AND v.Status NOT IN ('Rejected','Cancelled')
        WHERE  l.BudgetLineId = bl.BudgetLineId) pv
OUTER APPLY (
        SELECT COUNT(DISTINCT s.SettlementId) AS SeCount,
               MAX(s.SettlementDate) AS LastDate,
               MAX(CASE WHEN s.Status = 'Closed' THEN 8 ELSE 7 END) AS StageRank
        FROM   dbo.AdvanceSettlementLines l
        JOIN   dbo.AdvanceSettlements s ON s.SettlementId = l.SettlementId AND s.Status NOT IN ('Rejected','Cancelled')
        WHERE  l.BudgetLineId = bl.BudgetLineId) se
CROSS APPLY (
        SELECT MAX(x.r) AS StageRank
        FROM (VALUES (ISNULL(pr.StageRank, 0)), (ISNULL(po.StageRank, 0)), (ISNULL(pv.StageRank, 0)), (ISNULL(se.StageRank, 0)),
                     (CASE WHEN gr.Units > 0 AND gr.Accepted >= gr.Units THEN 6
                           WHEN gr.Accepted > 0 THEN 5 ELSE 0 END)) AS x(r)) s;
GO

SET NOEXEC OFF;
GO

-- Quick check: the templates, and how many budget lines reached each stage
SELECT TemplateId, TemplateName, UsesProcurement, UsesPayment, UsesStock, UsesLogistics FROM dbo.TrackingTemplates ORDER BY TemplateId;
SELECT FurthestStage, COUNT(*) AS BudgetLines FROM dbo.vActivityProcurement GROUP BY FurthestStage ORDER BY COUNT(*) DESC;
GO
