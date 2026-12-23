/* ============================================================
   Run this after ngo_procurement_alter_25_asset_accounting.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Page access per role (the ticks on the Roles page):
   - New table RolePageAccess: one row per role and page the role may open. CanEdit = 1 also shows the page's
     New, Edit and Delete buttons. No row = the page is hidden from the menu and refused when its address is typed.
   - The Administrator role always has every page and needs no rows. The Administration pages stay Administrator-only.
   - The default ticks below are inserted only when the table is created, so running the script again never brings back
     a tick an administrator removed. Roles made later (custom roles) start with no ticks: tick their pages on the Roles page.
   The page keys are listed in Services/AppPages.cs (keep the defaults there equal to these).
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF COL_LENGTH(N'dbo.PurchaseDocumentItems', N'AssetCategoryId') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_25_asset_accounting.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

IF OBJECT_ID(N'dbo.RolePageAccess', N'U') IS NULL
BEGIN
    BEGIN TRAN;

    CREATE TABLE dbo.RolePageAccess (
        RoleId   INT NOT NULL CONSTRAINT FK_RolePageAccess_Role FOREIGN KEY REFERENCES dbo.Roles (RoleId) ON DELETE CASCADE,
        PageKey  NVARCHAR(40) NOT NULL,                 -- see Services/AppPages.cs
        CanEdit  BIT NOT NULL CONSTRAINT DF_RolePageAccess_CanEdit DEFAULT 0,
        CONSTRAINT PK_RolePageAccess PRIMARY KEY (RoleId, PageKey),
        CONSTRAINT CK_RolePageAccess_Key CHECK (LEN(PageKey) > 0)
    );

    -- Default ticks: the same as Services/AppPages.cs
    INSERT INTO dbo.RolePageAccess (RoleId, PageKey, CanEdit)
    SELECT r.RoleId, v.PageKey, v.CanEdit
    FROM (VALUES
        -- Master data
        (N'projects', N'Finance Officer', 1), (N'projects', N'Budget Approver', 0), (N'projects', N'Project Manager', 0),
        (N'donors', N'Finance Officer', 1), (N'donors', N'Budget Approver', 0), (N'donors', N'Project Manager', 0),
        (N'budget-lines', N'Finance Officer', 1), (N'budget-lines', N'Budget Approver', 0), (N'budget-lines', N'Project Manager', 0),
        (N'sub-budgets', N'Finance Officer', 1), (N'sub-budgets', N'Budget Approver', 1), (N'sub-budgets', N'Project Manager', 1),
        (N'suppliers', N'Finance Officer', 1), (N'suppliers', N'Procurement Officer', 1), (N'suppliers', N'Budget Approver', 0),
        (N'suppliers', N'Project Manager', 0), (N'suppliers', N'Admin Manager', 0), (N'suppliers', N'Staff', 0), (N'suppliers', N'Store Keeper', 0),
        (N'locations', N'Finance Officer', 1),
        -- Accounting
        (N'chart', N'Finance Officer', 1),
        (N'budget-transactions', N'Finance Officer', 0), (N'office-expenses', N'Finance Officer', 0), (N'branch-cash', N'Finance Officer', 0),
        (N'journal-sheet', N'Finance Officer', 0), (N'paid-vouchers', N'Finance Officer', 0), (N'finance-reports', N'Finance Officer', 0),
        (N'journal', N'Finance Officer', 1), (N'accounting-settings', N'Finance Officer', 1),
        -- Assets
        (N'assets', N'Finance Officer', 1), (N'assets', N'Admin Manager', 1), (N'assets', N'Project Manager', 0),
        (N'asset-report', N'Finance Officer', 0), (N'asset-report', N'Admin Manager', 0), (N'asset-report', N'Project Manager', 0),
        -- Stores
        (N'stock', N'Store Keeper', 1), (N'stock', N'Finance Officer', 0), (N'stock', N'Procurement Officer', 0), (N'stock', N'Budget Approver', 0),
        (N'stock', N'Project Manager', 0), (N'stock', N'Admin Manager', 0), (N'stock', N'Staff', 0),
        (N'stock-items', N'Finance Officer', 1), (N'stock-items', N'Store Keeper', 1), (N'stock-items', N'Procurement Officer', 0),
        (N'stock-items', N'Budget Approver', 0), (N'stock-items', N'Project Manager', 0), (N'stock-items', N'Admin Manager', 0), (N'stock-items', N'Staff', 0),
        (N'stock-report', N'Finance Officer', 0), (N'stock-report', N'Project Manager', 0), (N'stock-report', N'Admin Manager', 0), (N'stock-report', N'Store Keeper', 0)
    ) AS v(PageKey, RoleName, CanEdit)
    JOIN dbo.Roles r ON r.RoleName = v.RoleName

    UNION ALL
    -- Pages every built-in role has: the documents (Edit = may start new ones), indicator tracking, and the budget report (view)
    SELECT r.RoleId, p.PageKey, p.CanEdit
    FROM (VALUES (N'pr', 1), (N'po', 1), (N'receipts', 1), (N'advances', 1), (N'settlements', 1), (N'pv', 1),
                 (N'stock-issues', 1), (N'itt', 1), (N'budget-report', 0)) AS p(PageKey, CanEdit)
    CROSS JOIN dbo.Roles r
    WHERE r.RoleName IN (N'Finance Officer', N'Procurement Officer', N'Budget Approver', N'Project Manager',
                         N'Admin Manager', N'Staff', N'Store Keeper');

    COMMIT;
END
GO

SET NOEXEC OFF;
GO

-- Quick check: pages per role (V = view only, E = edit)
SELECT r.RoleName, COUNT(a.PageKey) AS Pages, SUM(CASE WHEN a.CanEdit = 1 THEN 1 ELSE 0 END) AS EditPages
FROM dbo.Roles r LEFT JOIN dbo.RolePageAccess a ON a.RoleId = r.RoleId
GROUP BY r.RoleName ORDER BY r.RoleName;
GO
