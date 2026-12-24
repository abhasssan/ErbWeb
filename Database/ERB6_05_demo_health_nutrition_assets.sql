/* ============================================================
   ERB6 - demo data: health and nutrition products (stock items with opening stock) and registered fixed assets.
   Run AFTER ERB6_04_demo_donors_budget.sql (and the sample transactions), on the DEMO database only.
   For trying the system only: do not run it on a live database.
   Safe to run twice: each item, stock receipt, asset and the opening entry is added only when it is not there.

   1. Stock items used by NGO health and nutrition programmes (WHO essential medicines, CMAM nutrition commodities,
      medical consumables), each with its unit and reorder level.
   2. Opening stock received into the field stores, with batch numbers and expiry dates
      (a few items are left below their reorder level or close to expiry, so the stock reports have something to show).
   3. Fixed assets in the register, with tag, serial number, office and custodian:
        - organisation-owned assets bought before the system (2024-2025): capitalised by one posted Opening journal entry,
          Dr the category's asset account (one line per asset, linked by AssetId)  Cr 3900 Opening Balance Equity;
        - donor-owned assets bought for the 2026 projects: registered only (they stay an expense of the budget line).
   All amounts are in SDG, the base currency.
   ============================================================ */
USE ERB6;
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF NOT EXISTS (SELECT 1 FROM dbo.AccountingSettings WHERE BaseCurrency = N'SDG')
    THROW 50001, N'This demo script expects the SDG demo database (ERB6_04).', 1;

BEGIN TRAN;

DECLARE @admin INT  = (SELECT UserId FROM dbo.Users WHERE Email = N'admin@demo.org');
DECLARE @sara INT   = (SELECT UserId FROM dbo.Users WHERE Email = N'sara.finance@demo.org');
DECLARE @omar INT   = (SELECT UserId FROM dbo.Users WHERE Email = N'omar.finance@demo.org');
IF @admin IS NULL OR @sara IS NULL OR @omar IS NULL
    THROW 50002, N'The demo users of ERB6_04 are missing.', 1;

-- ------------------------------------------------------------ 1. Stock items
INSERT INTO dbo.StockItems (ItemCode, ItemName, Category, Unit, UnitId, ReorderLevel, IsActive, Notes)
SELECT v.Code, v.Name, v.Cat, u.UnitName, u.UnitId, v.Reorder, 1, v.Notes
FROM (VALUES
    -- Essential medicines (primary health care)
    (N'DRG-001', N'Oral rehydration salts (ORS), low osmolarity, 20.5 g/1 L',      N'Drug',       N'Sachet',  CAST(5000 AS DECIMAL(18,3)), N'Diarrhoea treatment, with zinc'),
    (N'DRG-002', N'Zinc sulfate 20 mg dispersible tablet',                          N'Drug',       N'Tablet',  CAST(10000 AS DECIMAL(18,3)), N'Diarrhoea treatment, 10-day course for children'),
    (N'DRG-003', N'Amoxicillin 250 mg dispersible tablet',                          N'Drug',       N'Tablet',  CAST(20000 AS DECIMAL(18,3)), N'Pneumonia in children; routine antibiotic in SAM'),
    (N'DRG-004', N'Paracetamol 500 mg tablet',                                      N'Drug',       N'Tablet',  CAST(20000 AS DECIMAL(18,3)), NULL),
    (N'DRG-005', N'Paracetamol 120 mg/5 ml oral suspension, 60 ml',                 N'Drug',       N'Bottle',  CAST(500 AS DECIMAL(18,3)), NULL),
    (N'DRG-006', N'Artemether/lumefantrine 20/120 mg tablet (ACT)',                 N'Drug',       N'Tablet',  CAST(6000 AS DECIMAL(18,3)), N'Uncomplicated malaria'),
    (N'DRG-007', N'Malaria rapid diagnostic test (RDT), Pf/Pan',                    N'Drug',       N'Piece',   CAST(2000 AS DECIMAL(18,3)), NULL),
    (N'DRG-008', N'Ferrous sulfate + folic acid 200 mg/0.4 mg tablet',              N'Drug',       N'Tablet',  CAST(15000 AS DECIMAL(18,3)), N'Antenatal care supplementation'),
    (N'DRG-009', N'Vitamin A 200,000 IU capsule',                                   N'Drug',       N'Capsule', CAST(3000 AS DECIMAL(18,3)), N'Supplementation 12-59 months; SAM admission'),
    (N'DRG-010', N'Vitamin A 100,000 IU capsule',                                   N'Drug',       N'Capsule', CAST(1500 AS DECIMAL(18,3)), N'Supplementation 6-11 months'),
    (N'DRG-011', N'Albendazole 400 mg chewable tablet',                             N'Drug',       N'Tablet',  CAST(5000 AS DECIMAL(18,3)), N'Deworming'),
    (N'DRG-012', N'Metronidazole 250 mg tablet',                                    N'Drug',       N'Tablet',  CAST(5000 AS DECIMAL(18,3)), NULL),
    (N'DRG-013', N'Cotrimoxazole 480 mg tablet',                                    N'Drug',       N'Tablet',  CAST(5000 AS DECIMAL(18,3)), NULL),
    (N'DRG-014', N'Gentamicin 40 mg/ml injection, 2 ml',                            N'Drug',       N'Ampoule', CAST(300 AS DECIMAL(18,3)), N'Complicated SAM (stabilisation centre)'),
    (N'DRG-015', N'Oxytocin 10 IU/ml injection, 1 ml',                              N'Drug',       N'Ampoule', CAST(300 AS DECIMAL(18,3)), N'Keep cold (2-8 C)'),
    (N'DRG-016', N'Tetracycline eye ointment 1%, 5 g',                              N'Drug',       N'Tube',    CAST(200 AS DECIMAL(18,3)), NULL),
    (N'DRG-017', N'Ringer lactate 500 ml infusion',                                 N'Drug',       N'Bottle',  CAST(200 AS DECIMAL(18,3)), NULL),
    (N'DRG-018', N'ReSoMal rehydration solution for malnutrition, 84 g',            N'Drug',       N'Sachet',  CAST(200 AS DECIMAL(18,3)), N'Stabilisation centre only'),
    -- Nutrition commodities (CMAM, blanket and targeted supplementary feeding)
    (N'NUT-001', N'RUTF - ready-to-use therapeutic food, peanut paste 92 g',        N'NonMedical', N'Sachet',  CAST(15000 AS DECIMAL(18,3)), N'OTP: severe acute malnutrition. 150 sachets per carton'),
    (N'NUT-002', N'RUSF - ready-to-use supplementary food, 100 g',                  N'NonMedical', N'Sachet',  CAST(10000 AS DECIMAL(18,3)), N'TSFP: moderate acute malnutrition'),
    (N'NUT-003', N'F-75 therapeutic milk, 102.5 g',                                 N'NonMedical', N'Sachet',  CAST(300 AS DECIMAL(18,3)), N'Stabilisation centre, phase 1'),
    (N'NUT-004', N'F-100 therapeutic milk, 114 g',                                  N'NonMedical', N'Sachet',  CAST(300 AS DECIMAL(18,3)), N'Stabilisation centre, transition'),
    (N'NUT-005', N'Super Cereal Plus (CSB++), 1.5 kg bag',                          N'NonMedical', N'Bag',     CAST(500 AS DECIMAL(18,3)), N'Blanket supplementary feeding 6-23 months'),
    (N'NUT-006', N'Micronutrient powder (MNP), 1 g',                                N'NonMedical', N'Sachet',  CAST(10000 AS DECIMAL(18,3)), N'Home fortification'),
    (N'NUT-007', N'Lipid-based nutrient supplement, medium quantity (LNS-MQ), 50 g', N'NonMedical', N'Sachet', CAST(5000 AS DECIMAL(18,3)), NULL),
    (N'NUT-008', N'Fortified vegetable oil, 3 L',                                   N'NonMedical', N'Bottle',  CAST(200 AS DECIMAL(18,3)), N'Pregnant and lactating women ration'),
    -- Medical consumables and screening tools
    (N'MED-001', N'MUAC tape, child, colour-coded',                                 N'NonMedical', N'Piece',   CAST(300 AS DECIMAL(18,3)), N'Screening 6-59 months'),
    (N'MED-002', N'MUAC tape, adult (pregnant and lactating women)',                N'NonMedical', N'Piece',   CAST(100 AS DECIMAL(18,3)), NULL),
    (N'MED-003', N'Examination gloves, latex, medium (box of 100)',                 N'NonMedical', N'Box',     CAST(50 AS DECIMAL(18,3)), NULL),
    (N'MED-004', N'Auto-disable syringe 0.5 ml with needle',                        N'NonMedical', N'Piece',   CAST(2000 AS DECIMAL(18,3)), N'Immunisation'),
    (N'MED-005', N'Safety box for sharps, 5 L',                                     N'NonMedical', N'Piece',   CAST(50 AS DECIMAL(18,3)), NULL),
    (N'MED-006', N'Nasogastric tube CH08',                                          N'NonMedical', N'Piece',   CAST(50 AS DECIMAL(18,3)), N'Stabilisation centre'),
    (N'MED-007', N'Clean delivery kit, individual',                                 N'NonMedical', N'Set',     CAST(100 AS DECIMAL(18,3)), NULL),
    (N'MED-008', N'Long-lasting insecticidal net (LLIN), family size',              N'NonMedical', N'Piece',   CAST(200 AS DECIMAL(18,3)), N'Malaria prevention, pregnant women and under-fives'),
    (N'MED-009', N'Patient register book, CMAM OTP',                                N'NonMedical', N'Piece',   CAST(10 AS DECIMAL(18,3)), NULL),
    (N'MED-010', N'Hand sanitiser 70% alcohol, 500 ml',                             N'NonMedical', N'Bottle',  CAST(50 AS DECIMAL(18,3)), NULL)
) AS v(Code, Name, Cat, UnitName, Reorder, Notes)
JOIN dbo.Units u ON u.UnitName = v.UnitName
WHERE NOT EXISTS (SELECT 1 FROM dbo.StockItems s WHERE s.ItemCode = v.Code);

-- ------------------------------------------------------------ 2. Opening stock (receipts into the field stores)
-- Reference = the delivery note; batch and expiry on every line (required for drugs).
INSERT INTO dbo.StockMovements (StockItemId, LocationId, BatchNumber, ExpiryDate, MovementType, Quantity, MovementDate, Reference, Notes, CreatedById)
SELECT s.StockItemId, l.LocationId, v.Batch, v.Expiry, N'Receipt', v.Qty, v.MovDate, v.Ref, N'Opening stock (demo)', @admin
FROM (VALUES
    -- Kassala Field Office
    (N'DRG-001', N'Kassala Field Office',  N'ORS-24K118',  CAST('2027-08-31' AS DATE), CAST(12000 AS DECIMAL(18,3)), CAST('2026-01-15' AS DATE), N'DN-UNICEF-KSL-0012'),
    (N'DRG-002', N'Kassala Field Office',  N'ZN-24-5531',  CAST('2027-05-31' AS DATE), CAST(30000 AS DECIMAL(18,3)), CAST('2026-01-15' AS DATE), N'DN-UNICEF-KSL-0012'),
    (N'DRG-003', N'Kassala Field Office',  N'AMX-2409-77', CAST('2027-09-30' AS DATE), CAST(40000 AS DECIMAL(18,3)), CAST('2026-01-15' AS DATE), N'DN-UNICEF-KSL-0012'),
    (N'DRG-004', N'Kassala Field Office',  N'PCM-24-3302', CAST('2028-02-29' AS DATE), CAST(50000 AS DECIMAL(18,3)), CAST('2026-01-15' AS DATE), N'DN-UNICEF-KSL-0012'),
    (N'DRG-006', N'Kassala Field Office',  N'AL-2407-219', CAST('2027-01-31' AS DATE), CAST(4800 AS DECIMAL(18,3)),  CAST('2026-02-03' AS DATE), N'DN-SMOH-KSL-0207'),
    (N'DRG-007', N'Kassala Field Office',  N'RDT-24-8812', CAST('2027-03-31' AS DATE), CAST(5000 AS DECIMAL(18,3)),  CAST('2026-02-03' AS DATE), N'DN-SMOH-KSL-0207'),
    (N'DRG-009', N'Kassala Field Office',  N'VA2-2311-05', CAST('2026-12-31' AS DATE), CAST(6000 AS DECIMAL(18,3)),  CAST('2026-01-15' AS DATE), N'DN-UNICEF-KSL-0012'),
    (N'DRG-011', N'Kassala Field Office',  N'ALB-24-0904', CAST('2028-04-30' AS DATE), CAST(10000 AS DECIMAL(18,3)), CAST('2026-01-15' AS DATE), N'DN-UNICEF-KSL-0012'),
    (N'NUT-001', N'Kassala Field Office',  N'RUTF-24-1107',CAST('2027-06-30' AS DATE), CAST(45000 AS DECIMAL(18,3)), CAST('2026-01-20' AS DATE), N'DN-UNICEF-KSL-0019'),
    (N'NUT-006', N'Kassala Field Office',  N'MNP-24-0315', CAST('2027-02-28' AS DATE), CAST(30000 AS DECIMAL(18,3)), CAST('2026-01-20' AS DATE), N'DN-UNICEF-KSL-0019'),
    (N'MED-001', N'Kassala Field Office',  NULL,           NULL,                       CAST(1500 AS DECIMAL(18,3)),  CAST('2026-01-20' AS DATE), N'DN-UNICEF-KSL-0019'),
    (N'MED-008', N'Kassala Field Office',  NULL,           NULL,                       CAST(1200 AS DECIMAL(18,3)),  CAST('2026-02-03' AS DATE), N'DN-SMOH-KSL-0207'),
    -- Nyala Field Office (stabilisation centre and OTP sites)
    (N'DRG-001', N'Nyala Field Office',    N'ORS-24K131',  CAST('2027-10-31' AS DATE), CAST(8000 AS DECIMAL(18,3)),  CAST('2026-02-10' AS DATE), N'DN-UNICEF-NYL-0031'),
    (N'DRG-003', N'Nyala Field Office',    N'AMX-2409-81', CAST('2027-09-30' AS DATE), CAST(30000 AS DECIMAL(18,3)), CAST('2026-02-10' AS DATE), N'DN-UNICEF-NYL-0031'),
    (N'DRG-006', N'Nyala Field Office',    N'AL-2405-188', CAST('2026-12-31' AS DATE), CAST(9000 AS DECIMAL(18,3)),  CAST('2026-02-10' AS DATE), N'DN-UNICEF-NYL-0031'),
    (N'DRG-008', N'Nyala Field Office',    N'IFA-24-2290', CAST('2027-11-30' AS DATE), CAST(36000 AS DECIMAL(18,3)), CAST('2026-02-10' AS DATE), N'DN-UNICEF-NYL-0031'),
    (N'DRG-009', N'Nyala Field Office',    N'VA2-2403-11', CAST('2027-03-31' AS DATE), CAST(4000 AS DECIMAL(18,3)),  CAST('2026-02-10' AS DATE), N'DN-UNICEF-NYL-0031'),
    (N'DRG-010', N'Nyala Field Office',    N'VA1-2403-07', CAST('2027-03-31' AS DATE), CAST(1000 AS DECIMAL(18,3)),  CAST('2026-02-10' AS DATE), N'DN-UNICEF-NYL-0031'),
    (N'DRG-014', N'Nyala Field Office',    N'GEN-24-0612', CAST('2027-06-30' AS DATE), CAST(600 AS DECIMAL(18,3)),   CAST('2026-02-10' AS DATE), N'DN-UNICEF-NYL-0031'),
    (N'DRG-015', N'Nyala Field Office',    N'OXY-2408-44', CAST('2027-02-28' AS DATE), CAST(400 AS DECIMAL(18,3)),   CAST('2026-02-10' AS DATE), N'DN-UNICEF-NYL-0031'),
    (N'DRG-017', N'Nyala Field Office',    N'RL-24-7781',  CAST('2028-06-30' AS DATE), CAST(480 AS DECIMAL(18,3)),   CAST('2026-02-10' AS DATE), N'DN-UNICEF-NYL-0031'),
    (N'DRG-018', N'Nyala Field Office',    N'RSM-24-0102', CAST('2027-01-31' AS DATE), CAST(150 AS DECIMAL(18,3)),   CAST('2026-02-10' AS DATE), N'DN-UNICEF-NYL-0031'),
    (N'NUT-001', N'Nyala Field Office',    N'RUTF-24-1188',CAST('2027-07-31' AS DATE), CAST(60000 AS DECIMAL(18,3)), CAST('2026-02-12' AS DATE), N'DN-UNICEF-NYL-0034'),
    (N'NUT-002', N'Nyala Field Office',    N'RUSF-24-0921',CAST('2027-03-31' AS DATE), CAST(36000 AS DECIMAL(18,3)), CAST('2026-02-12' AS DATE), N'DN-WFP-NYL-0108'),
    (N'NUT-003', N'Nyala Field Office',    N'F75-24-0610', CAST('2027-04-30' AS DATE), CAST(960 AS DECIMAL(18,3)),   CAST('2026-02-12' AS DATE), N'DN-UNICEF-NYL-0034'),
    (N'NUT-004', N'Nyala Field Office',    N'F100-24-0611',CAST('2027-04-30' AS DATE), CAST(240 AS DECIMAL(18,3)),   CAST('2026-02-12' AS DATE), N'DN-UNICEF-NYL-0034'),
    (N'NUT-005', N'Nyala Field Office',    N'CSB-25-0114', CAST('2027-01-31' AS DATE), CAST(2400 AS DECIMAL(18,3)),  CAST('2026-02-12' AS DATE), N'DN-WFP-NYL-0108'),
    (N'NUT-008', N'Nyala Field Office',    N'OIL-25-0201', CAST('2027-08-31' AS DATE), CAST(800 AS DECIMAL(18,3)),   CAST('2026-02-12' AS DATE), N'DN-WFP-NYL-0108'),
    (N'MED-001', N'Nyala Field Office',    NULL,           NULL,                       CAST(2000 AS DECIMAL(18,3)),  CAST('2026-02-12' AS DATE), N'DN-UNICEF-NYL-0034'),
    (N'MED-002', N'Nyala Field Office',    NULL,           NULL,                       CAST(500 AS DECIMAL(18,3)),   CAST('2026-02-12' AS DATE), N'DN-UNICEF-NYL-0034'),
    (N'MED-003', N'Nyala Field Office',    NULL,           NULL,                       CAST(40 AS DECIMAL(18,3)),    CAST('2026-02-12' AS DATE), N'DN-UNICEF-NYL-0034'),
    (N'MED-006', N'Nyala Field Office',    NULL,           NULL,                       CAST(200 AS DECIMAL(18,3)),   CAST('2026-02-12' AS DATE), N'DN-UNICEF-NYL-0034'),
    (N'MED-009', N'Nyala Field Office',    NULL,           NULL,                       CAST(30 AS DECIMAL(18,3)),    CAST('2026-02-12' AS DATE), N'DN-UNICEF-NYL-0034'),
    -- El Obeid Field Office (supplementary feeding)
    (N'NUT-002', N'El Obeid Field Office', N'RUSF-24-0930',CAST('2027-03-31' AS DATE), CAST(24000 AS DECIMAL(18,3)), CAST('2026-03-02' AS DATE), N'DN-WFP-EOB-0044'),
    (N'NUT-005', N'El Obeid Field Office', N'CSB-25-0122', CAST('2027-01-31' AS DATE), CAST(1800 AS DECIMAL(18,3)),  CAST('2026-03-02' AS DATE), N'DN-WFP-EOB-0044'),
    (N'NUT-007', N'El Obeid Field Office', N'LNS-24-1015', CAST('2027-04-30' AS DATE), CAST(20000 AS DECIMAL(18,3)), CAST('2026-03-02' AS DATE), N'DN-WFP-EOB-0044'),
    (N'NUT-008', N'El Obeid Field Office', N'OIL-25-0207', CAST('2027-08-31' AS DATE), CAST(600 AS DECIMAL(18,3)),   CAST('2026-03-02' AS DATE), N'DN-WFP-EOB-0044'),
    (N'MED-001', N'El Obeid Field Office', NULL,           NULL,                       CAST(800 AS DECIMAL(18,3)),   CAST('2026-03-02' AS DATE), N'DN-WFP-EOB-0044'),
    (N'DRG-011', N'El Obeid Field Office', N'ALB-24-0911', CAST('2028-04-30' AS DATE), CAST(4000 AS DECIMAL(18,3)),  CAST('2026-03-02' AS DATE), N'DN-SMOH-EOB-0015'),
    -- Port Sudan Office (central store)
    (N'DRG-004', N'Port Sudan Office',     N'PCM-24-3310', CAST('2028-02-29' AS DATE), CAST(100000 AS DECIMAL(18,3)),CAST('2026-01-08' AS DATE), N'DN-UNICEF-PZU-0003'),
    (N'DRG-005', N'Port Sudan Office',     N'PCS-24-1201', CAST('2026-11-30' AS DATE), CAST(1200 AS DECIMAL(18,3)),  CAST('2026-01-08' AS DATE), N'DN-UNICEF-PZU-0003'),
    (N'DRG-012', N'Port Sudan Office',     N'MTZ-24-0505', CAST('2027-05-31' AS DATE), CAST(20000 AS DECIMAL(18,3)), CAST('2026-01-08' AS DATE), N'DN-UNICEF-PZU-0003'),
    (N'DRG-013', N'Port Sudan Office',     N'CTX-24-0717', CAST('2027-07-31' AS DATE), CAST(20000 AS DECIMAL(18,3)), CAST('2026-01-08' AS DATE), N'DN-UNICEF-PZU-0003'),
    (N'DRG-016', N'Port Sudan Office',     N'TEO-24-0333', CAST('2027-03-31' AS DATE), CAST(1000 AS DECIMAL(18,3)),  CAST('2026-01-08' AS DATE), N'DN-UNICEF-PZU-0003'),
    (N'MED-003', N'Port Sudan Office',     NULL,           NULL,                       CAST(300 AS DECIMAL(18,3)),   CAST('2026-01-08' AS DATE), N'DN-UNICEF-PZU-0003'),
    (N'MED-004', N'Port Sudan Office',     NULL,           NULL,                       CAST(1500 AS DECIMAL(18,3)),  CAST('2026-01-08' AS DATE), N'DN-UNICEF-PZU-0003'),
    (N'MED-005', N'Port Sudan Office',     NULL,           NULL,                       CAST(120 AS DECIMAL(18,3)),   CAST('2026-01-08' AS DATE), N'DN-UNICEF-PZU-0003'),
    (N'MED-007', N'Port Sudan Office',     NULL,           NULL,                       CAST(600 AS DECIMAL(18,3)),   CAST('2026-01-08' AS DATE), N'DN-UNICEF-PZU-0003'),
    (N'MED-010', N'Port Sudan Office',     NULL,           NULL,                       CAST(240 AS DECIMAL(18,3)),   CAST('2026-01-08' AS DATE), N'DN-UNICEF-PZU-0003')
) AS v(Code, Office, Batch, Expiry, Qty, MovDate, Ref)
JOIN dbo.StockItems s ON s.ItemCode = v.Code
JOIN dbo.Locations l ON l.LocationName = v.Office
WHERE NOT EXISTS (SELECT 1 FROM dbo.StockMovements m
                  WHERE m.StockItemId = s.StockItemId AND m.LocationId = l.LocationId AND m.MovementType = N'Receipt'
                    AND m.Reference = v.Ref AND ISNULL(m.BatchNumber, N'') = ISNULL(v.Batch, N''));

-- ------------------------------------------------------------ 3. Fixed assets
-- The serial number identifies a demo asset (an asset is added only when its serial number is not in the register).
DECLARE @assets TABLE (
    Seq INT IDENTITY(1,1), AssetName NVARCHAR(200), Category NVARCHAR(100), Serial NVARCHAR(100), Brand NVARCHAR(100),
    PurchaseDate DATE, Cost DECIMAL(18,2), Salvage DECIMAL(18,2), Supplier NVARCHAR(200), ProjectCode NVARCHAR(50), BudgetCode NVARCHAR(20),
    Office NVARCHAR(100), Custodian NVARCHAR(200), Ownership NVARCHAR(20), Condition NVARCHAR(20), Status NVARCHAR(20), Notes NVARCHAR(1000));

INSERT INTO @assets (AssetName, Category, Serial, Brand, PurchaseDate, Cost, Salvage, Supplier, ProjectCode, BudgetCode, Office, Custodian, Ownership, Condition, Status, Notes)
VALUES
    -- Organisation-owned, bought before the system: capitalised by the opening entry
    (N'Field vehicle - Land Cruiser hardtop, mobile clinic',  N'Vehicles',                       N'JTELV71J-60-4417852', N'Toyota Land Cruiser 79 Hardtop',  '2024-03-18', 165000000, 30000000, N'Al-Amal Trading Co.', NULL, NULL, N'Nyala Field Office',     N'layla.pm@demo.org',         N'Organisation', N'Good', N'Active',   N'Plate DRF 2-4417. Used for mobile health and nutrition outreach.'),
    (N'Field vehicle - Hilux double cabin',                    N'Vehicles',                       N'MR0FB3CD-10-0938821', N'Toyota Hilux 2.4 D-4D',           '2025-02-06', 118000000, 20000000, N'Al-Amal Trading Co.', NULL, NULL, N'Kassala Field Office',   N'yousif.am@demo.org',        N'Organisation', N'Good', N'Active',   N'Plate KSL 1-0938.'),
    (N'Motorcycle - outreach team',                            N'Vehicles',                       N'LBPKE1290R0024561',   N'Yamaha AG125',                    '2025-04-22',   7200000,   800000, N'Al-Amal Trading Co.', NULL, NULL, N'El Obeid Field Office',  N'ahmed.staff@demo.org',      N'Organisation', N'Fair', N'InRepair', N'Clutch replaced; back at the garage for the gearbox.'),
    (N'Solar direct-drive vaccine refrigerator',               N'Medical Equipment',              N'VLS054-SDD-21877',    N'Vestfrost VLS 054A SDD',          '2024-09-10',  14400000,        0, NULL,                  NULL, NULL, N'Nyala Field Office',     N'mona.staff@demo.org',       N'Organisation', N'Good', N'Active',   N'WHO PQS E003. Temperature log kept daily.'),
    (N'Electronic mother-child weighing scale',                N'Medical Equipment',              N'SECA874-5873120445',  N'SECA 874 dr',                     '2024-09-10',    720000,        0, NULL,                  NULL, NULL, N'Nyala Field Office',     N'mona.staff@demo.org',       N'Organisation', N'Good', N'Active',   N'OTP site Kalma. Calibrated 2026-06.'),
    (N'Haemoglobin analyser',                                  N'Medical Equipment',              N'HC301-2410-33872',    N'HemoCue Hb 301',                  '2024-11-25',   1560000,        0, NULL,                  NULL, NULL, N'Kassala Field Office',   N'mona.staff@demo.org',       N'Organisation', N'Good', N'Active',   N'Anaemia screening at antenatal care.'),
    (N'Oxygen concentrator 10 L',                              N'Medical Equipment',              N'NV10-24F-008741',     N'Nuvo Lite 10',                    '2025-01-14',   3840000,   300000, NULL,                  NULL, NULL, N'Nyala Field Office',     N'mona.staff@demo.org',       N'Organisation', N'Good', N'Active',   N'Stabilisation centre.'),
    (N'Steam autoclave 23 L',                                  N'Medical Equipment',              N'MLA23-2025-1129',     N'Melag Vacuklav 23 B+',            '2025-03-03',   4680000,   400000, NULL,                  NULL, NULL, N'Kassala Field Office',   N'mona.staff@demo.org',       N'Organisation', N'Good', N'Active',   NULL),
    (N'Diesel generator 20 kVA',                               N'Generators and Solar Equipment', N'P22-3-GJ1182U',       N'Perkins FG Wilson P22-3',         '2024-06-02',  21600000,  2000000, N'Al-Amal Trading Co.', NULL, NULL, N'Nyala Field Office',     N'yousif.am@demo.org',        N'Organisation', N'Fair', N'Active',   N'Backup power for the office and the vaccine store.'),
    (N'Laptop - nutrition information officer',                N'Computers and IT Equipment',     N'5CD4198XQ2',          N'HP ProBook 450 G10',              '2025-05-12',   2160000,        0, N'Nile Tech Computers', NULL, NULL, N'Khartoum - Head Office', N'sara.finance@demo.org',     N'Organisation', N'Good', N'Active',   NULL),
    (N'Laptop - health coordinator',                           N'Computers and IT Equipment',     N'5CD4198XR7',          N'HP ProBook 450 G10',              '2025-05-12',   2160000,        0, N'Nile Tech Computers', NULL, NULL, N'Khartoum - Head Office', N'layla.pm@demo.org',         N'Organisation', N'Good', N'Active',   NULL),
    (N'Satellite phone',                                       N'Communication Equipment',        N'TH-XT-354860087',     N'Thuraya XT-PRO',                  '2024-08-19',   1920000,        0, N'Sudanet Communications', NULL, NULL, N'Nyala Field Office', N'layla.pm@demo.org',      N'Organisation', N'Good', N'Active',   N'Security communication.'),
    (N'Multifunction photocopier',                             N'Office Equipment',               N'XVB61203845',         N'Canon imageRUNNER 2425',          '2024-04-07',   3360000,   200000, N'Red Sea Stationery',  NULL, NULL, N'Port Sudan Office',      N'huda.procurement@demo.org', N'Organisation', N'Fair', N'Active',   NULL),
    -- Donor-owned, bought for the 2026 projects: registered only (title stays with the donor)
    (N'Portable water quality photometer kit',                 N'Project and Field Equipment',    N'WAG-PTW10-26-0412',   N'Palintest Wagtech Potalab+',      '2026-03-16',  16800000,        0, N'Kassala Water Works Supplies', N'UNICEF-WASH-2026', N'U6', N'Kassala Field Office', N'mona.staff@demo.org', N'Donor', N'New', N'Active', N'UNICEF title. Free chlorine, turbidity and E. coli testing at water points.'),
    (N'Portable water quality photometer kit',                 N'Project and Field Equipment',    N'WAG-PTW10-26-0413',   N'Palintest Wagtech Potalab+',      '2026-03-16',  16800000,        0, N'Kassala Water Works Supplies', N'UNICEF-WASH-2026', N'U6', N'Port Sudan Office',    N'huda.procurement@demo.org', N'Donor', N'New', N'Active', N'UNICEF title.'),
    (N'Motorcycle - post-distribution monitoring',             N'Vehicles',                       N'LBPKE1290S0031007',   N'Yamaha AG125',                    '2026-04-09',   7800000,        0, N'Al-Amal Trading Co.', N'WFP-FSL-2026', N'F6', N'Nyala Field Office',        N'ahmed.staff@demo.org', N'Donor', N'Good', N'Active', N'WFP title; return or transfer at project end.'),
    (N'Tablet - monitoring data collection (KoBo)',            N'Computers and IT Equipment',     N'R9WT40A1KQM',         N'Samsung Galaxy Tab A9+',          '2026-04-20',    780000,        0, N'Nile Tech Computers', N'WFP-FSL-2026', N'F6', N'Nyala Field Office',         N'ahmed.staff@demo.org', N'Donor', N'Good', N'Active', N'WFP title.'),
    (N'Tablet - monitoring data collection (KoBo)',            N'Computers and IT Equipment',     N'R9WT40A1KRB',         N'Samsung Galaxy Tab A9+',          '2026-04-20',    780000,        0, N'Nile Tech Computers', N'WFP-FSL-2026', N'F6', N'El Obeid Field Office',      N'ahmed.staff@demo.org', N'Donor', N'Good', N'Active', N'WFP title.'),
    (N'Solar kit for learning space',                          N'Generators and Solar Equipment', N'SLK-600W-26-1187',    N'Victron 600 W off-grid kit',      '2026-05-05',   5184000,        0, N'Darfur Building Contractors', N'UNESCO-EDU-2026', N'E4', N'Nyala Field Office', N'yousif.am@demo.org', N'Donor', N'New', N'Active', N'UNESCO title. Lights and a fan for the temporary learning space.');

DECLARE @prefix NVARCHAR(10) = N'FA-2026-';
DECLARE @nextTag INT = ISNULL((SELECT MAX(TRY_CAST(SUBSTRING(AssetTag, LEN(@prefix) + 1, 10) AS INT))
                               FROM dbo.FixedAssets WHERE AssetTag LIKE @prefix + N'%'), 0);

INSERT INTO dbo.FixedAssets (AssetTag, AssetName, CategoryId, SerialNumber, Brand, PurchaseDate, Cost, Currency, ExchangeRate, SalvageValue,
                             UsefulLifeMonths, SupplierId, ProjectId, BudgetLineId, LocationId, CustodianId, OwnershipType, Condition, Status,
                             Notes, CreatedById)
SELECT @prefix + RIGHT(N'0000' + CAST(@nextTag + ROW_NUMBER() OVER (ORDER BY a.Seq) AS NVARCHAR(10)), 4),
       a.AssetName, c.CategoryId, a.Serial, a.Brand, a.PurchaseDate, a.Cost, N'SDG', 1, a.Salvage,
       c.DefaultUsefulLifeMonths, s.SupplierId, p.ProjectId, b.BudgetLineId, l.LocationId, u.UserId, a.Ownership, a.Condition, a.Status,
       a.Notes, @admin
FROM @assets a
JOIN dbo.AssetCategories c ON c.CategoryName = a.Category
JOIN dbo.Locations l       ON l.LocationName = a.Office
JOIN dbo.Users u           ON u.Email = a.Custodian
LEFT JOIN dbo.Suppliers s  ON s.SupplierName = a.Supplier
LEFT JOIN dbo.Projects p   ON p.ProjectCode = a.ProjectCode
LEFT JOIN dbo.BudgetLines b ON b.ProjectId = p.ProjectId AND b.BudgetCode = a.BudgetCode
WHERE NOT EXISTS (SELECT 1 FROM dbo.FixedAssets x WHERE x.SerialNumber = a.Serial);

-- Opening entry: Dr asset account of the category (one line per organisation-owned demo asset), Cr 3900 Opening Balance Equity.
DECLARE @openingText NVARCHAR(200) = N'Opening balance of fixed assets bought before the system (demo)';
IF NOT EXISTS (SELECT 1 FROM dbo.JournalEntries WHERE Description = @openingText AND Status <> N'Reversed')
BEGIN
    DECLARE @jePrefix NVARCHAR(10) = N'JE-2026-';
    DECLARE @jeNumber NVARCHAR(30) = @jePrefix + RIGHT(N'0000' + CAST(ISNULL((SELECT MAX(TRY_CAST(SUBSTRING(JENumber, LEN(@jePrefix) + 1, 10) AS INT))
                                    FROM dbo.JournalEntries WHERE JENumber LIKE @jePrefix + N'%'), 0) + 1 AS NVARCHAR(10)), 4);
    DECLARE @equity INT = (SELECT AccountId FROM dbo.ChartOfAccounts WHERE AccountCode = N'3900' AND IsPostable = 1);
    IF @equity IS NULL THROW 50003, N'Account 3900 Opening Balance Equity is missing.', 1;

    DECLARE @lines TABLE (N INT IDENTITY(1,1), AccountId INT, LocationId INT, AssetId INT, Description NVARCHAR(500), Amount DECIMAL(18,2));
    INSERT INTO @lines (AccountId, LocationId, AssetId, Description, Amount)
    SELECT c.AssetAccountId, f.LocationId, f.AssetId, f.AssetTag + N' ' + f.AssetName, f.CostBase
    FROM dbo.FixedAssets f
    JOIN @assets a ON a.Serial = f.SerialNumber
    JOIN dbo.AssetCategories c ON c.CategoryId = f.CategoryId
    WHERE f.OwnershipType = N'Organisation' AND f.Cost > 0
      AND NOT EXISTS (SELECT 1 FROM dbo.JournalEntryLines j WHERE j.AssetId = f.AssetId)
    ORDER BY f.AssetTag;

    IF EXISTS (SELECT 1 FROM @lines)
    BEGIN
        IF EXISTS (SELECT 1 FROM @lines WHERE AccountId IS NULL) THROW 50004, N'An asset category has no asset account.', 1;
        DECLARE @total DECIMAL(18,2) = (SELECT SUM(Amount) FROM @lines);

        -- made as a draft, then posted once its lines are in (TR_JE_Protect checks the balance on posting)
        INSERT INTO dbo.JournalEntries (JENumber, EntryDate, JEType, Description, Status, CreatedById)
        VALUES (@jeNumber, '2026-01-01', N'Opening', @openingText, N'Draft', @sara);
        DECLARE @jeId INT = SCOPE_IDENTITY();

        INSERT INTO dbo.JournalEntryLines (JEId, LineNumber, AccountId, LocationId, AssetId, Description, Currency, ExchangeRate, DebitAmount, CreditAmount, DebitBase, CreditBase)
        SELECT @jeId, N, AccountId, LocationId, AssetId, Description, N'SDG', 1, Amount, 0, Amount, 0 FROM @lines;

        INSERT INTO dbo.JournalEntryLines (JEId, LineNumber, AccountId, Description, Currency, ExchangeRate, DebitAmount, CreditAmount, DebitBase, CreditBase)
        VALUES (@jeId, (SELECT MAX(N) FROM @lines) + 1, @equity, N'Opening balance equity - fixed assets', N'SDG', 1, 0, @total, 0, @total);

        UPDATE dbo.JournalEntries SET Status = N'Posted', PostedById = @omar, PostedAt = SYSDATETIME() WHERE JEId = @jeId;
    END
END

COMMIT;

-- ------------------------------------------------------------ Quick check
SELECT s.Category, COUNT(*) AS Items,
       SUM(CASE WHEN ISNULL(h.OnHand, 0) <= s.ReorderLevel THEN 1 ELSE 0 END) AS AtOrBelowReorder
FROM dbo.StockItems s
OUTER APPLY (SELECT SUM(m.Quantity) AS OnHand FROM dbo.StockMovements m WHERE m.StockItemId = s.StockItemId) h
GROUP BY s.Category;

SELECT f.AssetTag, f.AssetName, c.CategoryName, f.OwnershipType, f.Status, l.LocationName, f.CostBase,
       (SELECT TOP 1 j.JENumber FROM dbo.JournalEntryLines jl JOIN dbo.JournalEntries j ON j.JEId = jl.JEId WHERE jl.AssetId = f.AssetId) AS JournalEntry
FROM dbo.FixedAssets f JOIN dbo.AssetCategories c ON c.CategoryId = f.CategoryId LEFT JOIN dbo.Locations l ON l.LocationId = f.LocationId
ORDER BY f.AssetTag;
