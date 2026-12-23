/* ============================================================
   Run this after ngo_procurement_alter_23_method_amount_limits.sql.
   A new database created with the current ERB6_01_full_database.sql already includes this change: do not run this script there.

   IMPORTANT: the script works on the database named in the USE line below.
   To test on a copy, change ERB6 there to the name of the copy.

   Donors:
   - New table Donors: the donor's name and logo (the logo prints on the right of the document header).
   - Projects.DonorId: the project's donor. The old text column Projects.DonorName stays and is kept equal to the donor's name.
   - PurchaseDocuments.DonorId and PaymentVouchers.DonorId: the donor of a purchase request, purchase order or payment voucher.
   Existing data: one donor is created for each different donor name typed on the projects, and the projects are linked to it.
   Existing requests, orders and vouchers whose budget lines all belong to projects of one donor get that donor; the others stay empty.
   Take a backup first. Safe to run twice.
   ============================================================ */
USE ERB6;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF COL_LENGTH(N'dbo.PurchaseDocuments', N'MethodLimitNote') IS NULL
BEGIN
    RAISERROR(N'Run ngo_procurement_alter_23_method_amount_limits.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

IF OBJECT_ID(N'dbo.Donors', N'U') IS NULL
    CREATE TABLE dbo.Donors (
        DonorId          INT IDENTITY(1,1) CONSTRAINT PK_Donors PRIMARY KEY,
        DonorName        NVARCHAR(200) NOT NULL,
        LogoImage        VARBINARY(MAX) NULL,          -- PNG or JPG, under 500 KB
        LogoContentType  NVARCHAR(50) NULL,            -- image/png or image/jpeg
        IsActive         BIT NOT NULL CONSTRAINT DF_Donors_Active DEFAULT 1,
        RowVersion       ROWVERSION NOT NULL,
        CONSTRAINT UQ_Donors_Name UNIQUE (DonorName),
        CONSTRAINT CK_Donors_Name CHECK (LEN(LTRIM(RTRIM(DonorName))) > 0)
    );
GO

IF COL_LENGTH(N'dbo.Projects', N'DonorId') IS NULL
    ALTER TABLE dbo.Projects ADD DonorId INT NULL CONSTRAINT FK_Projects_Donor REFERENCES dbo.Donors(DonorId);
GO
IF COL_LENGTH(N'dbo.PurchaseDocuments', N'DonorId') IS NULL
    ALTER TABLE dbo.PurchaseDocuments ADD DonorId INT NULL CONSTRAINT FK_PD_Donor REFERENCES dbo.Donors(DonorId);
GO
IF COL_LENGTH(N'dbo.PaymentVouchers', N'DonorId') IS NULL
    ALTER TABLE dbo.PaymentVouchers ADD DonorId INT NULL CONSTRAINT FK_PV_Donor REFERENCES dbo.Donors(DonorId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Projects_Donor')
    CREATE INDEX IX_Projects_Donor ON dbo.Projects (DonorId);
GO

BEGIN TRANSACTION;

-- one donor per different name typed on the projects
INSERT INTO dbo.Donors (DonorName)
SELECT DISTINCT LTRIM(RTRIM(p.DonorName))
FROM dbo.Projects p
WHERE LEN(LTRIM(RTRIM(ISNULL(p.DonorName, N'')))) > 0
  AND NOT EXISTS (SELECT 1 FROM dbo.Donors d WHERE d.DonorName = LTRIM(RTRIM(p.DonorName)));

UPDATE p SET DonorId = d.DonorId
FROM dbo.Projects p
JOIN dbo.Donors d ON d.DonorName = LTRIM(RTRIM(p.DonorName))
WHERE p.DonorId IS NULL;

-- requests and orders: the donor of their budget lines' projects, when there is exactly one
UPDATE doc SET DonorId = x.DonorId
FROM dbo.PurchaseDocuments doc
JOIN (SELECT i.DocumentId, MIN(p.DonorId) AS DonorId
      FROM dbo.PurchaseDocumentItems i
      JOIN dbo.BudgetLines b ON b.BudgetLineId = i.BudgetLineId
      JOIN dbo.Projects p ON p.ProjectId = b.ProjectId
      GROUP BY i.DocumentId
      HAVING COUNT(DISTINCT ISNULL(p.DonorId, -1)) = 1 AND MIN(p.DonorId) IS NOT NULL) x ON x.DocumentId = doc.DocumentId
WHERE doc.DonorId IS NULL;

-- vouchers with lines: the same rule
UPDATE pv SET DonorId = x.DonorId
FROM dbo.PaymentVouchers pv
JOIN (SELECT l.PVId, MIN(p.DonorId) AS DonorId
      FROM dbo.PaymentVoucherLines l
      JOIN dbo.BudgetLines b ON b.BudgetLineId = l.BudgetLineId
      JOIN dbo.Projects p ON p.ProjectId = b.ProjectId
      GROUP BY l.PVId
      HAVING COUNT(DISTINCT ISNULL(p.DonorId, -1)) = 1 AND MIN(p.DonorId) IS NOT NULL) x ON x.PVId = pv.PVId
WHERE pv.DonorId IS NULL;

-- advance vouchers: the donor of the advance's project
UPDATE pv SET DonorId = p.DonorId
FROM dbo.PaymentVouchers pv
JOIN dbo.Advances a ON a.AdvanceId = pv.AdvanceId
JOIN dbo.Projects p ON p.ProjectId = a.ProjectId
WHERE pv.DonorId IS NULL AND p.DonorId IS NOT NULL;

COMMIT TRANSACTION;
GO

SELECT N'Donors are ready.' AS Result,
       (SELECT COUNT(*) FROM dbo.Donors) AS Donors,
       (SELECT COUNT(*) FROM dbo.Projects WHERE DonorId IS NOT NULL) AS ProjectsWithDonor,
       (SELECT COUNT(*) FROM dbo.PurchaseDocuments WHERE DonorId IS NOT NULL) AS RequestsAndOrdersWithDonor,
       (SELECT COUNT(*) FROM dbo.PaymentVouchers WHERE DonorId IS NOT NULL) AS VouchersWithDonor;
GO

SET NOEXEC OFF;
GO
