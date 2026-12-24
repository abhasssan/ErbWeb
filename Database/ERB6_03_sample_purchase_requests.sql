/* ============================================================
   ERB6 - sample purchase requests. Run AFTER ERB6_01_full_database.sql and ERB6_02_sample_data.sql.
   For trying the system only: do not run it on a live database.
   Safe to run twice: a request that is already there (same "Old system ref") is skipped.

   498 purchase requests with 799 items, taken from an older system and fitted to the sample data:
     - every item is booked to one of the sample budget lines (by what it is: transport, staff, training, ...);
       the items of one request use the lines of one project, so they share its currency
     - amounts were converted from SDG and scaled so that, all together, they commit about 70% of
       what each budget line had available (office supplies A1 is left alone: it is almost used up)
     - 349 requests (70%, the smaller ones) are direct purchases, the rest go through a purchase order
     - every request went through the "PR standard route": signed by the requester, the budget approver
       and the project manager (WASH, EDU) or the admin manager (ADM); all are Approved, so their value
       is committed on the budget, as the web app does on the last approval
     - dates run from January to November 2026, in the order of the old request numbers
   The script stops, and changes nothing, if a budget line does not have enough available.
   ============================================================ */
USE ERB6;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID('tempdb..#pr') IS NOT NULL DROP TABLE #pr;
IF OBJECT_ID('tempdb..#item') IS NOT NULL DROP TABLE #item;
CREATE TABLE #pr (
    Ref INT PRIMARY KEY, DocDate DATE NOT NULL, CreatedAt DATETIME2 NOT NULL, SubmittedAt DATETIME2 NOT NULL,
    Step2OpenedAt DATETIME2 NOT NULL, Step2SignedAt DATETIME2 NOT NULL, Step3OpenedAt DATETIME2 NOT NULL, Step3SignedAt DATETIME2 NOT NULL,
    Justification NVARCHAR(2000) NOT NULL, Priority NVARCHAR(20) NOT NULL, LocationName NVARCHAR(200) NOT NULL, ProjectCode NVARCHAR(50) NOT NULL,
    FulfilmentType NVARCHAR(40) NOT NULL, RequesterEmail NVARCHAR(200) NOT NULL, ApproverRole NVARCHAR(100) NOT NULL);
CREATE TABLE #item (
    Ref INT NOT NULL, LineNumber INT NOT NULL, BudgetCode NVARCHAR(20) NOT NULL, ItemDescription NVARCHAR(500) NOT NULL,
    Unit NVARCHAR(50) NULL, Quantity DECIMAL(18,3) NOT NULL, UnitPrice DECIMAL(18,2) NOT NULL, PRIMARY KEY (Ref, LineNumber));
INSERT INTO #pr VALUES
    (2102, '2026-01-04', '2026-01-04T08:46:00', '2026-01-04T09:05:00', '2026-01-05T09:05:00', '2026-01-05T09:15:00', '2026-01-05T13:26:00', '2026-01-05T13:55:00', N'Deploy Mobile Teams to Provide and integrated Nutrition and Health interventions
Old system ref: 2102', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2109, '2026-01-04', '2026-01-04T08:57:00', '2026-01-04T10:29:00', '2026-01-04T14:15:00', '2026-01-04T14:29:00', '2026-01-05T14:13:00', '2026-01-05T14:27:00', N'Print
Old system ref: 2109', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2110, '2026-01-04', '2026-01-04T09:25:00', '2026-01-04T10:29:00', '2026-01-04T11:20:00', '2026-01-04T12:01:00', '2026-01-05T12:48:00', '2026-01-05T13:05:00', N'Print out letter
Old system ref: 2110', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2111, '2026-01-05', '2026-01-05T08:29:00', '2026-01-05T09:55:00', '2026-01-06T14:13:00', '2026-01-06T14:40:00', '2026-01-06T15:38:00', '2026-01-07T08:07:00', N'Stationary for office
Old system ref: 2111', N'Normal', N'Kassala Field Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2114, '2026-01-05', '2026-01-05T12:59:00', '2026-01-05T14:23:00', '2026-01-06T14:17:00', '2026-01-06T14:27:00', '2026-01-06T15:23:00', '2026-01-06T15:36:00', N'ED-CMR ROVING tem Shaira Eldihin Alfardos staff Incentives for June 2025
Old system ref: 2114', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2115, '2026-01-06', '2026-01-06T12:30:00', '2026-01-06T12:35:00', '2026-01-07T12:46:00', '2026-01-07T13:26:00', '2026-01-11T08:44:00', '2026-01-11T09:00:00', N'ED- Staff incentives for Mobile clinic Eldeain, Khazan Alfarduse, Assalaya month of june 2025
Old system ref: 2115', N'Normal', N'Port Sudan Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (2117, '2026-01-06', '2026-01-06T08:08:00', '2026-01-06T08:18:00', '2026-01-07T12:05:00', '2026-01-07T12:37:00', '2026-01-07T14:38:00', '2026-01-07T14:49:00', N'Printing Banner for Activity Implemination
Old system ref: 2117', N'Normal', N'Khartoum - Head Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2118, '2026-01-07', '2026-01-07T09:35:00', '2026-01-07T10:54:00', '2026-01-07T13:20:00', '2026-01-07T13:24:00', '2026-01-08T14:36:00', '2026-01-08T14:57:00', N'Cash For Personal Heigyn Items Beneficiaries
Old system ref: 2118', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (2119, '2026-01-07', '2026-01-07T10:18:00', '2026-01-07T11:44:00', '2026-01-08T13:17:00', '2026-01-08T13:29:00', '2026-01-08T14:00:00', '2026-01-08T14:15:00', N'Cash For Personal Heigyn items Beneficiaries
Old system ref: 2119', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (2121, '2026-01-08', '2026-01-08T08:22:00', '2026-01-08T09:49:00', '2026-01-08T11:11:00', '2026-01-08T11:35:00', '2026-01-08T12:05:00', '2026-01-08T12:37:00', N'Cash For Personal Heigyn items Beneficiaries
Old system ref: 2121', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (2127, '2026-01-08', '2026-01-08T10:49:00', '2026-01-08T11:51:00', '2026-01-08T12:18:00', '2026-01-08T12:59:00', '2026-01-08T13:30:00', '2026-01-08T13:32:00', N'Stationaries For Training Of Data Collection
Old system ref: 2127', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'huda.procurement@demo.org', N'Admin Manager'),
    (2131, '2026-01-08', '2026-01-08T11:35:00', '2026-01-08T11:43:00', '2026-01-12T09:26:00', '2026-01-12T10:12:00', '2026-01-13T09:17:00', '2026-01-13T09:33:00', N'Printing CMAM Cards
Old system ref: 2131', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2134, '2026-01-11', '2026-01-11T08:14:00', '2026-01-11T09:01:00', '2026-01-11T11:25:00', '2026-01-11T11:47:00', '2026-01-12T15:44:00', '2026-01-13T08:06:00', N'Car rental for mobile clinic Nitga Locality
Old system ref: 2134', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2135, '2026-01-11', '2026-01-11T09:38:00', '2026-01-11T11:27:00', '2026-01-12T12:23:00', '2026-01-12T13:00:00', '2026-01-12T13:37:00', '2026-01-12T14:12:00', N'Supply Transportation From Dirbat to Taiba , Jawa , Komi , Dara and Sorc
Old system ref: 2135', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (2136, '2026-01-12', '2026-01-12T09:49:00', '2026-01-12T11:15:00', '2026-01-12T13:57:00', '2026-01-12T14:03:00', '2026-01-13T13:00:00', '2026-01-13T13:14:00', N'AlManar comp building Materials
Old system ref: 2136', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (2137, '2026-01-12', '2026-01-12T08:49:00', '2026-01-12T09:09:00', '2026-01-12T12:38:00', '2026-01-12T13:08:00', '2026-01-13T12:59:00', '2026-01-13T13:38:00', N'Supply Transportation From Buram to Alnadief , Kondi , Tagreeba , Kewara , Amango and Henaga
Old system ref: 2137', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2138, '2026-01-13', '2026-01-13T11:41:00', '2026-01-13T13:08:00', '2026-01-14T09:42:00', '2026-01-14T10:10:00', '2026-01-18T09:01:00', '2026-01-18T09:27:00', N'Building Toilet with local materials the comp
Old system ref: 2138', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (2139, '2026-01-13', '2026-01-13T09:53:00', '2026-01-13T11:44:00', '2026-01-13T12:27:00', '2026-01-13T12:39:00', '2026-01-14T08:52:00', '2026-01-14T08:55:00', N'Supply Transportation From Supply Transportation From Nitaga , Negaa , Bangadeed , Taisha , Kerakeer and Umalkhairat
Old system ref: 2139', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (2140, '2026-01-14', '2026-01-14T11:15:00', '2026-01-14T12:08:00', '2026-01-14T13:50:00', '2026-01-14T14:39:00', '2026-01-15T08:45:00', '2026-01-15T08:51:00', N'Supply Transportation From Supply Transportation From Nyala To Buram
Old system ref: 2140', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2141, '2026-01-14', '2026-01-14T09:46:00', '2026-01-14T11:17:00', '2026-01-15T15:43:00', '2026-01-15T15:45:00', '2026-01-18T08:42:00', '2026-01-18T09:15:00', N'Supply Transportation From Supply Transportation FromDirbat To Soni
Old system ref: 2141', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2144, '2026-01-15', '2026-01-15T09:18:00', '2026-01-15T11:09:00', '2026-01-18T15:52:00', '2026-01-19T08:07:00', '2026-01-20T08:26:00', '2026-01-20T08:52:00', N'Vehicle Rental For NIDO Office
Old system ref: 2144', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2145, '2026-01-15', '2026-01-15T09:03:00', '2026-01-15T09:42:00', '2026-01-15T12:43:00', '2026-01-15T12:46:00', '2026-01-18T08:29:00', '2026-01-18T09:06:00', N'Office rent from february and march 2025
Old system ref: 2145', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (2146, '2026-01-15', '2026-01-15T12:17:00', '2026-01-15T12:37:00', '2026-01-19T09:54:00', '2026-01-19T10:04:00', '2026-01-19T14:43:00', '2026-01-19T15:06:00', N'Transportation cost for referral cases 12 persoun
Old system ref: 2146', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (2147, '2026-01-18', '2026-01-18T11:55:00', '2026-01-18T12:14:00', '2026-01-19T13:20:00', '2026-01-19T13:40:00', '2026-01-21T10:55:00', '2026-01-21T11:13:00', N'Fuel For car 2 month february and march 2025
Old system ref: 2147', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (2154, '2026-01-18', '2026-01-18T13:18:00', '2026-01-18T14:16:00', '2026-01-19T14:33:00', '2026-01-19T15:20:00', '2026-01-21T11:33:00', '2026-01-21T11:39:00', N'Implementation of MDSR
Old system ref: 2154', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (2156, '2026-01-19', '2026-01-19T08:00:00', '2026-01-19T08:25:00', '2026-01-20T14:32:00', '2026-01-20T15:08:00', '2026-01-21T13:23:00', '2026-01-21T13:47:00', N'Cost Of Audit
Old system ref: 2156', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'huda.procurement@demo.org', N'Admin Manager'),
    (2157, '2026-01-19', '2026-01-19T08:41:00', '2026-01-19T10:30:00', '2026-01-21T08:58:00', '2026-01-21T09:42:00', '2026-01-21T12:33:00', '2026-01-21T12:47:00', N'Staff Life Cost for The Month of July
Old system ref: 2157', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2158, '2026-01-20', '2026-01-20T11:23:00', '2026-01-20T13:16:00', '2026-01-22T09:39:00', '2026-01-22T10:16:00', '2026-01-22T14:42:00', '2026-01-22T14:56:00', N'COST ALLOCATIONS
Old system ref: 2158', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (2159, '2026-01-20', '2026-01-20T12:25:00', '2026-01-20T12:58:00', '2026-01-22T10:19:00', '2026-01-22T10:52:00', '2026-01-22T13:58:00', '2026-01-22T14:10:00', N'7.July UNHCR STAFF incentivces and salaries June-2025
Old system ref: 2159', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'huda.procurement@demo.org', N'Admin Manager'),
    (2160, '2026-01-21', '2026-01-21T12:35:00', '2026-01-21T13:53:00', '2026-01-21T15:25:00', '2026-01-21T15:47:00', '2026-01-25T11:55:00', '2026-01-25T12:30:00', N'SHF Staff Salaries The Month Of July - 2025
Old system ref: 2160', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (2162, '2026-01-21', '2026-01-21T13:14:00', '2026-01-21T15:07:00', '2026-01-22T14:17:00', '2026-01-22T15:01:00', '2026-01-26T13:33:00', '2026-01-26T13:40:00', N'ED UNICEF Nutrition Staff Salaries Payroll
Old system ref: 2162', N'Normal', N'El Obeid Field Office', N'ADM-2026', N'PO', N'huda.procurement@demo.org', N'Admin Manager'),
    (2163, '2026-01-22', '2026-01-22T09:09:00', '2026-01-22T10:26:00', '2026-01-25T10:06:00', '2026-01-25T10:41:00', '2026-01-25T12:38:00', '2026-01-25T13:10:00', N'7.July UNHCR STAFF incentivces and salaries June-2025
Old system ref: 2163', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (2164, '2026-01-22', '2026-01-22T10:52:00', '2026-01-22T12:19:00', '2026-01-22T15:35:00', '2026-01-25T08:02:00', '2026-01-26T11:56:00', '2026-01-26T12:20:00', N'UNFPA Support staff Salaries -June-2025
Old system ref: 2164', N'Normal', N'Port Sudan Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (2201, '2026-01-25', '2026-01-25T13:08:00', '2026-01-25T13:19:00', '2026-01-25T14:28:00', '2026-01-25T14:40:00', '2026-01-26T11:36:00', '2026-01-26T11:44:00', N'For office
Old system ref: 2201', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (2219, '2026-01-25', '2026-01-25T09:29:00', '2026-01-25T11:15:00', '2026-01-26T10:28:00', '2026-01-26T10:47:00', '2026-01-27T09:46:00', '2026-01-27T10:17:00', N'Trainig
Old system ref: 2219', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (2221, '2026-01-26', '2026-01-26T13:29:00', '2026-01-26T14:14:00', '2026-01-28T11:07:00', '2026-01-28T11:23:00', '2026-01-28T14:24:00', '2026-01-28T15:01:00', N'Stationaries
Old system ref: 2221', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (2246, '2026-01-26', '2026-01-26T11:22:00', '2026-01-26T12:11:00', '2026-01-28T10:32:00', '2026-01-28T10:37:00', '2026-01-29T09:51:00', '2026-01-29T10:26:00', N'Stationaries for ED Office
Old system ref: 2246', N'Normal', N'El Obeid Field Office', N'ADM-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Admin Manager'),
    (3248, '2026-01-27', '2026-01-27T13:03:00', '2026-01-27T14:49:00', '2026-01-29T12:12:00', '2026-01-29T12:14:00', '2026-02-01T08:56:00', '2026-02-01T09:20:00', N'Ink for printer
Old system ref: 3248', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (3249, '2026-01-27', '2026-01-27T12:53:00', '2026-01-27T13:45:00', '2026-01-28T16:00:00', '2026-01-29T08:33:00', '2026-02-01T15:19:00', '2026-02-01T15:32:00', N'Supervision Cost
Old system ref: 3249', N'Urgent', N'El Obeid Field Office', N'ADM-2026', N'PO', N'sara.finance@demo.org', N'Admin Manager'),
    (3250, '2026-01-28', '2026-01-28T12:08:00', '2026-01-28T12:16:00', '2026-01-29T09:35:00', '2026-01-29T10:08:00', '2026-01-29T11:05:00', '2026-01-29T11:33:00', N'Car rent
Old system ref: 3250', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (3251, '2026-01-28', '2026-01-28T10:00:00', '2026-01-28T10:44:00', '2026-01-28T14:16:00', '2026-01-28T14:47:00', '2026-02-01T08:33:00', '2026-02-01T08:58:00', N'UNFPA Support staff Salaries -June-2025
Old system ref: 3251', N'Normal', N'Port Sudan Office', N'ADM-2026', N'PO', N'huda.procurement@demo.org', N'Admin Manager'),
    (3252, '2026-01-29', '2026-01-29T11:39:00', '2026-01-29T11:55:00', '2026-01-29T14:14:00', '2026-01-29T14:56:00', '2026-02-01T11:31:00', '2026-02-01T12:10:00', N'UNFPA Support staff Salaries - Oct -2025
Old system ref: 3252', N'Normal', N'Port Sudan Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (3254, '2026-01-29', '2026-01-29T08:00:00', '2026-01-29T09:11:00', '2026-01-29T14:39:00', '2026-01-29T14:48:00', '2026-02-01T09:49:00', '2026-02-01T10:15:00', N'10.OCt UNHCR Techical Staff STAFF -2025
Old system ref: 3254', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (3255, '2026-01-29', '2026-01-29T13:11:00', '2026-01-29T13:36:00', '2026-02-01T15:33:00', '2026-02-01T15:44:00', '2026-02-03T09:28:00', '2026-02-03T09:54:00', N'10.OCT UNHCR Nyala Refera STAFF 2025
Old system ref: 3255', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (3256, '2026-02-01', '2026-02-01T09:57:00', '2026-02-01T11:12:00', '2026-02-02T09:42:00', '2026-02-02T10:04:00', '2026-02-02T13:15:00', '2026-02-02T13:47:00', N'UNHCR Incentives for AbuAgoura staff for Oct-2025
Old system ref: 3256', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (3257, '2026-02-01', '2026-02-01T10:57:00', '2026-02-01T12:19:00', '2026-02-02T10:41:00', '2026-02-02T11:14:00', '2026-02-04T09:51:00', '2026-02-04T10:19:00', N'UNHCR Salary for BELIL staff for Oct-2025
Old system ref: 3257', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (3315, '2026-02-02', '2026-02-02T09:42:00', '2026-02-02T10:49:00', '2026-02-03T15:04:00', '2026-02-03T15:39:00', '2026-02-04T12:38:00', '2026-02-04T13:02:00', N'Request to Purchase Stationery for Kassala Office
Old system ref: 3315', N'Normal', N'Kassala Field Office', N'ADM-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Admin Manager'),
    (3316, '2026-02-02', '2026-02-02T10:29:00', '2026-02-02T12:27:00', '2026-02-03T12:08:00', '2026-02-03T12:51:00', '2026-02-03T13:47:00', '2026-02-03T14:04:00', N'Fuel for Vehicle- Kassala office
Old system ref: 3316', N'Normal', N'Kassala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (3324, '2026-02-03', '2026-02-03T08:54:00', '2026-02-03T10:03:00', '2026-02-04T08:20:00', '2026-02-04T08:22:00', '2026-02-05T14:40:00', '2026-02-05T14:59:00', N'Abu Dangal School meals contribution
Old system ref: 3324', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3330, '2026-02-03', '2026-02-03T10:39:00', '2026-02-03T12:06:00', '2026-02-04T10:30:00', '2026-02-04T10:36:00', '2026-02-04T13:41:00', '2026-02-04T14:13:00', N'NIDO Office rent ( Kassala , Karrari and Port sudan )
Old system ref: 3330', N'Normal', N'Kassala Field Office', N'ADM-2026', N'PO', N'omar.finance@demo.org', N'Admin Manager'),
    (3331, '2026-02-04', '2026-02-04T12:59:00', '2026-02-04T14:52:00', '2026-02-05T14:32:00', '2026-02-05T14:44:00', '2026-02-09T12:57:00', '2026-02-09T13:32:00', N'Kassala Vehicle rent and Fuel for car
Old system ref: 3331', N'Normal', N'Kassala Field Office', N'WASH-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Project Manager'),
    (3332, '2026-02-04', '2026-02-04T11:31:00', '2026-02-04T13:12:00', '2026-02-05T12:56:00', '2026-02-05T13:13:00', '2026-02-05T14:28:00', '2026-02-05T14:34:00', N'Car rent
Old system ref: 3332', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Project Manager'),
    (3350, '2026-02-05', '2026-02-05T11:26:00', '2026-02-05T13:16:00', '2026-02-08T13:56:00', '2026-02-08T14:05:00', '2026-02-09T11:56:00', '2026-02-09T12:03:00', N'Provision of 10 Mbps Dedicated Internet Service
Old system ref: 3350', N'Normal', N'Port Sudan Office', N'ADM-2026', N'PO', N'mona.staff@demo.org', N'Admin Manager'),
    (3351, '2026-02-05', '2026-02-05T08:36:00', '2026-02-05T08:41:00', '2026-02-08T10:35:00', '2026-02-08T10:38:00', '2026-02-08T14:25:00', '2026-02-08T15:01:00', N'Communication Devices
Old system ref: 3351', N'Normal', N'Port Sudan Office', N'ADM-2026', N'PO', N'mona.staff@demo.org', N'Admin Manager'),
    (3380, '2026-02-05', '2026-02-05T12:32:00', '2026-02-05T13:22:00', '2026-02-08T14:28:00', '2026-02-08T14:36:00', '2026-02-10T10:33:00', '2026-02-10T10:45:00', N'Vehicle Rental For Program activities
Old system ref: 3380', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3399, '2026-02-08', '2026-02-08T08:16:00', '2026-02-08T08:21:00', '2026-02-09T10:13:00', '2026-02-09T10:19:00', '2026-02-10T10:25:00', '2026-02-10T10:56:00', N'Supplies Transportation
Old system ref: 3399', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3861, '2026-02-08', '2026-02-08T11:57:00', '2026-02-08T13:45:00', '2026-02-09T16:00:00', '2026-02-10T08:44:00', '2026-02-10T14:13:00', '2026-02-10T14:30:00', N'Installation of a Prado refrigerator (car fridge)
Old system ref: 3861', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (3862, '2026-02-09', '2026-02-09T12:22:00', '2026-02-09T14:04:00', '2026-02-11T12:12:00', '2026-02-11T12:52:00', '2026-02-12T14:55:00', '2026-02-12T15:00:00', N'Supplies transportation
Old system ref: 3862', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (3863, '2026-02-09', '2026-02-09T13:08:00', '2026-02-09T14:50:00', '2026-02-10T09:54:00', '2026-02-10T10:30:00', '2026-02-12T09:00:00', '2026-02-12T09:32:00', N'Supplies Transportation
Old system ref: 3863', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3864, '2026-02-10', '2026-02-10T10:26:00', '2026-02-10T12:15:00', '2026-02-10T15:27:00', '2026-02-10T15:42:00', '2026-02-12T12:04:00', '2026-02-12T12:19:00', N'Office Rent - November 2025
Old system ref: 3864', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (3865, '2026-02-10', '2026-02-10T13:03:00', '2026-02-10T14:53:00', '2026-02-11T08:05:00', '2026-02-11T08:47:00', '2026-02-11T14:12:00', '2026-02-11T14:46:00', N'Fuel For Generator and Vehicle
Old system ref: 3865', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3866, '2026-02-11', '2026-02-11T08:34:00', '2026-02-11T10:31:00', '2026-02-11T12:47:00', '2026-02-11T13:31:00', '2026-02-12T13:21:00', '2026-02-12T13:59:00', N'Rent car
Old system ref: 3866', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Admin Manager'),
    (3867, '2026-02-11', '2026-02-11T11:02:00', '2026-02-11T12:22:00', '2026-02-12T09:21:00', '2026-02-12T09:29:00', '2026-02-12T12:44:00', '2026-02-12T13:14:00', N'Fuel for PM’s Vehicle& Daily operational use Novmeber 2025
Old system ref: 3867', N'Urgent', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (3881, '2026-02-11', '2026-02-11T08:50:00', '2026-02-11T09:48:00', '2026-02-11T15:44:00', '2026-02-12T08:13:00', '2026-02-15T14:55:00', '2026-02-15T15:23:00', N'200GB additional backup spaces outside the Server
Old system ref: 3881', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3882, '2026-02-12', '2026-02-12T13:28:00', '2026-02-12T14:28:00', '2026-02-15T15:52:00', '2026-02-16T08:19:00', '2026-02-16T09:17:00', '2026-02-16T09:29:00', N'Conduct vocational and skill training
Old system ref: 3882', N'Normal', N'El Obeid Field Office', N'ADM-2026', N'PO', N'omar.finance@demo.org', N'Admin Manager'),
    (3883, '2026-02-12', '2026-02-12T13:05:00', '2026-02-12T14:51:00', '2026-02-16T13:19:00', '2026-02-16T13:36:00', '2026-02-17T09:26:00', '2026-02-17T09:43:00', N'Provision of PESA Awareness session
Old system ref: 3883', N'Normal', N'El Obeid Field Office', N'ADM-2026', N'PO', N'omar.finance@demo.org', N'Admin Manager'),
    (3884, '2026-02-15', '2026-02-15T12:47:00', '2026-02-15T12:58:00', '2026-02-17T09:27:00', '2026-02-17T09:50:00', '2026-02-18T14:27:00', '2026-02-18T14:58:00', N'Support mobile GBV team in Elferdous locality
Old system ref: 3884', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'PO', N'omar.finance@demo.org', N'Project Manager'),
    (3885, '2026-02-15', '2026-02-15T09:22:00', '2026-02-15T11:07:00', '2026-02-15T13:31:00', '2026-02-15T14:02:00', '2026-02-16T15:22:00', '2026-02-16T15:41:00', N'Group recreational and PSS activities
Old system ref: 3885', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'PO', N'omar.finance@demo.org', N'Project Manager'),
    (3886, '2026-02-16', '2026-02-16T10:29:00', '2026-02-16T11:51:00', '2026-02-17T08:19:00', '2026-02-17T08:38:00', '2026-02-17T11:01:00', '2026-02-17T11:07:00', N'Kassala Support Office
Old system ref: 3886', N'Normal', N'Kassala Field Office', N'WASH-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Project Manager'),
    (3887, '2026-02-16', '2026-02-16T10:43:00', '2026-02-16T11:46:00', '2026-02-17T09:15:00', '2026-02-17T09:39:00', '2026-02-18T12:01:00', '2026-02-18T12:08:00', N'Communication
Old system ref: 3887', N'Normal', N'Kassala Field Office', N'ADM-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Admin Manager'),
    (3888, '2026-02-17', '2026-02-17T12:15:00', '2026-02-17T13:00:00', '2026-02-19T09:16:00', '2026-02-19T10:04:00', '2026-02-19T15:21:00', '2026-02-19T15:33:00', N'Support Y-Peer groups to conduct outreach GBV service
Old system ref: 3888', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'PO', N'omar.finance@demo.org', N'Project Manager'),
    (3892, '2026-02-17', '2026-02-17T10:15:00', '2026-02-17T11:23:00', '2026-02-17T13:19:00', '2026-02-17T13:27:00', '2026-02-19T11:22:00', '2026-02-19T11:38:00', N'PSEA Training
Old system ref: 3892', N'Normal', N'El Obeid Field Office', N'ADM-2026', N'PO', N'omar.finance@demo.org', N'Admin Manager'),
    (3895, '2026-02-18', '2026-02-18T11:19:00', '2026-02-18T12:18:00', '2026-02-22T09:59:00', '2026-02-22T10:21:00', '2026-02-23T14:45:00', '2026-02-23T14:51:00', N'Support the functionality of community Based protection network in Elferdous
Old system ref: 3895', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'PO', N'omar.finance@demo.org', N'Project Manager'),
    (3902, '2026-02-18', '2026-02-18T09:07:00', '2026-02-18T10:30:00', '2026-02-22T08:44:00', '2026-02-22T08:50:00', '2026-02-22T13:29:00', '2026-02-22T13:58:00', N'Salary advance
Old system ref: 3902', N'Normal', N'Kassala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (3903, '2026-02-18', '2026-02-18T10:58:00', '2026-02-18T11:57:00', '2026-02-22T10:44:00', '2026-02-22T10:53:00', '2026-02-23T12:26:00', '2026-02-23T12:37:00', N'Fuel for car ElDeain Office
Old system ref: 3903', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Project Manager'),
    (3905, '2026-02-19', '2026-02-19T10:53:00', '2026-02-19T11:35:00', '2026-02-22T13:36:00', '2026-02-22T13:51:00', '2026-02-23T08:44:00', '2026-02-23T09:04:00', N'Print letters and Scanner file
Old system ref: 3905', N'Normal', N'Kassala Field Office', N'ADM-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Admin Manager'),
    (3906, '2026-02-19', '2026-02-19T08:40:00', '2026-02-19T09:04:00', '2026-02-19T12:41:00', '2026-02-19T12:53:00', '2026-02-22T15:53:00', '2026-02-23T08:08:00', N'Community MSGs IYCF Sesstion
Old system ref: 3906', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3910, '2026-02-22', '2026-02-22T08:11:00', '2026-02-22T09:06:00', '2026-02-22T09:59:00', '2026-02-22T10:42:00', '2026-02-22T11:39:00', '2026-02-22T11:46:00', N'Community MSGs IYCF Sesstion IEC Printing Materials
Old system ref: 3910', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (3911, '2026-02-22', '2026-02-22T11:41:00', '2026-02-22T13:25:00', '2026-02-24T10:22:00', '2026-02-24T10:26:00', '2026-02-25T11:01:00', '2026-02-25T11:37:00', N'Community MSGs IYCF Sesstion (in-kind for volunteers sugar 10KG and soap)
Old system ref: 3911', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3912, '2026-02-23', '2026-02-23T08:25:00', '2026-02-23T08:44:00', '2026-02-24T15:34:00', '2026-02-24T15:50:00', '2026-02-25T09:58:00', '2026-02-25T10:10:00', N'Community MSGs IYCF Sesstion (Incentive fot SMOH Staff)
Old system ref: 3912', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3913, '2026-02-23', '2026-02-23T08:49:00', '2026-02-23T09:22:00', '2026-02-23T11:58:00', '2026-02-23T12:31:00', '2026-02-24T14:02:00', '2026-02-24T14:20:00', N'Community MSGs IYCF Sesstion (Incentive fot NIDO Staff)
Old system ref: 3913', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3914, '2026-02-24', '2026-02-24T10:48:00', '2026-02-24T12:16:00', '2026-02-26T09:34:00', '2026-02-26T10:03:00', '2026-02-26T15:36:00', '2026-02-26T15:56:00', N'Community mobilization EPI Print IEC Matirials
Old system ref: 3914', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (3915, '2026-02-24', '2026-02-24T08:11:00', '2026-02-24T10:04:00', '2026-02-24T14:40:00', '2026-02-24T15:10:00', '2026-02-25T09:05:00', '2026-02-25T09:41:00', N'Community mobilization EPI- Printing Banner
Old system ref: 3915', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3916, '2026-02-25', '2026-02-25T10:31:00', '2026-02-25T12:08:00', '2026-02-25T15:51:00', '2026-02-26T08:22:00', '2026-03-01T09:13:00', '2026-03-01T09:21:00', N'Community mobilization EPI- Inkind for volunteers (Soap&Sugar)
Old system ref: 3916', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (3917, '2026-02-25', '2026-02-25T08:15:00', '2026-02-25T08:47:00', '2026-02-26T14:33:00', '2026-02-26T15:03:00', '2026-03-01T08:47:00', '2026-03-01T09:19:00', N'Community mobilization EPI- Vehicl ren to Alsref Camp with Magaphone
Old system ref: 3917', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3918, '2026-02-25', '2026-02-25T09:03:00', '2026-02-25T10:49:00', '2026-02-25T14:15:00', '2026-02-25T14:36:00', '2026-03-01T09:34:00', '2026-03-01T09:54:00', N'Community MSGsIYCF Session-( Vehicl ren with Magaphone for Campain)
Old system ref: 3918', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (3920, '2026-02-26', '2026-02-26T08:47:00', '2026-02-26T10:44:00', '2026-03-01T10:03:00', '2026-03-01T10:14:00', '2026-03-02T08:39:00', '2026-03-02T08:54:00', N'IGA Materials of Training
Old system ref: 3920', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'PO', N'omar.finance@demo.org', N'Project Manager'),
    (3922, '2026-02-26', '2026-02-26T08:58:00', '2026-02-26T10:23:00', '2026-03-01T13:07:00', '2026-03-01T13:09:00', '2026-03-02T10:50:00', '2026-03-02T11:00:00', N'Vehicle rent
Old system ref: 3922', N'Urgent', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Project Manager'),
    (3924, '2026-03-01', '2026-03-01T10:28:00', '2026-03-01T12:19:00', '2026-03-01T13:12:00', '2026-03-01T13:16:00', '2026-03-02T09:17:00', '2026-03-02T09:20:00', N'MUAC Screening Campain(veichle rent with magaphone
Old system ref: 3924', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (3926, '2026-03-01', '2026-03-01T10:41:00', '2026-03-01T12:37:00', '2026-03-03T11:05:00', '2026-03-03T11:19:00', '2026-03-04T13:32:00', '2026-03-04T13:57:00', N'Dear hassan greeting please find attached the document advance for your reference to Approve
Old system ref: 3926', N'Normal', N'Kassala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (3933, '2026-03-02', '2026-03-02T08:20:00', '2026-03-02T08:34:00', '2026-03-02T11:25:00', '2026-03-02T11:45:00', '2026-03-03T10:08:00', '2026-03-03T10:36:00', N'Banner for MUAC Screening Campagin
Old system ref: 3933', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3934, '2026-03-02', '2026-03-02T12:31:00', '2026-03-02T14:02:00', '2026-03-03T12:17:00', '2026-03-03T12:26:00', '2026-03-05T08:43:00', '2026-03-05T08:45:00', N'Facilitater for MUAC Screening Campagin
Old system ref: 3934', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3938, '2026-03-03', '2026-03-03T10:57:00', '2026-03-03T11:25:00', '2026-03-04T12:22:00', '2026-03-04T12:59:00', '2026-03-05T13:55:00', '2026-03-05T14:04:00', N'Stationaries and printing Materials for MUAC Screening
Old system ref: 3938', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (3940, '2026-03-03', '2026-03-03T13:16:00', '2026-03-03T13:41:00', '2026-03-04T11:26:00', '2026-03-04T11:50:00', '2026-03-05T10:52:00', '2026-03-05T11:20:00', N'Provide water for staff in AboAgoura SSR center for 3 months
Old system ref: 3940', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3941, '2026-03-04', '2026-03-04T08:02:00', '2026-03-04T09:05:00', '2026-03-05T15:17:00', '2026-03-05T15:54:00', '2026-03-09T11:04:00', '2026-03-09T11:13:00', N'Incitive Teamleader for MUAC Screening Campagin
Old system ref: 3941', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3942, '2026-03-04', '2026-03-04T11:24:00', '2026-03-04T12:30:00', '2026-03-05T14:06:00', '2026-03-05T14:53:00', '2026-03-08T15:03:00', '2026-03-08T15:19:00', N'Incentive for nurse inbelil ORP treat AWD refugees cases
Old system ref: 3942', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3946, '2026-03-04', '2026-03-04T08:55:00', '2026-03-04T10:12:00', '2026-03-05T15:26:00', '2026-03-05T15:48:00', '2026-03-08T08:31:00', '2026-03-08T08:55:00', N'Quarterly Meetings of the states MDSR Committees ED
Old system ref: 3946', N'Normal', N'El Obeid Field Office', N'ADM-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Admin Manager'),
    (3948, '2026-03-05', '2026-03-05T13:13:00', '2026-03-05T14:45:00', '2026-03-08T12:35:00', '2026-03-08T13:02:00', '2026-03-08T14:39:00', '2026-03-08T14:57:00', N'Emergency Cash assistent for wmen at risk
Old system ref: 3948', N'Urgent', N'Nyala Field Office', N'ADM-2026', N'PO', N'mona.staff@demo.org', N'Admin Manager'),
    (3951, '2026-03-05', '2026-03-05T08:34:00', '2026-03-05T10:22:00', '2026-03-08T14:27:00', '2026-03-08T15:12:00', '2026-03-10T13:32:00', '2026-03-10T14:11:00', N'Cash advance for treatment of refugees in NTH
Old system ref: 3951', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3956, '2026-03-08', '2026-03-08T12:29:00', '2026-03-08T13:01:00', '2026-03-09T12:03:00', '2026-03-09T12:25:00', '2026-03-09T13:52:00', '2026-03-09T14:24:00', N'National and international event _ GBV awareness
Old system ref: 3956', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3957, '2026-03-08', '2026-03-08T13:03:00', '2026-03-08T14:24:00', '2026-03-10T12:45:00', '2026-03-10T13:24:00', '2026-03-10T14:30:00', '2026-03-10T15:03:00', N'EoM Staff incentives
Old system ref: 3957', N'Normal', N'El Obeid Field Office', N'EDU-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (3958, '2026-03-09', '2026-03-09T12:21:00', '2026-03-09T13:28:00', '2026-03-10T12:59:00', '2026-03-10T13:02:00', '2026-03-11T11:41:00', '2026-03-11T11:47:00', N'National and international event _ GBV awareness
Old system ref: 3958', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3959, '2026-03-09', '2026-03-09T09:21:00', '2026-03-09T09:41:00', '2026-03-10T08:07:00', '2026-03-10T08:40:00', '2026-03-10T13:33:00', '2026-03-10T13:38:00', N'National and international event _ GBV awareness
Old system ref: 3959', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3960, '2026-03-10', '2026-03-10T11:55:00', '2026-03-10T13:24:00', '2026-03-12T08:19:00', '2026-03-12T09:08:00', '2026-03-15T09:27:00', '2026-03-15T09:55:00', N'National and international event _ GBV awareness
Old system ref: 3960', N'Urgent', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3961, '2026-03-10', '2026-03-10T13:05:00', '2026-03-10T13:30:00', '2026-03-11T12:30:00', '2026-03-11T12:49:00', '2026-03-12T08:20:00', '2026-03-12T08:53:00', N'UNHCR Salary for the Month: Dec -2025
Old system ref: 3961', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'sara.finance@demo.org', N'Project Manager'),
    (3963, '2026-03-11', '2026-03-11T08:30:00', '2026-03-11T09:23:00', '2026-03-12T12:44:00', '2026-03-12T12:47:00', '2026-03-15T14:01:00', '2026-03-15T14:40:00', N'SD Operation Cost (Stationaries)
Old system ref: 3963', N'Urgent', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3964, '2026-03-11', '2026-03-11T09:59:00', '2026-03-11T10:39:00', '2026-03-12T15:47:00', '2026-03-15T08:14:00', '2026-03-16T13:27:00', '2026-03-16T14:05:00', N'SD Operation Cost (Office Supplies)
Old system ref: 3964', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (3965, '2026-03-11', '2026-03-11T08:34:00', '2026-03-11T08:43:00', '2026-03-12T12:22:00', '2026-03-12T13:00:00', '2026-03-15T15:45:00', '2026-03-16T08:15:00', N'Vehicle Rental and Fuel (H&N)
Old system ref: 3965', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (3966, '2026-03-12', '2026-03-12T13:07:00', '2026-03-12T13:38:00', '2026-03-16T09:26:00', '2026-03-16T09:52:00', '2026-03-16T11:49:00', '2026-03-16T12:02:00', N'Montly rent for offices and car rent ,fuel
Old system ref: 3966', N'Normal', N'Kassala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (3968, '2026-03-12', '2026-03-12T10:00:00', '2026-03-12T10:09:00', '2026-03-15T12:24:00', '2026-03-15T12:36:00', '2026-03-16T08:58:00', '2026-03-16T09:25:00', N'Visibility for NIDO Port Sudan Office
Old system ref: 3968', N'Normal', N'Port Sudan Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (3969, '2026-03-15', '2026-03-15T11:57:00', '2026-03-15T13:18:00', '2026-03-16T14:41:00', '2026-03-16T15:16:00', '2026-03-17T09:19:00', '2026-03-17T09:47:00', N'Hemorrhagic fevers training
Old system ref: 3969', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3971, '2026-03-15', '2026-03-15T10:20:00', '2026-03-15T12:02:00', '2026-03-16T11:17:00', '2026-03-16T11:50:00', '2026-03-17T15:09:00', '2026-03-17T15:20:00', N'Hemorrhagic fevers training
Old system ref: 3971', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3972, '2026-03-16', '2026-03-16T08:44:00', '2026-03-16T10:07:00', '2026-03-17T11:08:00', '2026-03-17T11:34:00', '2026-03-17T13:12:00', '2026-03-17T13:45:00', N'Support Y-Peer groups to conduct outrech GBV service
Old system ref: 3972', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (3974, '2026-03-16', '2026-03-16T09:01:00', '2026-03-16T10:57:00', '2026-03-17T11:00:00', '2026-03-17T11:25:00', '2026-03-18T13:34:00', '2026-03-18T13:52:00', N'Support Y-peer group to conduct outrech GBVservice
Old system ref: 3974', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (3975, '2026-03-17', '2026-03-17T09:31:00', '2026-03-17T09:58:00', '2026-03-17T14:51:00', '2026-03-17T15:21:00', '2026-03-18T11:56:00', '2026-03-18T12:13:00', N'Incentive for nurse in AWD in belil SSR _ AWD response
Old system ref: 3975', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3976, '2026-03-17', '2026-03-17T10:04:00', '2026-03-17T10:26:00', '2026-03-17T11:42:00', '2026-03-17T12:12:00', '2026-03-17T13:12:00', '2026-03-17T13:46:00', N'Incentive for nurse in ORP belilSSR _ AWD response
Old system ref: 3976', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3978, '2026-03-17', '2026-03-17T10:06:00', '2026-03-17T10:46:00', '2026-03-18T15:27:00', '2026-03-18T15:46:00', '2026-03-19T09:07:00', '2026-03-19T09:10:00', N'Activate wi -fi
Old system ref: 3978', N'Normal', N'El Obeid Field Office', N'ADM-2026', N'PO', N'omar.finance@demo.org', N'Admin Manager'),
    (3979, '2026-03-18', '2026-03-18T09:56:00', '2026-03-18T10:10:00', '2026-03-19T12:52:00', '2026-03-19T13:02:00', '2026-03-23T09:41:00', '2026-03-23T10:20:00', N'Almaki Payments for refugees treatment _ November
Old system ref: 3979', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (3980, '2026-03-18', '2026-03-18T11:49:00', '2026-03-18T12:04:00', '2026-03-18T15:25:00', '2026-03-18T15:48:00', '2026-03-19T11:51:00', '2026-03-19T12:06:00', N'NTH payments for refugees treatment _ November
Old system ref: 3980', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (3982, '2026-03-19', '2026-03-19T11:35:00', '2026-03-19T11:58:00', '2026-03-19T13:12:00', '2026-03-19T13:36:00', '2026-03-23T10:04:00', '2026-03-23T10:22:00', N'CVA for GBV Casse Management
Old system ref: 3982', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (3983, '2026-03-19', '2026-03-19T10:54:00', '2026-03-19T11:59:00', '2026-03-23T09:42:00', '2026-03-23T09:46:00', '2026-03-25T08:26:00', '2026-03-25T08:52:00', N'Provion of PSEA awarness session to the community in otash ,kalma
Old system ref: 3983', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (3984, '2026-03-22', '2026-03-22T11:37:00', '2026-03-22T13:00:00', '2026-03-22T15:19:00', '2026-03-22T15:49:00', '2026-03-23T14:02:00', '2026-03-23T14:33:00', N'Provision of PSEA awaness session to the community in otash,kalma
Old system ref: 3984', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (3991, '2026-03-22', '2026-03-22T08:36:00', '2026-03-22T09:50:00', '2026-03-23T08:17:00', '2026-03-23T08:40:00', '2026-03-23T15:07:00', '2026-03-23T15:41:00', N'Operation cost Greeting please see find attached the work plan for stationary and Drinking water for office
Old system ref: 3991', N'Normal', N'Kassala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (3998, '2026-03-23', '2026-03-23T08:21:00', '2026-03-23T10:04:00', '2026-03-23T12:32:00', '2026-03-23T13:12:00', '2026-03-24T12:50:00', '2026-03-24T13:05:00', N'Conterbution for Logstic office
Old system ref: 3998', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Project Manager'),
    (3999, '2026-03-23', '2026-03-23T08:49:00', '2026-03-23T10:23:00', '2026-03-24T15:56:00', '2026-03-25T08:09:00', '2026-03-26T09:24:00', '2026-03-26T09:43:00', N'Fuel Gasoline for Generator Port Sudan Office
Old system ref: 3999', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (4001, '2026-03-24', '2026-03-24T11:03:00', '2026-03-24T12:39:00', '2026-03-24T15:05:00', '2026-03-24T15:48:00', '2026-03-25T13:11:00', '2026-03-25T13:40:00', N'Payment for international Consultan
Old system ref: 4001', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4003, '2026-03-24', '2026-03-24T10:14:00', '2026-03-24T10:27:00', '2026-03-25T15:11:00', '2026-03-25T15:53:00', '2026-03-29T08:49:00', '2026-03-29T08:59:00', N'Incentive for notification impelemntation MDSR
Old system ref: 4003', N'Urgent', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4004, '2026-03-24', '2026-03-24T11:04:00', '2026-03-24T12:23:00', '2026-03-24T12:51:00', '2026-03-24T13:12:00', '2026-03-25T14:06:00', '2026-03-25T14:10:00', N'Incentive for review impelemntation MDSR
Old system ref: 4004', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4005, '2026-03-25', '2026-03-25T11:41:00', '2026-03-25T13:14:00', '2026-03-26T09:14:00', '2026-03-26T09:38:00', '2026-03-26T14:14:00', '2026-03-26T14:18:00', N'Incentive for coordination for MDSR impelemn\entation
Old system ref: 4005', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4006, '2026-03-25', '2026-03-25T12:58:00', '2026-03-25T13:29:00', '2026-03-26T11:04:00', '2026-03-26T11:44:00', '2026-03-29T08:23:00', '2026-03-29T08:28:00', N'MDSR registerar DSA
Old system ref: 4006', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4008, '2026-03-26', '2026-03-26T12:27:00', '2026-03-26T13:03:00', '2026-03-29T13:59:00', '2026-03-29T14:04:00', '2026-03-30T08:08:00', '2026-03-30T08:34:00', N'Support staff MSDR meeting
Old system ref: 4008', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4009, '2026-03-26', '2026-03-26T12:20:00', '2026-03-26T12:59:00', '2026-03-30T11:06:00', '2026-03-30T11:51:00', '2026-03-30T14:11:00', '2026-03-30T14:20:00', N'MDSR -DSA for resident paricipants for MDSRmeeting
Old system ref: 4009', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4011, '2026-03-29', '2026-03-29T08:45:00', '2026-03-29T10:32:00', '2026-03-30T15:03:00', '2026-03-30T15:06:00', '2026-03-31T13:14:00', '2026-03-31T13:29:00', N'COORDINATOR OF MDSR MEETING
Old system ref: 4011', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4012, '2026-03-29', '2026-03-29T08:08:00', '2026-03-29T09:55:00', '2026-03-29T15:52:00', '2026-03-29T15:56:00', '2026-03-31T09:59:00', '2026-03-31T10:20:00', N'Treatment for CVA for RH
Old system ref: 4012', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4013, '2026-03-30', '2026-03-30T12:35:00', '2026-03-30T13:36:00', '2026-03-30T14:48:00', '2026-03-30T15:04:00', '2026-03-31T09:13:00', '2026-03-31T09:52:00', N'Treat ment for CVA -SRH
Old system ref: 4013', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'sara.finance@demo.org', N'Admin Manager'),
    (4014, '2026-03-30', '2026-03-30T10:02:00', '2026-03-30T10:55:00', '2026-03-31T08:12:00', '2026-03-31T08:36:00', '2026-03-31T15:14:00', '2026-03-31T15:46:00', N'Treatment of refugees in almaki pharmacy including drugs _ December
Old system ref: 4014', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (4015, '2026-03-31', '2026-03-31T10:33:00', '2026-03-31T11:13:00', '2026-04-01T11:51:00', '2026-04-01T12:00:00', '2026-04-05T09:16:00', '2026-04-05T09:52:00', N'Almaki payments for refugees treatment _ December
Old system ref: 4015', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (4016, '2026-03-31', '2026-03-31T09:53:00', '2026-03-31T10:58:00', '2026-04-01T14:33:00', '2026-04-01T15:18:00', '2026-04-05T10:26:00', '2026-04-05T10:53:00', N'Distribution for KITs
Old system ref: 4016', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Project Manager'),
    (4017, '2026-03-31', '2026-03-31T10:05:00', '2026-03-31T10:33:00', '2026-03-31T11:10:00', '2026-03-31T11:33:00', '2026-03-31T13:39:00', '2026-03-31T13:46:00', N'Monthely incentive for midewife-roving team
Old system ref: 4017', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'sara.finance@demo.org', N'Project Manager'),
    (4019, '2026-04-01', '2026-04-01T12:28:00', '2026-04-01T14:14:00', '2026-04-02T15:39:00', '2026-04-02T15:41:00', '2026-04-05T10:58:00', '2026-04-05T11:31:00', N'Almaki payments for refugees treatments _ December
Old system ref: 4019', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (4020, '2026-04-01', '2026-04-01T10:34:00', '2026-04-01T11:35:00', '2026-04-02T12:06:00', '2026-04-02T12:54:00', '2026-04-05T13:22:00', '2026-04-05T13:24:00', N'Start up capital
Old system ref: 4020', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'PO', N'omar.finance@demo.org', N'Project Manager'),
    (4021, '2026-04-02', '2026-04-02T11:12:00', '2026-04-02T12:50:00', '2026-04-06T10:20:00', '2026-04-06T10:59:00', '2026-04-07T12:11:00', '2026-04-07T12:41:00', N'NTH Payments for refugees treatments _ December
Old system ref: 4021', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (4022, '2026-04-02', '2026-04-02T13:16:00', '2026-04-02T13:54:00', '2026-04-05T12:00:00', '2026-04-05T12:20:00', '2026-04-06T09:16:00', '2026-04-06T09:54:00', N'Roving team -coordination
Old system ref: 4022', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4023, '2026-04-05', '2026-04-05T09:12:00', '2026-04-05T09:53:00', '2026-04-05T10:22:00', '2026-04-05T10:38:00', '2026-04-06T12:31:00', '2026-04-06T13:08:00', N'Roving team -incentive for local focal point for roving team
Old system ref: 4023', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4024, '2026-04-05', '2026-04-05T10:22:00', '2026-04-05T12:15:00', '2026-04-05T14:40:00', '2026-04-05T15:14:00', '2026-04-06T08:43:00', '2026-04-06T08:45:00', N'Roving team -incentive for state coordinator
Old system ref: 4024', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4026, '2026-04-06', '2026-04-06T08:11:00', '2026-04-06T08:40:00', '2026-04-07T14:40:00', '2026-04-07T14:50:00', '2026-04-09T08:58:00', '2026-04-09T09:08:00', N'Conduct training session for humaitarian partner workin group RH\GBV
Old system ref: 4026', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4027, '2026-04-06', '2026-04-06T10:07:00', '2026-04-06T10:25:00', '2026-04-07T12:38:00', '2026-04-07T13:04:00', '2026-04-08T11:31:00', '2026-04-08T11:50:00', N'Conduct training session for humaitarian partner working group - PSEA
Old system ref: 4027', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4028, '2026-04-07', '2026-04-07T11:14:00', '2026-04-07T11:44:00', '2026-04-08T13:13:00', '2026-04-08T13:57:00', '2026-04-12T11:06:00', '2026-04-12T11:37:00', N'Conduct training session for humantarian partner working group
Old system ref: 4028', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4029, '2026-04-07', '2026-04-07T08:57:00', '2026-04-07T10:04:00', '2026-04-08T12:01:00', '2026-04-08T12:46:00', '2026-04-08T14:10:00', '2026-04-08T14:46:00', N'Conduct vocational and skill bilding training
Old system ref: 4029', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4031, '2026-04-07', '2026-04-07T12:47:00', '2026-04-07T14:18:00', '2026-04-08T08:05:00', '2026-04-08T08:32:00', '2026-04-09T11:40:00', '2026-04-09T12:05:00', N'Coduct vocational and skill bulding training
Old system ref: 4031', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (4032, '2026-04-08', '2026-04-08T08:27:00', '2026-04-08T09:25:00', '2026-04-08T12:45:00', '2026-04-08T13:17:00', '2026-04-12T08:33:00', '2026-04-12T08:42:00', N'Support y-peer groups to cunduct outreach GVB service
Old system ref: 4032', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4033, '2026-04-08', '2026-04-08T09:05:00', '2026-04-08T09:48:00', '2026-04-09T13:46:00', '2026-04-09T13:59:00', '2026-04-12T13:10:00', '2026-04-12T13:42:00', N'CVA for GVB CASE MANGEMENT
Old system ref: 4033', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4034, '2026-04-09', '2026-04-09T11:58:00', '2026-04-09T13:02:00', '2026-04-13T09:01:00', '2026-04-13T09:12:00', '2026-04-13T12:48:00', '2026-04-13T13:13:00', N'Emergancy cash asisstant for women at risk
Old system ref: 4034', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4035, '2026-04-09', '2026-04-09T11:38:00', '2026-04-09T12:14:00', '2026-04-12T08:38:00', '2026-04-12T09:08:00', '2026-04-12T14:04:00', '2026-04-12T14:30:00', N'Cash voucher for 32 women -Alwehda hospital(CVA-RH)
Old system ref: 4035', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'sara.finance@demo.org', N'Project Manager'),
    (4036, '2026-04-12', '2026-04-12T10:00:00', '2026-04-12T11:11:00', '2026-04-14T10:02:00', '2026-04-14T10:36:00', '2026-04-15T15:17:00', '2026-04-15T15:54:00', N'SHF-2- incentive for the month of Dece-2025
Old system ref: 4036', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4037, '2026-04-12', '2026-04-12T12:11:00', '2026-04-12T13:04:00', '2026-04-13T08:56:00', '2026-04-13T09:04:00', '2026-04-14T09:59:00', '2026-04-14T10:16:00', N'Consumable items For Roving Teams
Old system ref: 4037', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4038, '2026-04-13', '2026-04-13T09:09:00', '2026-04-13T10:53:00', '2026-04-14T13:02:00', '2026-04-14T13:33:00', '2026-04-14T15:28:00', '2026-04-14T15:41:00', N'Consumable items For Alwihda and Almalam Hospitals
Old system ref: 4038', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4039, '2026-04-13', '2026-04-13T09:18:00', '2026-04-13T09:58:00', '2026-04-13T14:59:00', '2026-04-13T15:25:00', '2026-04-15T14:20:00', '2026-04-15T14:24:00', N'MDSR Quarterly Meeting
Old system ref: 4039', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4040, '2026-04-14', '2026-04-14T09:01:00', '2026-04-14T10:52:00', '2026-04-14T11:55:00', '2026-04-14T12:17:00', '2026-04-15T12:35:00', '2026-04-15T12:49:00', N'MDSR Quarterly Meeting
Old system ref: 4040', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4041, '2026-04-14', '2026-04-14T12:11:00', '2026-04-14T13:48:00', '2026-04-15T14:14:00', '2026-04-15T14:45:00', '2026-04-19T11:51:00', '2026-04-19T12:05:00', N'IGA(Soap Making Training)
Old system ref: 4041', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4042, '2026-04-14', '2026-04-14T08:32:00', '2026-04-14T09:40:00', '2026-04-14T11:06:00', '2026-04-14T11:38:00', '2026-04-14T14:59:00', '2026-04-14T15:34:00', N'IGA Training
Old system ref: 4042', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4043, '2026-04-15', '2026-04-15T10:16:00', '2026-04-15T11:30:00', '2026-04-19T10:20:00', '2026-04-19T10:31:00', '2026-04-19T15:48:00', '2026-04-20T08:04:00', N'IGA Training
Old system ref: 4043', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4044, '2026-04-15', '2026-04-15T09:29:00', '2026-04-15T10:51:00', '2026-04-15T13:38:00', '2026-04-15T14:20:00', '2026-04-19T11:19:00', '2026-04-19T11:24:00', N'IGA Trainig
Old system ref: 4044', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4045, '2026-04-16', '2026-04-16T10:42:00', '2026-04-16T11:09:00', '2026-04-19T13:42:00', '2026-04-19T13:46:00', '2026-04-19T15:34:00', '2026-04-19T15:41:00', N'IGA Materials Transportation
Old system ref: 4045', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4046, '2026-04-16', '2026-04-16T08:19:00', '2026-04-16T08:37:00', '2026-04-19T15:21:00', '2026-04-19T15:34:00', '2026-04-21T14:08:00', '2026-04-21T14:17:00', N'IGA Training Documentation
Old system ref: 4046', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4047, '2026-04-19', '2026-04-19T12:07:00', '2026-04-19T12:40:00', '2026-04-21T09:50:00', '2026-04-21T10:29:00', '2026-04-21T13:30:00', '2026-04-21T14:08:00', N'Startup Capital
Old system ref: 4047', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4048, '2026-04-19', '2026-04-19T09:45:00', '2026-04-19T09:56:00', '2026-04-19T13:34:00', '2026-04-19T13:45:00', '2026-04-21T11:59:00', '2026-04-21T12:27:00', N'PSEA Training
Old system ref: 4048', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4049, '2026-04-20', '2026-04-20T08:43:00', '2026-04-20T09:32:00', '2026-04-21T13:14:00', '2026-04-21T13:16:00', '2026-04-22T09:18:00', '2026-04-22T09:34:00', N'PSEA Training
Old system ref: 4049', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4050, '2026-04-20', '2026-04-20T09:59:00', '2026-04-20T10:47:00', '2026-04-21T11:50:00', '2026-04-21T11:57:00', '2026-04-22T15:06:00', '2026-04-22T15:08:00', N'PSEA Training
Old system ref: 4050', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4051, '2026-04-20', '2026-04-20T10:42:00', '2026-04-20T10:47:00', '2026-04-22T09:19:00', '2026-04-22T09:38:00', '2026-04-22T12:35:00', '2026-04-22T13:14:00', N'Communication
Old system ref: 4051', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4052, '2026-04-21', '2026-04-21T10:20:00', '2026-04-21T10:58:00', '2026-04-21T12:11:00', '2026-04-21T12:45:00', '2026-04-21T14:45:00', '2026-04-21T15:17:00', N'PSEA Training
Old system ref: 4052', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4053, '2026-04-21', '2026-04-21T08:43:00', '2026-04-21T09:42:00', '2026-04-22T14:18:00', '2026-04-22T14:27:00', '2026-04-23T13:11:00', '2026-04-23T13:49:00', N'Support Y-Peer Group
Old system ref: 4053', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4054, '2026-04-22', '2026-04-22T12:01:00', '2026-04-22T12:29:00', '2026-04-23T08:10:00', '2026-04-23T08:46:00', '2026-04-26T12:56:00', '2026-04-26T13:18:00', N'Support Y-Peer Group
Old system ref: 4054', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4056, '2026-04-22', '2026-04-22T12:45:00', '2026-04-22T13:22:00', '2026-04-23T15:41:00', '2026-04-26T08:04:00', '2026-04-27T14:37:00', '2026-04-27T14:54:00', N'MDSR
Old system ref: 4056', N'Normal', N'El Obeid Field Office', N'ADM-2026', N'PO', N'omar.finance@demo.org', N'Admin Manager'),
    (4057, '2026-04-23', '2026-04-23T08:17:00', '2026-04-23T08:51:00', '2026-04-26T13:28:00', '2026-04-26T14:06:00', '2026-04-28T08:58:00', '2026-04-28T09:36:00', N'Rehabilitation of woman center in Elfardoude
Old system ref: 4057', N'Normal', N'El Obeid Field Office', N'EDU-2026', N'PO', N'omar.finance@demo.org', N'Project Manager'),
    (4058, '2026-04-23', '2026-04-23T08:31:00', '2026-04-23T09:58:00', '2026-04-23T15:08:00', '2026-04-23T15:16:00', '2026-04-27T08:03:00', '2026-04-27T08:21:00', N'Water For Alwihda Hospital
Old system ref: 4058', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4059, '2026-04-26', '2026-04-26T12:59:00', '2026-04-26T14:31:00', '2026-04-28T12:50:00', '2026-04-28T13:06:00', '2026-04-28T14:01:00', '2026-04-28T14:19:00', N'Water For Almalam Hospital
Old system ref: 4059', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4060, '2026-04-26', '2026-04-26T12:24:00', '2026-04-26T13:54:00', '2026-04-27T15:44:00', '2026-04-28T08:03:00', '2026-04-28T15:05:00', '2026-04-28T15:11:00', N'CVA For GBV CM and cash voucher
Old system ref: 4060', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'PO', N'omar.finance@demo.org', N'Project Manager'),
    (4061, '2026-04-27', '2026-04-27T08:03:00', '2026-04-27T08:51:00', '2026-04-27T12:36:00', '2026-04-27T12:44:00', '2026-04-28T10:44:00', '2026-04-28T10:59:00', N'Support Cost For Women Center
Old system ref: 4061', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4062, '2026-04-27', '2026-04-27T09:10:00', '2026-04-27T11:09:00', '2026-04-28T09:06:00', '2026-04-28T09:42:00', '2026-04-30T08:31:00', '2026-04-30T08:41:00', N'Support Cost For Women Center
Old system ref: 4062', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4063, '2026-04-27', '2026-04-27T10:41:00', '2026-04-27T12:29:00', '2026-04-28T13:20:00', '2026-04-28T13:33:00', '2026-04-28T15:18:00', '2026-04-28T15:26:00', N'Support cost for women center
Old system ref: 4063', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4065, '2026-04-28', '2026-04-28T10:52:00', '2026-04-28T12:20:00', '2026-04-28T14:46:00', '2026-04-28T15:32:00', '2026-04-30T14:23:00', '2026-04-30T14:27:00', N'Support cost for women center
Old system ref: 4065', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4066, '2026-04-28', '2026-04-28T10:51:00', '2026-04-28T11:17:00', '2026-04-29T09:26:00', '2026-04-29T09:40:00', '2026-04-30T14:20:00', '2026-04-30T14:27:00', N'IMC-PHA- Incentive Communty Leaders
Old system ref: 4066', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4067, '2026-04-29', '2026-04-29T09:50:00', '2026-04-29T10:06:00', '2026-05-03T09:00:00', '2026-05-03T09:11:00', '2026-05-03T10:48:00', '2026-05-03T10:55:00', N'Sopport cost for women center
Old system ref: 4067', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4068, '2026-04-29', '2026-04-29T11:49:00', '2026-04-29T13:21:00', '2026-04-30T14:02:00', '2026-04-30T14:31:00', '2026-04-30T15:36:00', '2026-04-30T15:45:00', N'Operational payment for urgent refugee case
Old system ref: 4068', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (4069, '2026-04-30', '2026-04-30T09:42:00', '2026-04-30T11:23:00', '2026-04-30T12:42:00', '2026-04-30T12:50:00', '2026-05-03T10:27:00', '2026-05-03T11:05:00', N'ROving team
Old system ref: 4069', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'sara.finance@demo.org', N'Project Manager'),
    (4070, '2026-04-30', '2026-04-30T10:40:00', '2026-04-30T11:59:00', '2026-04-30T13:37:00', '2026-04-30T13:49:00', '2026-05-03T11:57:00', '2026-05-03T12:09:00', N'Woment Center activities
Old system ref: 4070', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (4072, '2026-05-03', '2026-05-03T11:49:00', '2026-05-03T13:27:00', '2026-05-05T12:15:00', '2026-05-05T12:38:00', '2026-05-05T15:07:00', '2026-05-05T15:11:00', N'Roving Team
Old system ref: 4072', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4073, '2026-05-03', '2026-05-03T08:50:00', '2026-05-03T10:27:00', '2026-05-04T11:23:00', '2026-05-04T11:26:00', '2026-05-04T11:53:00', '2026-05-04T11:55:00', N'Women Center Activities
Old system ref: 4073', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4074, '2026-05-04', '2026-05-04T12:12:00', '2026-05-04T12:35:00', '2026-05-05T13:08:00', '2026-05-05T13:52:00', '2026-05-07T09:39:00', '2026-05-07T10:16:00', N'Roving team
Old system ref: 4074', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4075, '2026-05-04', '2026-05-04T11:44:00', '2026-05-04T12:03:00', '2026-05-05T08:09:00', '2026-05-05T08:54:00', '2026-05-06T14:00:00', '2026-05-06T14:22:00', N'IMC-PHA- Incentive Support staff
Old system ref: 4075', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4076, '2026-05-04', '2026-05-04T11:46:00', '2026-05-04T11:51:00', '2026-05-05T15:37:00', '2026-05-06T08:17:00', '2026-05-07T12:27:00', '2026-05-07T12:41:00', N'Women Center Activities
Old system ref: 4076', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4077, '2026-05-05', '2026-05-05T13:12:00', '2026-05-05T14:24:00', '2026-05-06T08:34:00', '2026-05-06T09:19:00', '2026-05-06T11:37:00', '2026-05-06T12:00:00', N'Roving Team
Old system ref: 4077', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'sara.finance@demo.org', N'Project Manager'),
    (4078, '2026-05-05', '2026-05-05T08:12:00', '2026-05-05T09:12:00', '2026-05-05T10:59:00', '2026-05-05T11:17:00', '2026-05-07T09:45:00', '2026-05-07T09:59:00', N'Women Center activities
Old system ref: 4078', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4079, '2026-05-06', '2026-05-06T10:42:00', '2026-05-06T11:47:00', '2026-05-07T09:02:00', '2026-05-07T09:33:00', '2026-05-07T14:52:00', '2026-05-07T15:27:00', N'Women Center activities
Old system ref: 4079', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4080, '2026-05-06', '2026-05-06T11:47:00', '2026-05-06T13:15:00', '2026-05-07T13:45:00', '2026-05-07T14:00:00', '2026-05-10T14:05:00', '2026-05-10T14:43:00', N'Women Center activities
Old system ref: 4080', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4081, '2026-05-07', '2026-05-07T12:22:00', '2026-05-07T13:59:00', '2026-05-10T09:55:00', '2026-05-10T10:06:00', '2026-05-11T12:24:00', '2026-05-11T12:36:00', N'Implentation of MDSR
Old system ref: 4081', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4082, '2026-05-07', '2026-05-07T11:09:00', '2026-05-07T12:03:00', '2026-05-11T10:39:00', '2026-05-11T11:12:00', '2026-05-12T08:55:00', '2026-05-12T09:26:00', N'Women Center activities
Old system ref: 4082', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4083, '2026-05-10', '2026-05-10T11:31:00', '2026-05-10T11:54:00', '2026-05-11T12:16:00', '2026-05-11T13:01:00', '2026-05-12T08:21:00', '2026-05-12T08:56:00', N'Support Y-peer group
Old system ref: 4083', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (4084, '2026-05-10', '2026-05-10T10:37:00', '2026-05-10T11:33:00', '2026-05-10T14:30:00', '2026-05-10T14:54:00', '2026-05-11T13:41:00', '2026-05-11T14:20:00', N'Implementation of MDSR
Old system ref: 4084', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'sara.finance@demo.org', N'Project Manager');
INSERT INTO #pr VALUES
    (4085, '2026-05-11', '2026-05-11T12:41:00', '2026-05-11T13:51:00', '2026-05-12T15:23:00', '2026-05-12T15:54:00', '2026-05-14T09:17:00', '2026-05-14T09:45:00', N'Implentation of MDSR
Old system ref: 4085', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4086, '2026-05-11', '2026-05-11T11:41:00', '2026-05-11T13:24:00', '2026-05-11T15:56:00', '2026-05-12T08:11:00', '2026-05-12T09:35:00', '2026-05-12T10:11:00', N'Women Center activities
Old system ref: 4086', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4087, '2026-05-11', '2026-05-11T08:31:00', '2026-05-11T09:17:00', '2026-05-12T15:48:00', '2026-05-13T08:36:00', '2026-05-13T10:24:00', '2026-05-13T10:40:00', N'Implementation of MDSR
Old system ref: 4087', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4088, '2026-05-12', '2026-05-12T11:08:00', '2026-05-12T11:13:00', '2026-05-13T08:59:00', '2026-05-13T09:16:00', '2026-05-13T10:47:00', '2026-05-13T10:59:00', N'Women Center activities
Old system ref: 4088', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4089, '2026-05-12', '2026-05-12T10:00:00', '2026-05-12T10:12:00', '2026-05-13T13:17:00', '2026-05-13T13:30:00', '2026-05-14T09:58:00', '2026-05-14T10:21:00', N'Implementation of MDSR
Old system ref: 4089', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Admin Manager'),
    (4090, '2026-05-13', '2026-05-13T12:45:00', '2026-05-13T13:29:00', '2026-05-13T14:25:00', '2026-05-13T15:02:00', '2026-05-14T08:48:00', '2026-05-14T09:05:00', N'Implemntation of MDSR
Old system ref: 4090', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4091, '2026-05-13', '2026-05-13T09:40:00', '2026-05-13T10:30:00', '2026-05-14T11:56:00', '2026-05-14T12:04:00', '2026-05-18T10:36:00', '2026-05-18T10:48:00', N'MDSR Quarterly Meeting
Old system ref: 4091', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4092, '2026-05-14', '2026-05-14T10:06:00', '2026-05-14T10:20:00', '2026-05-14T13:46:00', '2026-05-14T14:11:00', '2026-05-17T11:30:00', '2026-05-17T11:55:00', N'Emergency CVA
Old system ref: 4092', N'Urgent', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4093, '2026-05-14', '2026-05-14T09:32:00', '2026-05-14T10:41:00', '2026-05-14T14:47:00', '2026-05-14T15:02:00', '2026-05-17T15:13:00', '2026-05-17T15:30:00', N'MDSR MEETING
Old system ref: 4093', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4094, '2026-05-17', '2026-05-17T09:41:00', '2026-05-17T11:16:00', '2026-05-18T09:43:00', '2026-05-18T09:47:00', '2026-05-19T13:43:00', '2026-05-19T13:58:00', N'MDSR MEETING
Old system ref: 4094', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4095, '2026-05-17', '2026-05-17T09:15:00', '2026-05-17T09:22:00', '2026-05-18T15:17:00', '2026-05-18T15:29:00', '2026-05-18T15:50:00', '2026-05-19T08:28:00', N'MDSR MEETING
Old system ref: 4095', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (4096, '2026-05-18', '2026-05-18T09:28:00', '2026-05-18T10:43:00', '2026-05-19T14:02:00', '2026-05-19T14:13:00', '2026-05-20T08:12:00', '2026-05-20T08:14:00', N'OPERATION COST FOR ALMALAM AND ALWEHDA STAFF
Old system ref: 4096', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'sara.finance@demo.org', N'Project Manager'),
    (4097, '2026-05-18', '2026-05-18T09:33:00', '2026-05-18T11:16:00', '2026-05-18T15:06:00', '2026-05-18T15:51:00', '2026-05-20T10:03:00', '2026-05-20T10:18:00', N'Operation For Alwehda and Almalam Hospitals
Old system ref: 4097', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4098, '2026-05-18', '2026-05-18T09:40:00', '2026-05-18T09:55:00', '2026-05-19T13:23:00', '2026-05-19T13:35:00', '2026-05-20T15:59:00', '2026-05-21T08:19:00', N'Operation For Alwihda and Almalam Hospitals
Old system ref: 4098', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4099, '2026-05-19', '2026-05-19T10:50:00', '2026-05-19T12:47:00', '2026-05-20T13:34:00', '2026-05-20T13:52:00', '2026-05-21T15:19:00', '2026-05-21T15:23:00', N'Support Cost For Women Center
Old system ref: 4099', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4101, '2026-05-19', '2026-05-19T08:21:00', '2026-05-19T08:58:00', '2026-05-19T13:17:00', '2026-05-19T13:35:00', '2026-05-20T15:14:00', '2026-05-20T15:21:00', N'Tuk tok rent for H &N officer for workshop
Old system ref: 4101', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4102, '2026-05-20', '2026-05-20T13:13:00', '2026-05-20T14:16:00', '2026-05-20T15:55:00', '2026-05-21T08:17:00', '2026-05-21T14:37:00', '2026-05-21T15:16:00', N'[PS-ID-10M] Internet (Dedicated, Port Sudan, 10Mbps)
Old system ref: 4102', N'Urgent', N'Port Sudan Office', N'ADM-2026', N'PO', N'mona.staff@demo.org', N'Admin Manager'),
    (4103, '2026-05-20', '2026-05-20T13:07:00', '2026-05-20T13:32:00', '2026-05-20T15:59:00', '2026-05-21T08:06:00', '2026-05-21T08:27:00', '2026-05-21T08:57:00', N'Maintenance of Pathroom Port Sudan Office
Old system ref: 4103', N'Urgent', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4104, '2026-05-21', '2026-05-21T13:06:00', '2026-05-21T13:30:00', '2026-05-21T13:57:00', '2026-05-21T14:14:00', '2026-05-24T13:49:00', '2026-05-24T14:06:00', N'Water and support office for ElDeain
Old system ref: 4104', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Project Manager'),
    (4105, '2026-05-21', '2026-05-21T11:28:00', '2026-05-21T11:52:00', '2026-05-25T08:40:00', '2026-05-25T09:05:00', '2026-05-26T14:56:00', '2026-05-26T15:27:00', N'Incentive for H&N volunteers
Old system ref: 4105', N'Normal', N'Port Sudan Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4106, '2026-05-24', '2026-05-24T11:08:00', '2026-05-24T13:04:00', '2026-05-25T13:38:00', '2026-05-25T13:41:00', '2026-05-26T09:03:00', '2026-05-26T09:21:00', N'Visibility for H&N volunteers
Old system ref: 4106', N'Normal', N'Port Sudan Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4109, '2026-05-24', '2026-05-24T11:11:00', '2026-05-24T12:33:00', '2026-05-26T08:29:00', '2026-05-26T08:44:00', '2026-05-27T08:13:00', '2026-05-27T08:39:00', N'Transportion for health poromtion volunteers 4
Old system ref: 4109', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4110, '2026-05-24', '2026-05-24T12:24:00', '2026-05-24T13:18:00', '2026-05-25T08:53:00', '2026-05-25T09:24:00', '2026-05-25T14:27:00', '2026-05-25T14:37:00', N'Breakfast for participant for one day training campaign in Buram
Old system ref: 4110', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4111, '2026-05-25', '2026-05-25T08:38:00', '2026-05-25T09:13:00', '2026-05-25T09:53:00', '2026-05-25T10:01:00', '2026-05-26T12:56:00', '2026-05-26T13:07:00', N'Breakfast for participant for One day Training Campaign in Shataia
Old system ref: 4111', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4112, '2026-05-25', '2026-05-25T09:50:00', '2026-05-25T10:22:00', '2026-05-27T08:22:00', '2026-05-27T08:47:00', '2026-05-27T12:13:00', '2026-05-27T12:45:00', N'Jan-26 communication fees for health poromtion staff
Old system ref: 4112', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4113, '2026-05-26', '2026-05-26T09:09:00', '2026-05-26T10:21:00', '2026-05-26T11:53:00', '2026-05-26T12:33:00', '2026-05-27T09:41:00', '2026-05-27T10:04:00', N'Incentive for facilitator - H&N workshop
Old system ref: 4113', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4114, '2026-05-26', '2026-05-26T10:44:00', '2026-05-26T11:13:00', '2026-05-26T12:05:00', '2026-05-26T12:07:00', '2026-05-27T15:54:00', '2026-05-28T08:02:00', N'Operational For Alwihda and Almalam Hospitals
Old system ref: 4114', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4115, '2026-05-27', '2026-05-27T12:04:00', '2026-05-27T13:21:00', '2026-05-31T10:26:00', '2026-05-31T10:56:00', '2026-06-01T11:16:00', '2026-06-01T11:21:00', N'Office Support ,kassala
Old system ref: 4115', N'Normal', N'Kassala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4116, '2026-05-27', '2026-05-27T11:52:00', '2026-05-27T12:58:00', '2026-05-31T10:25:00', '2026-05-31T10:50:00', '2026-05-31T13:39:00', '2026-05-31T13:42:00', N'Communication for NIDO Staff kassala office
Old system ref: 4116', N'Normal', N'Kassala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (4125, '2026-05-28', '2026-05-28T10:22:00', '2026-05-28T12:05:00', '2026-05-31T16:00:00', '2026-06-01T08:15:00', '2026-06-02T12:42:00', '2026-06-02T12:52:00', N'Contribution for Logstic office
Old system ref: 4125', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (4126, '2026-05-28', '2026-05-28T11:14:00', '2026-05-28T12:56:00', '2026-05-28T15:19:00', '2026-05-28T16:00:00', '2026-06-01T14:55:00', '2026-06-01T15:22:00', N'Cholera Respons SBC -of community Volunteers
Old system ref: 4126', N'Urgent', N'El Obeid Field Office', N'EDU-2026', N'PO', N'omar.finance@demo.org', N'Project Manager'),
    (4127, '2026-05-31', '2026-05-31T11:24:00', '2026-05-31T11:34:00', '2026-06-02T10:22:00', '2026-06-02T10:30:00', '2026-06-04T08:37:00', '2026-06-04T08:42:00', N'Communication services
Old system ref: 4127', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (4128, '2026-05-31', '2026-05-31T11:15:00', '2026-05-31T12:30:00', '2026-05-31T13:44:00', '2026-05-31T14:28:00', '2026-06-02T08:33:00', '2026-06-02T09:02:00', N'Vehicle Rent
Old system ref: 4128', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (4129, '2026-05-31', '2026-05-31T10:47:00', '2026-05-31T10:57:00', '2026-05-31T14:01:00', '2026-05-31T14:17:00', '2026-06-01T08:55:00', '2026-06-01T09:17:00', N'HAC regestration fees - renewal for Red Sea office
Old system ref: 4129', N'Normal', N'Port Sudan Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4130, '2026-06-01', '2026-06-01T08:22:00', '2026-06-01T09:08:00', '2026-06-01T13:04:00', '2026-06-01T13:41:00', '2026-06-03T12:00:00', '2026-06-03T12:37:00', N'Incitive for Facilitator
Old system ref: 4130', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (4131, '2026-06-01', '2026-06-01T12:55:00', '2026-06-01T13:56:00', '2026-06-01T14:55:00', '2026-06-01T15:26:00', '2026-06-03T12:42:00', '2026-06-03T12:55:00', N'Refershment for MSGs,CHVs and Inkind
Old system ref: 4131', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (4132, '2026-06-02', '2026-06-02T11:36:00', '2026-06-02T12:44:00', '2026-06-04T08:13:00', '2026-06-04T08:41:00', '2026-06-04T10:09:00', '2026-06-04T10:31:00', N'Statiannris and printing Matieral
Old system ref: 4132', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'huda.procurement@demo.org', N'Admin Manager'),
    (4133, '2026-06-02', '2026-06-02T12:31:00', '2026-06-02T14:07:00', '2026-06-04T11:42:00', '2026-06-04T12:13:00', '2026-06-04T14:04:00', '2026-06-04T14:18:00', N'National and international Events
Old system ref: 4133', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4134, '2026-06-03', '2026-06-03T12:24:00', '2026-06-03T14:18:00', '2026-06-04T14:13:00', '2026-06-04T14:55:00', '2026-06-07T09:12:00', '2026-06-07T09:39:00', N'National and international Events
Old system ref: 4134', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4135, '2026-06-03', '2026-06-03T11:47:00', '2026-06-03T13:17:00', '2026-06-04T11:32:00', '2026-06-04T12:21:00', '2026-06-04T14:54:00', '2026-06-04T15:05:00', N'National and international Events
Old system ref: 4135', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4136, '2026-06-04', '2026-06-04T08:39:00', '2026-06-04T08:46:00', '2026-06-04T13:14:00', '2026-06-04T13:53:00', '2026-06-07T12:24:00', '2026-06-07T12:28:00', N'National and international Events
Old system ref: 4136', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4137, '2026-06-04', '2026-06-04T10:43:00', '2026-06-04T11:37:00', '2026-06-07T15:08:00', '2026-06-07T15:13:00', '2026-06-09T13:57:00', '2026-06-09T14:16:00', N'National and international Events
Old system ref: 4137', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4138, '2026-06-07', '2026-06-07T11:05:00', '2026-06-07T11:49:00', '2026-06-07T13:53:00', '2026-06-07T14:35:00', '2026-06-09T08:01:00', '2026-06-09T08:09:00', N'Health and Nutrition Supplies Transportation
Old system ref: 4138', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4139, '2026-06-07', '2026-06-07T10:56:00', '2026-06-07T12:01:00', '2026-06-08T15:35:00', '2026-06-09T08:12:00', '2026-06-10T09:39:00', '2026-06-10T09:51:00', N'Health and Nutrition Supplies
Old system ref: 4139', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4140, '2026-06-07', '2026-06-07T12:27:00', '2026-06-07T13:12:00', '2026-06-08T13:42:00', '2026-06-08T14:28:00', '2026-06-09T11:11:00', '2026-06-09T11:49:00', N'Transportation Of Health and Nutrition Supplies
Old system ref: 4140', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4141, '2026-06-08', '2026-06-08T12:17:00', '2026-06-08T13:33:00', '2026-06-10T10:01:00', '2026-06-10T10:35:00', '2026-06-10T14:33:00', '2026-06-10T14:43:00', N'Transportation Of Health and Nutrition Supplies
Old system ref: 4141', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4142, '2026-06-08', '2026-06-08T10:53:00', '2026-06-08T12:24:00', '2026-06-09T15:50:00', '2026-06-09T15:59:00', '2026-06-10T11:36:00', '2026-06-10T11:49:00', N'Vehicle Rent For Mobile Teams
Old system ref: 4142', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4143, '2026-06-09', '2026-06-09T10:11:00', '2026-06-09T10:48:00', '2026-06-09T13:09:00', '2026-06-09T13:36:00', '2026-06-09T15:14:00', '2026-06-09T15:39:00', N'Vehicle Rent For Mobile Teams
Old system ref: 4143', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4144, '2026-06-09', '2026-06-09T10:41:00', '2026-06-09T11:45:00', '2026-06-09T12:35:00', '2026-06-09T13:15:00', '2026-06-11T09:10:00', '2026-06-11T09:45:00', N'Vehicle Rent From Nyala to Buram Locality For Suppervision
Old system ref: 4144', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (4145, '2026-06-10', '2026-06-10T08:23:00', '2026-06-10T08:51:00', '2026-06-10T11:26:00', '2026-06-10T12:00:00', '2026-06-11T11:42:00', '2026-06-11T12:04:00', N'Consumable items For Roving Teams
Old system ref: 4145', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (4146, '2026-06-10', '2026-06-10T11:58:00', '2026-06-10T12:36:00', '2026-06-10T15:22:00', '2026-06-10T15:41:00', '2026-06-14T13:40:00', '2026-06-14T14:11:00', N'Vehicle rental and fule
Old system ref: 4146', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (4148, '2026-06-11', '2026-06-11T12:15:00', '2026-06-11T12:21:00', '2026-06-14T13:26:00', '2026-06-14T13:47:00', '2026-06-16T12:24:00', '2026-06-16T12:57:00', N'Water for Port Sudan Office
Old system ref: 4148', N'Urgent', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4149, '2026-06-11', '2026-06-11T08:23:00', '2026-06-11T09:16:00', '2026-06-11T15:24:00', '2026-06-11T15:36:00', '2026-06-14T12:59:00', '2026-06-14T13:05:00', N'Car rent for Mobile in Elfradous
Old system ref: 4149', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Project Manager'),
    (4150, '2026-06-14', '2026-06-14T08:34:00', '2026-06-14T10:10:00', '2026-06-15T15:27:00', '2026-06-15T15:51:00', '2026-06-16T13:14:00', '2026-06-16T13:39:00', N'Fuel cost for ElDeain Office
Old system ref: 4150', N'Normal', N'El Obeid Field Office', N'ADM-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Admin Manager'),
    (4151, '2026-06-14', '2026-06-14T11:01:00', '2026-06-14T12:15:00', '2026-06-15T11:26:00', '2026-06-15T12:02:00', '2026-06-16T15:33:00', '2026-06-16T15:48:00', N'Port Office and Guest Dec 2025
Old system ref: 4151', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (4153, '2026-06-14', '2026-06-14T13:28:00', '2026-06-14T15:24:00', '2026-06-15T10:02:00', '2026-06-15T10:11:00', '2026-06-16T14:34:00', '2026-06-16T14:57:00', N'Salary Advance for the Month of Jan-2026
Old system ref: 4153', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (5152, '2026-06-15', '2026-06-15T10:47:00', '2026-06-15T11:42:00', '2026-06-16T09:54:00', '2026-06-16T10:35:00', '2026-06-16T11:33:00', '2026-06-16T11:45:00', N'Incentive for health & poromtion volunteers Q3
Old system ref: 5152', N'Normal', N'Port Sudan Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (5153, '2026-06-15', '2026-06-15T12:19:00', '2026-06-15T13:51:00', '2026-06-16T13:06:00', '2026-06-16T13:15:00', '2026-06-17T11:52:00', '2026-06-17T12:12:00', N'Facilitor fees for health & poromtion workshop
Old system ref: 5153', N'Urgent', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (5154, '2026-06-16', '2026-06-16T10:44:00', '2026-06-16T11:21:00', '2026-06-18T09:05:00', '2026-06-18T09:35:00', '2026-06-18T12:16:00', '2026-06-18T12:39:00', N'Salary discripancy
Old system ref: 5154', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (5156, '2026-06-16', '2026-06-16T10:13:00', '2026-06-16T10:32:00', '2026-06-17T12:47:00', '2026-06-17T12:59:00', '2026-06-18T12:34:00', '2026-06-18T13:03:00', N'Visibility , Signboards and MT banners
Old system ref: 5156', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (5157, '2026-06-17', '2026-06-17T10:27:00', '2026-06-17T10:59:00', '2026-06-17T12:05:00', '2026-06-17T12:32:00', '2026-06-18T12:48:00', '2026-06-18T13:11:00', N'Operation Cost For Health Facilities
Old system ref: 5157', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (5158, '2026-06-17', '2026-06-17T09:57:00', '2026-06-17T10:57:00', '2026-06-18T12:43:00', '2026-06-18T12:59:00', '2026-06-21T10:30:00', '2026-06-21T10:49:00', N'Printing Materials , Registers and Reporting tools
Old system ref: 5158', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (5159, '2026-06-18', '2026-06-18T12:39:00', '2026-06-18T14:38:00', '2026-06-21T15:14:00', '2026-06-21T15:32:00', '2026-06-23T12:22:00', '2026-06-23T12:26:00', N'Vehicle Rent For Health Supplies Transportation
Old system ref: 5159', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (5160, '2026-06-18', '2026-06-18T11:47:00', '2026-06-18T12:19:00', '2026-06-21T13:01:00', '2026-06-21T13:34:00', '2026-06-21T14:12:00', '2026-06-21T14:32:00', N'Transportation For Health Supplies
Old system ref: 5160', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (5161, '2026-06-21', '2026-06-21T09:41:00', '2026-06-21T11:09:00', '2026-06-22T12:19:00', '2026-06-22T12:47:00', '2026-06-23T12:56:00', '2026-06-23T13:33:00', N'Transportation Of Health Supplies
Old system ref: 5161', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (5162, '2026-06-21', '2026-06-21T10:51:00', '2026-06-21T11:44:00', '2026-06-22T13:22:00', '2026-06-22T14:06:00', '2026-06-24T11:57:00', '2026-06-24T11:59:00', N'Transportation Of Health Supplies
Old system ref: 5162', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (5163, '2026-06-21', '2026-06-21T12:24:00', '2026-06-21T13:00:00', '2026-06-22T09:30:00', '2026-06-22T10:10:00', '2026-06-22T11:56:00', '2026-06-22T12:15:00', N'MDSR -review cost
Old system ref: 5163', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Admin Manager'),
    (5164, '2026-06-22', '2026-06-22T08:44:00', '2026-06-22T09:01:00', '2026-06-23T14:13:00', '2026-06-23T14:45:00', '2026-06-25T09:00:00', '2026-06-25T09:23:00', N'Support cost for women center -incentive for social worker
Old system ref: 5164', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5165, '2026-06-22', '2026-06-22T13:28:00', '2026-06-22T14:28:00', '2026-06-24T11:25:00', '2026-06-24T11:51:00', '2026-06-24T13:18:00', '2026-06-24T13:38:00', N'Support cost for women center -incentive for community animator
Old system ref: 5165', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5166, '2026-06-23', '2026-06-23T12:10:00', '2026-06-23T12:19:00', '2026-06-24T15:41:00', '2026-06-25T08:22:00', '2026-06-28T08:28:00', '2026-06-28T08:46:00', N'Supoort for women center - incentive WGSS coordination
Old system ref: 5166', N'Urgent', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5167, '2026-06-23', '2026-06-23T11:10:00', '2026-06-23T13:01:00', '2026-06-24T11:54:00', '2026-06-24T12:40:00', '2026-06-24T13:37:00', '2026-06-24T13:52:00', N'Vocational skill building -incentive for coordination
Old system ref: 5167', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5168, '2026-06-24', '2026-06-24T12:52:00', '2026-06-24T14:48:00', '2026-06-25T11:20:00', '2026-06-25T12:03:00', '2026-06-29T09:54:00', '2026-06-29T09:57:00', N'Emergency CVA -incentive for coordination
Old system ref: 5168', N'Urgent', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5169, '2026-06-24', '2026-06-24T08:57:00', '2026-06-24T10:12:00', '2026-06-25T13:10:00', '2026-06-25T13:55:00', '2026-06-29T10:48:00', '2026-06-29T11:03:00', N'PSEA training - incentive for support staff
Old system ref: 5169', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5170, '2026-06-25', '2026-06-25T10:52:00', '2026-06-25T12:44:00', '2026-06-29T08:24:00', '2026-06-29T08:43:00', '2026-06-30T13:27:00', '2026-06-30T13:48:00', N'CVA for GBV CM-incentive for coordination
Old system ref: 5170', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5172, '2026-06-25', '2026-06-25T08:14:00', '2026-06-25T08:45:00', '2026-06-28T08:53:00', '2026-06-28T09:42:00', '2026-06-29T10:22:00', '2026-06-29T10:25:00', N'Roving Team activities
Old system ref: 5172', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (5173, '2026-06-28', '2026-06-28T11:03:00', '2026-06-28T11:29:00', '2026-06-29T10:08:00', '2026-06-29T10:44:00', '2026-06-30T12:21:00', '2026-06-30T12:31:00', N'PSEA Training (Refreshment)
Old system ref: 5173', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (5175, '2026-06-28', '2026-06-28T08:08:00', '2026-06-28T08:35:00', '2026-06-28T08:59:00', '2026-06-28T09:29:00', '2026-06-28T10:28:00', '2026-06-28T11:06:00', N'Apartment Rental
Old system ref: 5175', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5176, '2026-06-28', '2026-06-28T08:48:00', '2026-06-28T09:29:00', '2026-06-29T14:13:00', '2026-06-29T15:01:00', '2026-06-30T10:01:00', '2026-06-30T10:35:00', N'UNICEF Support staff Salaries Jan 2026
Old system ref: 5176', N'Normal', N'Port Sudan Office', N'EDU-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (5177, '2026-06-29', '2026-06-29T11:30:00', '2026-06-29T11:52:00', '2026-06-29T13:22:00', '2026-06-29T13:28:00', '2026-06-30T13:29:00', '2026-06-30T13:40:00', N'IMC PHA Community health Worker Incentive for- Jan-2025
Old system ref: 5177', N'Normal', N'Port Sudan Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (5178, '2026-06-29', '2026-06-29T12:04:00', '2026-06-29T13:35:00', '2026-07-01T10:41:00', '2026-07-01T11:00:00', '2026-07-05T09:57:00', '2026-07-05T10:10:00', N'SHF-2- Staff Salaries for the Month of Jan 2026
Old system ref: 5178', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (5179, '2026-06-30', '2026-06-30T10:21:00', '2026-06-30T10:59:00', '2026-06-30T14:09:00', '2026-06-30T14:21:00', '2026-07-01T08:31:00', '2026-07-01T08:59:00', N'Office rent at all port sudan karrari,kassala and car rent ,stationary,fuel for car
Old system ref: 5179', N'Normal', N'Kassala Field Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (5180, '2026-06-30', '2026-06-30T12:05:00', '2026-06-30T13:38:00', '2026-07-02T09:14:00', '2026-07-02T09:54:00', '2026-07-05T10:27:00', '2026-07-05T10:37:00', N'Supplies Transportation
Old system ref: 5180', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (5181, '2026-07-01', '2026-07-01T13:02:00', '2026-07-01T14:25:00', '2026-07-01T15:02:00', '2026-07-01T15:22:00', '2026-07-02T10:27:00', '2026-07-02T10:45:00', N'Supplies Transportation
Old system ref: 5181', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (5182, '2026-07-01', '2026-07-01T08:08:00', '2026-07-01T08:53:00', '2026-07-02T10:25:00', '2026-07-02T10:32:00', '2026-07-06T08:56:00', '2026-07-06T08:59:00', N'Supplies Transportation
Old system ref: 5182', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (5184, '2026-07-02', '2026-07-02T10:25:00', '2026-07-02T10:45:00', '2026-07-02T14:39:00', '2026-07-02T14:43:00', '2026-07-06T08:34:00', '2026-07-06T08:45:00', N'Supplies Transportation
Old system ref: 5184', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (5186, '2026-07-02', '2026-07-02T08:06:00', '2026-07-02T09:26:00', '2026-07-05T12:38:00', '2026-07-05T12:42:00', '2026-07-05T15:06:00', '2026-07-05T15:19:00', N'Vehicle Rent For Project implementation
Old system ref: 5186', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (5187, '2026-07-02', '2026-07-02T10:08:00', '2026-07-02T10:48:00', '2026-07-02T15:17:00', '2026-07-05T08:05:00', '2026-07-05T09:04:00', '2026-07-05T09:42:00', N'Office Rent
Old system ref: 5187', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (5188, '2026-07-05', '2026-07-05T08:22:00', '2026-07-05T10:04:00', '2026-07-07T08:36:00', '2026-07-07T09:16:00', '2026-07-08T14:31:00', '2026-07-08T14:59:00', N'IMC-PHA- Support staff Salaries for Jan 26
Old system ref: 5188', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (5192, '2026-07-05', '2026-07-05T13:11:00', '2026-07-05T14:21:00', '2026-07-06T08:20:00', '2026-07-06T08:29:00', '2026-07-07T10:46:00', '2026-07-07T10:56:00', N'Vehicles rental for Health promotion workshop
Old system ref: 5192', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5194, '2026-07-06', '2026-07-06T11:29:00', '2026-07-06T12:34:00', '2026-07-07T15:57:00', '2026-07-08T08:42:00', '2026-07-09T15:06:00', '2026-07-09T15:14:00', N'Rehabitation Kilik PHC
Old system ref: 5194', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5195, '2026-07-06', '2026-07-06T08:10:00', '2026-07-06T08:47:00', '2026-07-06T13:55:00', '2026-07-06T13:59:00', '2026-07-07T08:05:00', '2026-07-07T08:07:00', N'Stationary
Old system ref: 5195', N'Normal', N'Kassala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5196, '2026-07-07', '2026-07-07T08:12:00', '2026-07-07T08:56:00', '2026-07-07T11:24:00', '2026-07-07T12:09:00', '2026-07-07T13:37:00', '2026-07-07T13:56:00', N'Opration Cost Buram Guesehuse
Old system ref: 5196', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (5197, '2026-07-07', '2026-07-07T09:33:00', '2026-07-07T10:09:00', '2026-07-07T13:58:00', '2026-07-07T14:36:00', '2026-07-08T15:09:00', '2026-07-08T15:23:00', N'Quest house rent kassala
Old system ref: 5197', N'Normal', N'Kassala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5198, '2026-07-08', '2026-07-08T08:28:00', '2026-07-08T09:45:00', '2026-07-09T15:09:00', '2026-07-09T15:33:00', '2026-07-12T09:14:00', '2026-07-12T09:38:00', N'Shataya Rehabilitation
Old system ref: 5198', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (5199, '2026-07-08', '2026-07-08T12:19:00', '2026-07-08T13:24:00', '2026-07-08T14:29:00', '2026-07-08T14:35:00', '2026-07-12T10:15:00', '2026-07-12T10:52:00', N'Car rent -kassala
Old system ref: 5199', N'Normal', N'Kassala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (5202, '2026-07-09', '2026-07-09T11:08:00', '2026-07-09T12:26:00', '2026-07-12T15:56:00', '2026-07-13T08:34:00', '2026-07-14T10:48:00', '2026-07-14T11:18:00', N'IMC -BHA Insentive for Lead Mother Support Group for Dec.2025 and Jan 2026
Old system ref: 5202', N'Urgent', N'Nyala Field Office', N'ADM-2026', N'PO', N'mona.staff@demo.org', N'Admin Manager'),
    (5203, '2026-07-09', '2026-07-09T09:12:00', '2026-07-09T11:08:00', '2026-07-09T15:09:00', '2026-07-09T15:39:00', '2026-07-13T11:02:00', '2026-07-13T11:39:00', N'Campain Shataya Locality
Old system ref: 5203', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (5204, '2026-07-09', '2026-07-09T09:22:00', '2026-07-09T10:26:00', '2026-07-09T12:52:00', '2026-07-09T13:13:00', '2026-07-13T10:08:00', '2026-07-13T10:41:00', N'Campain Shataya Locality
Old system ref: 5204', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (5207, '2026-07-12', '2026-07-12T11:34:00', '2026-07-12T12:29:00', '2026-07-13T13:24:00', '2026-07-13T13:27:00', '2026-07-14T12:04:00', '2026-07-14T12:39:00', N'Transportation LNS from Nyala to Buram
Old system ref: 5207', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (5208, '2026-07-12', '2026-07-12T12:29:00', '2026-07-12T12:44:00', '2026-07-14T09:13:00', '2026-07-14T09:29:00', '2026-07-15T09:38:00', '2026-07-15T09:52:00', N'Transportation LNS from Nyala to Shataia locality
Old system ref: 5208', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'mona.staff@demo.org', N'Admin Manager'),
    (5209, '2026-07-13', '2026-07-13T11:28:00', '2026-07-13T12:27:00', '2026-07-13T12:54:00', '2026-07-13T13:38:00', '2026-07-14T14:07:00', '2026-07-14T14:15:00', N'Operational Advance January 2026
Old system ref: 5209', N'Normal', N'Port Sudan Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (5212, '2026-07-13', '2026-07-13T11:38:00', '2026-07-13T12:56:00', '2026-07-15T09:52:00', '2026-07-15T10:10:00', '2026-07-16T12:12:00', '2026-07-16T12:29:00', N'Rental car for Mobile Nutrition for Buram Loclailty
Old system ref: 5212', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (5213, '2026-07-14', '2026-07-14T08:04:00', '2026-07-14T09:53:00', '2026-07-15T12:17:00', '2026-07-15T13:02:00', '2026-07-15T14:57:00', '2026-07-15T15:02:00', N'Rental Car for Mobile Nutrition in January for Buran Locality
Old system ref: 5213', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5214, '2026-07-14', '2026-07-14T09:07:00', '2026-07-14T09:32:00', '2026-07-15T12:35:00', '2026-07-15T12:48:00', '2026-07-19T10:01:00', '2026-07-19T10:27:00', N'Rental Car for Mobile Nutrition in January for Kubum Locality
Old system ref: 5214', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (5215, '2026-07-15', '2026-07-15T12:47:00', '2026-07-15T13:40:00', '2026-07-16T10:21:00', '2026-07-16T10:33:00', '2026-07-19T11:37:00', '2026-07-19T12:03:00', N'Rental Car for Mobile Nutrition in Dec for Kubum Locality
Old system ref: 5215', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (5216, '2026-07-15', '2026-07-15T08:13:00', '2026-07-15T08:33:00', '2026-07-16T08:24:00', '2026-07-16T08:40:00', '2026-07-19T10:28:00', '2026-07-19T10:33:00', N'Rental Car for Mobile Nutrition in Dec for East Jabal Mara Locality
Old system ref: 5216', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (6211, '2026-07-16', '2026-07-16T12:22:00', '2026-07-16T13:50:00', '2026-07-20T08:16:00', '2026-07-20T08:54:00', '2026-07-21T08:15:00', '2026-07-21T08:44:00', N'NIDO Salaries for the Month of Jan 2025
Old system ref: 6211', N'Normal', N'Port Sudan Office', N'EDU-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (6212, '2026-07-16', '2026-07-16T09:01:00', '2026-07-16T09:22:00', '2026-07-16T15:24:00', '2026-07-16T15:46:00', '2026-07-19T11:41:00', '2026-07-19T12:13:00', N'Rehabitation for Leaba SC Jabal Marra Locality
Old system ref: 6212', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (6214, '2026-07-16', '2026-07-16T09:38:00', '2026-07-16T10:14:00', '2026-07-19T11:57:00', '2026-07-19T12:31:00', '2026-07-20T12:30:00', '2026-07-20T12:49:00', N'Registration support – Huda’s daughter
Old system ref: 6214', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (6216, '2026-07-19', '2026-07-19T09:12:00', '2026-07-19T10:21:00', '2026-07-19T12:25:00', '2026-07-19T12:30:00', '2026-07-21T08:04:00', '2026-07-21T08:40:00', N'Rent car for mobile haelth in buram Jan-26
Old system ref: 6216', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (6217, '2026-07-19', '2026-07-19T12:15:00', '2026-07-19T12:40:00', '2026-07-20T13:59:00', '2026-07-20T14:23:00', '2026-07-20T14:52:00', '2026-07-20T15:29:00', N'Rent car for mobile haelth in East jaal marra -Dec
Old system ref: 6217', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (6218, '2026-07-20', '2026-07-20T10:28:00', '2026-07-20T10:37:00', '2026-07-21T09:57:00', '2026-07-21T10:18:00', '2026-07-23T08:20:00', '2026-07-23T08:44:00', N'Rent car for mobile haelth in East jaal marra -Jan
Old system ref: 6218', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (6220, '2026-07-20', '2026-07-20T09:32:00', '2026-07-20T11:21:00', '2026-07-21T15:21:00', '2026-07-21T15:39:00', '2026-07-23T12:25:00', '2026-07-23T12:34:00', N'Rental Car for Nutrition Mobile in Dec for East jabal Marra Locality
Old system ref: 6220', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (6221, '2026-07-21', '2026-07-21T12:43:00', '2026-07-21T14:28:00', '2026-07-22T15:58:00', '2026-07-23T08:05:00', '2026-07-26T09:28:00', '2026-07-26T09:37:00', N'Rental Car for Nutrition Mobile for Jan-26 for East jabal Marra Locality
Old system ref: 6221', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (6222, '2026-07-21', '2026-07-21T08:54:00', '2026-07-21T10:04:00', '2026-07-22T12:41:00', '2026-07-22T13:17:00', '2026-07-26T09:18:00', '2026-07-26T09:51:00', N'Rental Car for Nutrition Mobile in Jan for Shataia Locality
Old system ref: 6222', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (6223, '2026-07-22', '2026-07-22T13:19:00', '2026-07-22T14:53:00', '2026-07-26T13:19:00', '2026-07-26T13:32:00', '2026-07-28T10:26:00', '2026-07-28T10:28:00', N'Rental Car for Nutrition Mobile in Dec for Shataia Locality
Old system ref: 6223', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (6224, '2026-07-22', '2026-07-22T09:17:00', '2026-07-22T09:40:00', '2026-07-22T14:04:00', '2026-07-22T14:34:00', '2026-07-26T11:31:00', '2026-07-26T11:36:00', N'Rental car for program activity to Buram locality for ten days
Old system ref: 6224', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (6225, '2026-07-23', '2026-07-23T11:35:00', '2026-07-23T12:17:00', '2026-07-26T15:06:00', '2026-07-26T15:52:00', '2026-07-28T10:54:00', '2026-07-28T11:04:00', N'Rental car for program activity to East-Jabbal Marra locality
Old system ref: 6225', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (6226, '2026-07-23', '2026-07-23T09:39:00', '2026-07-23T11:37:00', '2026-07-26T08:55:00', '2026-07-26T09:15:00', '2026-07-27T12:18:00', '2026-07-27T12:51:00', N'Rental car for program activity to Shataia locality
Old system ref: 6226', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (6231, '2026-07-23', '2026-07-23T10:36:00', '2026-07-23T12:10:00', '2026-07-26T14:34:00', '2026-07-26T14:42:00', '2026-07-28T10:18:00', '2026-07-28T10:30:00', N'20% of Remain payment of ERP system
Old system ref: 6231', N'Normal', N'Port Sudan Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (6232, '2026-07-26', '2026-07-26T08:43:00', '2026-07-26T10:23:00', '2026-07-26T12:26:00', '2026-07-26T13:15:00', '2026-07-27T08:05:00', '2026-07-27T08:41:00', N'Internet activation for guest house
Old system ref: 6232', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (6233, '2026-07-26', '2026-07-26T11:54:00', '2026-07-26T12:38:00', '2026-07-27T12:50:00', '2026-07-27T13:28:00', '2026-07-27T15:13:00', '2026-07-27T15:39:00', N'Internet for Office (Max-net ) of Fab 2026
Old system ref: 6233', N'Normal', N'Port Sudan Office', N'ADM-2026', N'PO', N'mona.staff@demo.org', N'Admin Manager'),
    (6234, '2026-07-27', '2026-07-27T09:21:00', '2026-07-27T11:19:00', '2026-07-28T15:18:00', '2026-07-28T15:23:00', '2026-07-30T08:33:00', '2026-07-30T08:53:00', N'Air ticket booking
Old system ref: 6234', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (6235, '2026-07-27', '2026-07-27T12:20:00', '2026-07-27T13:36:00', '2026-07-29T10:15:00', '2026-07-29T10:23:00', '2026-07-29T13:25:00', '2026-07-29T13:48:00', N'Rental Car for Mobile Health in Dec for Shataia locality
Old system ref: 6235', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (6236, '2026-07-28', '2026-07-28T10:06:00', '2026-07-28T11:18:00', '2026-07-29T10:13:00', '2026-07-29T10:19:00', '2026-07-30T14:50:00', '2026-07-30T15:15:00', N'Rental Car for Mobile Health in January for Shataia locality
Old system ref: 6236', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (6237, '2026-07-28', '2026-07-28T10:41:00', '2026-07-28T11:54:00', '2026-07-30T09:49:00', '2026-07-30T10:17:00', '2026-07-30T15:30:00', '2026-07-30T15:43:00', N'Car Rent From Lieba To Feana For Supply Transportaion
Old system ref: 6237', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (6239, '2026-07-29', '2026-07-29T11:31:00', '2026-07-29T13:08:00', '2026-07-30T14:48:00', '2026-07-30T15:20:00', '2026-08-02T10:33:00', '2026-08-02T11:04:00', N'Transportion & Staionary for H&P workshop
Old system ref: 6239', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (7240, '2026-07-29', '2026-07-29T12:21:00', '2026-07-29T14:08:00', '2026-07-29T15:30:00', '2026-07-29T15:40:00', '2026-08-02T11:20:00', '2026-08-02T11:46:00', N'Per diem for 2 support Staff
Old system ref: 7240', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7242, '2026-07-30', '2026-07-30T09:09:00', '2026-07-30T09:45:00', '2026-08-02T14:45:00', '2026-08-02T15:34:00', '2026-08-03T12:50:00', '2026-08-03T13:24:00', N'Stationry for Office
Old system ref: 7242', N'Normal', N'Port Sudan Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7243, '2026-07-30', '2026-07-30T12:09:00', '2026-07-30T12:24:00', '2026-08-02T14:28:00', '2026-08-02T14:42:00', '2026-08-02T15:08:00', '2026-08-02T15:47:00', N'Rental car for Mobile Health in East Jabal Marra for January
Old system ref: 7243', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7244, '2026-07-30', '2026-07-30T10:08:00', '2026-07-30T11:52:00', '2026-08-02T11:39:00', '2026-08-02T11:53:00', '2026-08-02T15:16:00', '2026-08-02T15:20:00', N'Printing of Roll-Up Stands
Old system ref: 7244', N'Normal', N'Port Sudan Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7246, '2026-08-02', '2026-08-02T12:31:00', '2026-08-02T12:59:00', '2026-08-03T12:31:00', '2026-08-03T13:20:00', '2026-08-05T09:07:00', '2026-08-05T09:29:00', N'DSA for NIDO Staff Conduted Monitoring to all PHC in Buram Locality
Old system ref: 7246', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7247, '2026-08-02', '2026-08-02T11:51:00', '2026-08-02T12:39:00', '2026-08-04T10:33:00', '2026-08-04T10:37:00', '2026-08-06T09:24:00', '2026-08-06T09:32:00', N'DSA for NIDO Staff Conduted Monitoring to all PHC in Shataia Locality
Old system ref: 7247', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7248, '2026-08-03', '2026-08-03T09:45:00', '2026-08-03T09:57:00', '2026-08-04T10:40:00', '2026-08-04T11:29:00', '2026-08-05T10:04:00', '2026-08-05T10:16:00', N'Request for Administration Advance
Old system ref: 7248', N'Normal', N'Kassala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (7249, '2026-08-03', '2026-08-03T11:55:00', '2026-08-03T13:51:00', '2026-08-04T11:35:00', '2026-08-04T11:46:00', '2026-08-05T15:40:00', '2026-08-05T15:59:00', N'Incentives for Volunteers batch 4
Old system ref: 7249', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Project Manager'),
    (7250, '2026-08-04', '2026-08-04T08:07:00', '2026-08-04T09:16:00', '2026-08-05T14:46:00', '2026-08-05T15:15:00', '2026-08-06T15:56:00', '2026-08-09T08:05:00', N'Transportion & staionary for H&P workshop
Old system ref: 7250', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (7251, '2026-08-04', '2026-08-04T08:24:00', '2026-08-04T09:11:00', '2026-08-04T09:31:00', '2026-08-04T09:59:00', '2026-08-04T15:08:00', '2026-08-04T15:37:00', N'Quest house Suport
Old system ref: 7251', N'Normal', N'Kassala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7254, '2026-08-05', '2026-08-05T11:53:00', '2026-08-05T13:23:00', '2026-08-06T08:45:00', '2026-08-06T08:48:00', '2026-08-09T13:00:00', '2026-08-09T13:20:00', N'Shataya - Two water Container
Old system ref: 7254', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7255, '2026-08-05', '2026-08-05T12:25:00', '2026-08-05T14:17:00', '2026-08-06T10:36:00', '2026-08-06T11:15:00', '2026-08-09T15:26:00', '2026-08-09T15:38:00', N'Shataya-iron washing and Complaints box
Old system ref: 7255', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (7256, '2026-08-05', '2026-08-05T09:15:00', '2026-08-05T09:34:00', '2026-08-06T13:35:00', '2026-08-06T14:24:00', '2026-08-06T15:42:00', '2026-08-06T15:51:00', N'Office Maintenanc
Old system ref: 7256', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (7257, '2026-08-06', '2026-08-06T12:29:00', '2026-08-06T12:37:00', '2026-08-09T12:11:00', '2026-08-09T12:32:00', '2026-08-11T11:19:00', '2026-08-11T11:54:00', N'Quest house euppies
Old system ref: 7257', N'Normal', N'Kassala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7258, '2026-08-06', '2026-08-06T11:47:00', '2026-08-06T12:57:00', '2026-08-09T11:45:00', '2026-08-09T11:51:00', '2026-08-10T12:00:00', '2026-08-10T12:33:00', N'Rental Car for Health Mobile in January to Kubum Locality
Old system ref: 7258', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7259, '2026-08-09', '2026-08-09T09:17:00', '2026-08-09T09:40:00', '2026-08-09T12:28:00', '2026-08-09T13:17:00', '2026-08-11T12:08:00', '2026-08-11T12:22:00', N'Rental Car for Health Mobile in Dec to Kubum Locality
Old system ref: 7259', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7260, '2026-08-09', '2026-08-09T11:26:00', '2026-08-09T12:42:00', '2026-08-11T08:29:00', '2026-08-11T09:07:00', '2026-08-12T15:03:00', '2026-08-12T15:15:00', N'Wooden flooring for the storage room
Old system ref: 7260', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (7261, '2026-08-10', '2026-08-10T09:22:00', '2026-08-10T09:50:00', '2026-08-11T10:24:00', '2026-08-11T10:38:00', '2026-08-12T10:53:00', '2026-08-12T11:09:00', N'Office stationery items
Old system ref: 7261', N'Normal', N'Port Sudan Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7262, '2026-08-10', '2026-08-10T11:54:00', '2026-08-10T13:21:00', '2026-08-11T14:34:00', '2026-08-11T15:15:00', '2026-08-13T08:12:00', '2026-08-13T08:45:00', N'Maintenanc for Kailik and Abrum-PHC
Old system ref: 7262', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (7263, '2026-08-11', '2026-08-11T10:00:00', '2026-08-11T11:40:00', '2026-08-12T14:03:00', '2026-08-12T14:18:00', '2026-08-13T13:02:00', '2026-08-13T13:07:00', N'Legal protection training
Old system ref: 7263', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'huda.procurement@demo.org', N'Admin Manager'),
    (7264, '2026-08-11', '2026-08-11T13:17:00', '2026-08-11T14:34:00', '2026-08-11T15:05:00', '2026-08-11T15:10:00', '2026-08-13T12:05:00', '2026-08-13T12:24:00', N'Icentive for Supervisor form SMoH in Buram Campaign
Old system ref: 7264', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7265, '2026-08-12', '2026-08-12T10:12:00', '2026-08-12T11:38:00', '2026-08-13T13:34:00', '2026-08-13T13:38:00', '2026-08-16T14:52:00', '2026-08-16T15:09:00', N'Icentive for Data Entry form SMoH in Buram Campaign
Old system ref: 7265', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7266, '2026-08-12', '2026-08-12T10:01:00', '2026-08-12T11:47:00', '2026-08-16T08:21:00', '2026-08-16T09:10:00', '2026-08-17T08:05:00', '2026-08-17T08:11:00', N'Icentive for Reporting form SMoH in Buram Campaign
Old system ref: 7266', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7267, '2026-08-12', '2026-08-12T10:27:00', '2026-08-12T11:36:00', '2026-08-12T14:13:00', '2026-08-12T14:34:00', '2026-08-13T14:22:00', '2026-08-13T14:27:00', N'Icentive for Participant in Buram Integrated Nut Campaign
Old system ref: 7267', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (7268, '2026-08-13', '2026-08-13T12:22:00', '2026-08-13T12:38:00', '2026-08-16T12:05:00', '2026-08-16T12:30:00', '2026-08-16T15:31:00', '2026-08-17T08:05:00', N'Rental car for Transportaion Participant for Buram Campaign
Old system ref: 7268', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7269, '2026-08-13', '2026-08-13T11:09:00', '2026-08-13T12:17:00', '2026-08-13T15:21:00', '2026-08-13T15:55:00', '2026-08-17T13:41:00', '2026-08-17T14:09:00', N'Incentive for Team leader in Buram Nut Campaign
Old system ref: 7269', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7271, '2026-08-16', '2026-08-16T08:00:00', '2026-08-16T09:54:00', '2026-08-17T13:26:00', '2026-08-17T14:15:00', '2026-08-18T12:48:00', '2026-08-18T13:15:00', N'Rental Car from Nyala to Buram for Nut Campaign
Old system ref: 7271', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7272, '2026-08-16', '2026-08-16T13:13:00', '2026-08-16T14:55:00', '2026-08-17T11:22:00', '2026-08-17T12:11:00', '2026-08-19T10:56:00', '2026-08-19T11:15:00', N'Rental Car from Nyala to Buram for Nut Campaign 2
Old system ref: 7272', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7273, '2026-08-17', '2026-08-17T08:21:00', '2026-08-17T10:04:00', '2026-08-18T12:17:00', '2026-08-18T12:35:00', '2026-08-19T10:12:00', '2026-08-19T10:49:00', N'Rental Car from Nyala to Buram for Nut Campaign 3
Old system ref: 7273', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7274, '2026-08-17', '2026-08-17T11:23:00', '2026-08-17T11:47:00', '2026-08-18T12:26:00', '2026-08-18T12:48:00', '2026-08-19T13:11:00', '2026-08-19T13:18:00', N'Rental Local Car from Buram for Nut Campaign
Old system ref: 7274', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7275, '2026-08-18', '2026-08-18T09:48:00', '2026-08-18T11:07:00', '2026-08-18T16:00:00', '2026-08-19T08:27:00', '2026-08-19T14:51:00', '2026-08-19T15:01:00', N'Banner for Integrated Nutrition Campaign in Buram
Old system ref: 7275', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7276, '2026-08-18', '2026-08-18T11:22:00', '2026-08-18T12:12:00', '2026-08-19T10:41:00', '2026-08-19T10:47:00', '2026-08-20T09:21:00', '2026-08-20T09:33:00', N'Print Format and LNS .Referall Cards
Old system ref: 7276', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7277, '2026-08-19', '2026-08-19T09:20:00', '2026-08-19T09:48:00', '2026-08-20T09:30:00', '2026-08-20T09:41:00', '2026-08-20T15:32:00', '2026-08-23T08:03:00', N'Incentive for Participant Distrbuation LNS on all Site
Old system ref: 7277', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (7278, '2026-08-19', '2026-08-19T11:48:00', '2026-08-19T12:51:00', '2026-08-20T10:04:00', '2026-08-20T10:32:00', '2026-08-23T14:11:00', '2026-08-23T14:39:00', N'Incentive for Coordinator in Burm Integrated Nut Campaign
Old system ref: 7278', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7279, '2026-08-19', '2026-08-19T12:17:00', '2026-08-19T12:44:00', '2026-08-20T13:15:00', '2026-08-20T13:58:00', '2026-08-23T13:56:00', '2026-08-23T14:05:00', N'Incentive for Health promotion in Burm Integrated Nut Campaign
Old system ref: 7279', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7280, '2026-08-20', '2026-08-20T09:07:00', '2026-08-20T11:03:00', '2026-08-23T10:02:00', '2026-08-23T10:31:00', '2026-08-23T14:41:00', '2026-08-23T14:45:00', N'Transportation LNS from Buram to all Site for Nut Campaign
Old system ref: 7280', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7281, '2026-08-20', '2026-08-20T10:33:00', '2026-08-20T11:07:00', '2026-08-20T15:18:00', '2026-08-23T08:04:00', '2026-08-24T10:09:00', '2026-08-24T10:39:00', N'Rental Car for Routine Supervison to all PHC in Buram Locality
Old system ref: 7281', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7283, '2026-08-23', '2026-08-23T13:18:00', '2026-08-23T13:30:00', '2026-08-24T09:06:00', '2026-08-24T09:16:00', '2026-08-24T15:10:00', '2026-08-24T15:22:00', N'Rental Sound System and generator for Health Pormotion in Buram
Old system ref: 7283', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7284, '2026-08-23', '2026-08-23T08:44:00', '2026-08-23T10:41:00', '2026-08-25T09:20:00', '2026-08-25T09:52:00', '2026-08-26T09:37:00', '2026-08-26T09:41:00', N'Visibilty for Supervisor & Team Leader in Buram Nut Campaign
Old system ref: 7284', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (7285, '2026-08-24', '2026-08-24T09:04:00', '2026-08-24T10:48:00', '2026-08-24T14:13:00', '2026-08-24T14:58:00', '2026-08-25T08:10:00', '2026-08-25T08:20:00', N'Includes support.medical treatment,transportation
Old system ref: 7285', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (7286, '2026-08-24', '2026-08-24T09:17:00', '2026-08-24T09:27:00', '2026-08-25T11:02:00', '2026-08-25T11:09:00', '2026-08-26T13:50:00', '2026-08-26T13:54:00', N'Monthly incentives for fuel
Old system ref: 7286', N'Urgent', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'sara.finance@demo.org', N'Admin Manager'),
    (7287, '2026-08-25', '2026-08-25T09:15:00', '2026-08-25T09:49:00', '2026-08-25T11:10:00', '2026-08-25T11:41:00', '2026-08-25T13:35:00', '2026-08-25T14:12:00', N'Emergency response for whooping cough
Old system ref: 7287', N'Urgent', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (7288, '2026-08-25', '2026-08-25T12:29:00', '2026-08-25T12:49:00', '2026-08-26T10:03:00', '2026-08-26T10:38:00', '2026-08-26T13:02:00', '2026-08-26T13:39:00', N'Incetive for Supervisor from SMoH in Shataia Campaign
Old system ref: 7288', N'Urgent', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7289, '2026-08-26', '2026-08-26T08:22:00', '2026-08-26T10:21:00', '2026-08-27T09:40:00', '2026-08-27T10:26:00', '2026-08-30T13:50:00', '2026-08-30T13:52:00', N'Incetive for Data Enrtr from SMoH in Shataia Campaign
Old system ref: 7289', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7290, '2026-08-26', '2026-08-26T09:28:00', '2026-08-26T10:18:00', '2026-08-26T11:24:00', '2026-08-26T11:27:00', '2026-08-27T12:40:00', '2026-08-27T13:02:00', N'Incetive fo Reportig from SMoH in Shataia Campaign
Old system ref: 7290', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7291, '2026-08-26', '2026-08-26T12:00:00', '2026-08-26T12:06:00', '2026-08-27T13:07:00', '2026-08-27T13:11:00', '2026-08-30T15:24:00', '2026-08-30T15:34:00', N'Incetive fo Participant in Shataia Campaign
Old system ref: 7291', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'mona.staff@demo.org', N'Admin Manager'),
    (7292, '2026-08-27', '2026-08-27T12:50:00', '2026-08-27T14:39:00', '2026-08-30T12:13:00', '2026-08-30T12:40:00', '2026-08-31T13:15:00', '2026-08-31T13:18:00', N'Rental car for Transportation CNVs from Site to Shataia
Old system ref: 7292', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7293, '2026-08-27', '2026-08-27T08:21:00', '2026-08-27T09:26:00', '2026-08-30T09:13:00', '2026-08-30T09:51:00', '2026-08-30T12:10:00', '2026-08-30T12:21:00', N'Icentive for Team leader in Shataia campaign
Old system ref: 7293', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7294, '2026-08-30', '2026-08-30T09:19:00', '2026-08-30T10:29:00', '2026-08-31T13:08:00', '2026-08-31T13:27:00', '2026-09-02T08:04:00', '2026-09-02T08:22:00', N'Stationery for Shataia Campaign
Old system ref: 7294', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7295, '2026-08-30', '2026-08-30T12:45:00', '2026-08-30T12:52:00', '2026-08-31T13:49:00', '2026-08-31T14:15:00', '2026-09-01T12:32:00', '2026-09-01T12:59:00', N'Rental car from Nyala to Shataia for Campaign
Old system ref: 7295', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7296, '2026-08-31', '2026-08-31T08:38:00', '2026-08-31T10:08:00', '2026-09-01T11:53:00', '2026-09-01T12:17:00', '2026-09-02T14:52:00', '2026-09-02T15:15:00', N'Rental Car from Nyala to Shataia for Campaign 2
Old system ref: 7296', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7297, '2026-08-31', '2026-08-31T08:28:00', '2026-08-31T08:46:00', '2026-08-31T14:50:00', '2026-08-31T15:01:00', '2026-09-02T13:21:00', '2026-09-02T13:46:00', N'Rental Car from Nyala to Shataia for Campaign 2
Old system ref: 7297', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7298, '2026-09-01', '2026-09-01T12:45:00', '2026-09-01T13:52:00', '2026-09-02T10:08:00', '2026-09-02T10:32:00', '2026-09-02T15:13:00', '2026-09-02T15:28:00', N'Rental Car from Nyala to Shataia for Campaign 3
Old system ref: 7298', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7299, '2026-09-01', '2026-09-01T10:26:00', '2026-09-01T12:13:00', '2026-09-02T14:49:00', '2026-09-02T15:37:00', '2026-09-06T11:29:00', '2026-09-06T11:47:00', N'Rental Local Car for Shataia for Campaign
Old system ref: 7299', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7300, '2026-09-02', '2026-09-02T12:53:00', '2026-09-02T14:26:00', '2026-09-02T15:15:00', '2026-09-02T15:24:00', '2026-09-03T13:06:00', '2026-09-03T13:43:00', N'Banner for Shataia Campaign
Old system ref: 7300', N'Urgent', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7301, '2026-09-02', '2026-09-02T12:19:00', '2026-09-02T14:03:00', '2026-09-03T10:43:00', '2026-09-03T11:05:00', '2026-09-06T13:08:00', '2026-09-06T13:39:00', N'Print Format , LNS ,OTPs & Referral Cards for Shatatai Campaign
Old system ref: 7301', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7302, '2026-09-02', '2026-09-02T10:29:00', '2026-09-02T11:09:00', '2026-09-02T13:55:00', '2026-09-02T14:32:00', '2026-09-06T11:01:00', '2026-09-06T11:31:00', N'Incentive for Disitrbuation LNS in Shataia Campaign
Old system ref: 7302', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7303, '2026-09-03', '2026-09-03T10:36:00', '2026-09-03T11:17:00', '2026-09-03T12:04:00', '2026-09-03T12:11:00', '2026-09-06T09:18:00', '2026-09-06T09:42:00', N'Incentive for Coordinator from SMOH in Shataia Campaign
Old system ref: 7303', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7304, '2026-09-03', '2026-09-03T12:41:00', '2026-09-03T14:34:00', '2026-09-06T14:08:00', '2026-09-06T14:53:00', '2026-09-07T09:07:00', '2026-09-07T09:15:00', N'Incentive for Health poromotion from SMOH in Shataia Campaign
Old system ref: 7304', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7305, '2026-09-06', '2026-09-06T09:56:00', '2026-09-06T10:42:00', '2026-09-06T11:33:00', '2026-09-06T12:03:00', '2026-09-07T14:21:00', '2026-09-07T14:32:00', N'Rental Sound System for Health Poromotion in Shataia
Old system ref: 7305', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (7306, '2026-09-06', '2026-09-06T11:43:00', '2026-09-06T13:39:00', '2026-09-06T14:29:00', '2026-09-06T15:01:00', '2026-09-07T15:44:00', '2026-09-07T15:58:00', N'Visibility for Supervisor & Team Leader
Old system ref: 7306', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (7307, '2026-09-07', '2026-09-07T11:10:00', '2026-09-07T12:16:00', '2026-09-07T15:54:00', '2026-09-08T08:42:00', '2026-09-09T11:10:00', '2026-09-09T11:12:00', N'East jabal marra-transportation
Old system ref: 7307', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (7308, '2026-09-07', '2026-09-07T10:28:00', '2026-09-07T10:33:00', '2026-09-07T11:34:00', '2026-09-07T11:37:00', '2026-09-08T08:46:00', '2026-09-08T08:58:00', N'East jabal marr-trnsportation
Old system ref: 7308', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (7310, '2026-09-08', '2026-09-08T13:04:00', '2026-09-08T14:41:00', '2026-09-09T14:41:00', '2026-09-09T15:08:00', '2026-09-13T08:25:00', '2026-09-13T09:03:00', N'East jabal marra -transportation
Old system ref: 7310', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (7311, '2026-09-08', '2026-09-08T13:14:00', '2026-09-08T13:34:00', '2026-09-09T08:13:00', '2026-09-09T08:22:00', '2026-09-10T08:01:00', '2026-09-10T08:37:00', N'Shelter Centers -transportation
Old system ref: 7311', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (7312, '2026-09-08', '2026-09-08T09:54:00', '2026-09-08T11:53:00', '2026-09-09T11:11:00', '2026-09-09T11:49:00', '2026-09-10T08:05:00', '2026-09-10T08:32:00', N'IDPes centers -transportation , Vaccination of Measls
Old system ref: 7312', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (7313, '2026-09-09', '2026-09-09T10:14:00', '2026-09-09T10:49:00', '2026-09-13T09:08:00', '2026-09-13T09:31:00', '2026-09-13T12:08:00', '2026-09-13T12:39:00', N'IDPes Centers-transportation
Old system ref: 7313', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (7315, '2026-09-09', '2026-09-09T09:57:00', '2026-09-09T11:55:00', '2026-09-10T12:17:00', '2026-09-10T12:35:00', '2026-09-14T11:16:00', '2026-09-14T11:23:00', N'Suppervition state -transportation
Old system ref: 7315', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (7316, '2026-09-10', '2026-09-10T08:56:00', '2026-09-10T09:59:00', '2026-09-10T11:47:00', '2026-09-10T12:35:00', '2026-09-13T10:19:00', '2026-09-13T10:54:00', N'Suppervition state -transportation
Old system ref: 7316', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (7317, '2026-09-10', '2026-09-10T10:13:00', '2026-09-10T10:25:00', '2026-09-13T14:37:00', '2026-09-13T14:48:00', '2026-09-14T08:36:00', '2026-09-14T09:01:00', N'SDstate suppervition -transportation
Old system ref: 7317', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (7318, '2026-09-13', '2026-09-13T08:01:00', '2026-09-13T09:11:00', '2026-09-13T13:41:00', '2026-09-13T13:45:00', '2026-09-14T14:52:00', '2026-09-14T15:18:00', N'SDstate suppervition-transportation
Old system ref: 7318', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (7320, '2026-09-13', '2026-09-13T10:56:00', '2026-09-13T12:06:00', '2026-09-13T13:49:00', '2026-09-13T14:12:00', '2026-09-14T09:13:00', '2026-09-14T09:22:00', N'NYALA NORTH-transportation
Old system ref: 7320', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (7321, '2026-09-14', '2026-09-14T08:47:00', '2026-09-14T10:02:00', '2026-09-15T14:04:00', '2026-09-15T14:30:00', '2026-09-17T10:05:00', '2026-09-17T10:08:00', N'Nyala North -transportation
Old system ref: 7321', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager');
INSERT INTO #pr VALUES
    (7322, '2026-09-14', '2026-09-14T10:40:00', '2026-09-14T11:28:00', '2026-09-15T15:27:00', '2026-09-16T08:12:00', '2026-09-17T12:02:00', '2026-09-17T12:28:00', N'Nyala north -health promation
Old system ref: 7322', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (7323, '2026-09-15', '2026-09-15T09:06:00', '2026-09-15T09:27:00', '2026-09-15T13:23:00', '2026-09-15T13:27:00', '2026-09-16T08:04:00', '2026-09-16T08:36:00', N'NYALA-TRANSPORTATION
Old system ref: 7323', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (7324, '2026-09-15', '2026-09-15T10:17:00', '2026-09-15T10:52:00', '2026-09-15T15:27:00', '2026-09-15T15:47:00', '2026-09-16T15:22:00', '2026-09-16T15:33:00', N'NYALA -TRANSPORTATION
Old system ref: 7324', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (7325, '2026-09-15', '2026-09-15T13:10:00', '2026-09-15T13:15:00', '2026-09-16T12:59:00', '2026-09-16T13:09:00', '2026-09-17T15:41:00', '2026-09-17T15:43:00', N'NYALA NORTH -TRANSPORTATION
Old system ref: 7325', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (7326, '2026-09-16', '2026-09-16T10:31:00', '2026-09-16T10:37:00', '2026-09-17T12:49:00', '2026-09-17T13:06:00', '2026-09-20T13:58:00', '2026-09-20T14:35:00', N'Nyala -transportation
Old system ref: 7326', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (7328, '2026-09-16', '2026-09-16T09:05:00', '2026-09-16T10:06:00', '2026-09-16T12:47:00', '2026-09-16T13:28:00', '2026-09-16T13:49:00', '2026-09-16T14:10:00', N'NYALA-TRANSPORTATION
Old system ref: 7328', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (7329, '2026-09-17', '2026-09-17T10:19:00', '2026-09-17T12:01:00', '2026-09-20T10:11:00', '2026-09-20T10:14:00', '2026-09-21T08:22:00', '2026-09-21T08:33:00', N'Nyala -transportation
Old system ref: 7329', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (7330, '2026-09-17', '2026-09-17T09:54:00', '2026-09-17T10:57:00', '2026-09-17T13:19:00', '2026-09-17T13:34:00', '2026-09-21T09:39:00', '2026-09-21T10:01:00', N'Fasting bag nido office staff in ED
Old system ref: 7330', N'Normal', N'El Obeid Field Office', N'EDU-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Project Manager'),
    (7331, '2026-09-20', '2026-09-20T10:02:00', '2026-09-20T10:40:00', '2026-09-21T13:28:00', '2026-09-21T13:34:00', '2026-09-22T15:06:00', '2026-09-22T15:36:00', N'NYALA NOURTH -TRANSPORTATION
Old system ref: 7331', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (7332, '2026-09-20', '2026-09-20T08:44:00', '2026-09-20T09:54:00', '2026-09-21T12:50:00', '2026-09-21T13:19:00', '2026-09-23T10:29:00', '2026-09-23T11:02:00', N'Kassala office Support of Ramadan
Old system ref: 7332', N'Normal', N'Kassala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7333, '2026-09-21', '2026-09-21T12:15:00', '2026-09-21T12:34:00', '2026-09-22T13:11:00', '2026-09-22T13:36:00', '2026-09-24T08:35:00', '2026-09-24T08:48:00', N'Air condition & motor for Quest house
Old system ref: 7333', N'Normal', N'Kassala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (7334, '2026-09-21', '2026-09-21T08:51:00', '2026-09-21T09:08:00', '2026-09-21T11:47:00', '2026-09-21T12:03:00', '2026-09-22T15:47:00', '2026-09-23T08:09:00', N'Vehicle Rent for NIDO office for January2026
Old system ref: 7334', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (8334, '2026-09-22', '2026-09-22T10:45:00', '2026-09-22T11:51:00', '2026-09-22T13:03:00', '2026-09-22T13:42:00', '2026-09-23T11:40:00', '2026-09-23T12:19:00', N'Fasting bag
Old system ref: 8334', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8335, '2026-09-22', '2026-09-22T09:06:00', '2026-09-22T10:02:00', '2026-09-23T13:00:00', '2026-09-23T13:19:00', '2026-09-27T08:54:00', '2026-09-27T09:18:00', N'Support transportation supply
Old system ref: 8335', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8337, '2026-09-22', '2026-09-22T09:31:00', '2026-09-22T10:53:00', '2026-09-23T09:51:00', '2026-09-23T10:18:00', '2026-09-24T08:42:00', '2026-09-24T09:03:00', N'East jabal marra -Health promation
Old system ref: 8337', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8338, '2026-09-23', '2026-09-23T10:04:00', '2026-09-23T11:15:00', '2026-09-24T15:01:00', '2026-09-24T15:06:00', '2026-09-27T10:56:00', '2026-09-27T10:58:00', N'In Kind and Refreshment
Old system ref: 8338', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (8339, '2026-09-23', '2026-09-23T09:00:00', '2026-09-23T10:08:00', '2026-09-24T14:01:00', '2026-09-24T14:43:00', '2026-09-27T10:08:00', '2026-09-27T10:33:00', N'Incentive for facilitator
Old system ref: 8339', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Project Manager'),
    (8341, '2026-09-24', '2026-09-24T08:13:00', '2026-09-24T09:34:00', '2026-09-27T13:31:00', '2026-09-27T13:56:00', '2026-09-29T10:50:00', '2026-09-29T11:06:00', N'Vehicle Rental Car Agreement for health education session
Old system ref: 8341', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'huda.procurement@demo.org', N'Admin Manager'),
    (8342, '2026-09-24', '2026-09-24T11:45:00', '2026-09-24T13:26:00', '2026-09-24T15:31:00', '2026-09-27T08:19:00', '2026-09-28T11:02:00', '2026-09-28T11:12:00', N'Ramadan Items for Guest House
Old system ref: 8342', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8343, '2026-09-27', '2026-09-27T10:22:00', '2026-09-27T11:48:00', '2026-09-28T15:33:00', '2026-09-28T15:52:00', '2026-09-29T08:34:00', '2026-09-29T08:56:00', N'DRR traning for 2 days
Old system ref: 8343', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'huda.procurement@demo.org', N'Admin Manager'),
    (8344, '2026-09-27', '2026-09-27T13:16:00', '2026-09-27T13:53:00', '2026-09-29T08:34:00', '2026-09-29T08:42:00', '2026-09-30T14:57:00', '2026-09-30T15:22:00', N'Fuel car -kassala
Old system ref: 8344', N'Normal', N'Kassala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8346, '2026-09-28', '2026-09-28T12:53:00', '2026-09-28T14:45:00', '2026-09-29T14:45:00', '2026-09-29T15:13:00', '2026-10-01T13:39:00', '2026-10-01T14:06:00', N'Ramdan Items for Port Sudan Office
Old system ref: 8346', N'Urgent', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8347, '2026-09-28', '2026-09-28T08:03:00', '2026-09-28T09:23:00', '2026-09-28T10:10:00', '2026-09-28T10:38:00', '2026-09-28T12:40:00', '2026-09-28T13:19:00', N'DSA for NIDO staff- visit shattaya
Old system ref: 8347', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8348, '2026-09-29', '2026-09-29T12:02:00', '2026-09-29T13:22:00', '2026-09-29T15:22:00', '2026-09-29T15:49:00', '2026-10-01T11:50:00', '2026-10-01T12:04:00', N'Rental Car for Monitoring to all PHC in East Jabal Marra
Old system ref: 8348', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8349, '2026-09-29', '2026-09-29T12:40:00', '2026-09-29T12:46:00', '2026-09-30T12:13:00', '2026-09-30T12:23:00', '2026-09-30T14:01:00', '2026-09-30T14:22:00', N'Vehicle Registration & Licensing Fees – Administrative Expenses
Old system ref: 8349', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (8350, '2026-09-29', '2026-09-29T10:07:00', '2026-09-29T10:21:00', '2026-09-29T15:44:00', '2026-09-30T08:29:00', '2026-10-01T12:14:00', '2026-10-01T12:37:00', N'DSA for NIDO staff - conduct field mission
Old system ref: 8350', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8351, '2026-09-30', '2026-09-30T12:57:00', '2026-09-30T14:10:00', '2026-10-01T12:24:00', '2026-10-01T13:01:00', '2026-10-04T13:43:00', '2026-10-04T14:09:00', N'Incetive for SMoH Staff Conducted Evaluation to all PHC
Old system ref: 8351', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (8352, '2026-09-30', '2026-09-30T08:14:00', '2026-09-30T09:45:00', '2026-10-01T13:54:00', '2026-10-01T14:39:00', '2026-10-04T14:54:00', '2026-10-04T15:12:00', N'Rental car for Evaluation to Kubum & Shataia PHC
Old system ref: 8352', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (8353, '2026-10-01', '2026-10-01T11:24:00', '2026-10-01T12:37:00', '2026-10-04T13:58:00', '2026-10-04T14:07:00', '2026-10-05T10:31:00', '2026-10-05T10:43:00', N'Rental car for Evaluation to Kubum & Shataia PHC
Old system ref: 8353', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8354, '2026-10-01', '2026-10-01T13:06:00', '2026-10-01T13:15:00', '2026-10-04T11:02:00', '2026-10-04T11:45:00', '2026-10-04T14:18:00', '2026-10-04T14:25:00', N'DSA for NIDO staff - conduct field mission
Old system ref: 8354', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8355, '2026-10-04', '2026-10-04T11:09:00', '2026-10-04T12:32:00', '2026-10-05T14:22:00', '2026-10-05T14:40:00', '2026-10-06T13:32:00', '2026-10-06T14:08:00', N'Rental car for Routine Supervison to all PHC in Shataia Locality
Old system ref: 8355', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (8356, '2026-10-04', '2026-10-04T08:20:00', '2026-10-04T09:46:00', '2026-10-05T13:35:00', '2026-10-05T13:47:00', '2026-10-07T08:16:00', '2026-10-07T08:30:00', N'DSA for facilitator CBPNs
Old system ref: 8356', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8357, '2026-10-05', '2026-10-05T09:26:00', '2026-10-05T10:49:00', '2026-10-05T15:10:00', '2026-10-05T15:38:00', '2026-10-06T09:04:00', '2026-10-06T09:38:00', N'DSA for facililator for training CBPNs
Old system ref: 8357', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8358, '2026-10-05', '2026-10-05T10:42:00', '2026-10-05T12:10:00', '2026-10-06T15:35:00', '2026-10-07T08:01:00', '2026-10-07T12:31:00', '2026-10-07T13:01:00', N'DSA for representativefo ministry of agriculutre
Old system ref: 8358', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8359, '2026-10-06', '2026-10-06T11:04:00', '2026-10-06T11:12:00', '2026-10-08T08:20:00', '2026-10-08T08:42:00', '2026-10-11T08:10:00', '2026-10-11T08:42:00', N'DSA for facilitator of agriculture session
Old system ref: 8359', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8360, '2026-10-06', '2026-10-06T08:20:00', '2026-10-06T08:43:00', '2026-10-07T09:26:00', '2026-10-07T09:32:00', '2026-10-08T09:37:00', '2026-10-08T09:53:00', N'Vehicle rent for shattaya locality
Old system ref: 8360', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8361, '2026-10-06', '2026-10-06T12:50:00', '2026-10-06T14:30:00', '2026-10-08T12:25:00', '2026-10-08T12:55:00', '2026-10-12T11:01:00', '2026-10-12T11:11:00', N'Vehcile rent for shattaya -conduct field mission
Old system ref: 8361', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8362, '2026-10-07', '2026-10-07T09:57:00', '2026-10-07T10:13:00', '2026-10-07T15:18:00', '2026-10-07T15:23:00', '2026-10-08T12:04:00', '2026-10-08T12:38:00', N'Stationariess for training participant
Old system ref: 8362', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8363, '2026-10-07', '2026-10-07T13:15:00', '2026-10-07T15:02:00', '2026-10-11T11:38:00', '2026-10-11T11:47:00', '2026-10-11T14:17:00', '2026-10-11T14:51:00', N'Refreshment for training
Old system ref: 8363', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8364, '2026-10-08', '2026-10-08T11:44:00', '2026-10-08T13:33:00', '2026-10-12T09:42:00', '2026-10-12T09:53:00', '2026-10-13T10:03:00', '2026-10-13T10:17:00', N'Vehcile rent for transiportation of participant CBPN training
Old system ref: 8364', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (8365, '2026-10-08', '2026-10-08T10:52:00', '2026-10-08T12:17:00', '2026-10-11T11:16:00', '2026-10-11T11:44:00', '2026-10-12T10:55:00', '2026-10-12T11:05:00', N'DSA for NIDO staff -conduct field mission
Old system ref: 8365', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8367, '2026-10-11', '2026-10-11T12:56:00', '2026-10-11T14:36:00', '2026-10-13T12:21:00', '2026-10-13T12:39:00', '2026-10-14T12:35:00', '2026-10-14T12:48:00', N'Printing Matericis and Stasianniory
Old system ref: 8367', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'huda.procurement@demo.org', N'Project Manager'),
    (8368, '2026-10-11', '2026-10-11T13:08:00', '2026-10-11T14:16:00', '2026-10-12T11:38:00', '2026-10-12T11:49:00', '2026-10-14T09:53:00', '2026-10-14T10:09:00', N'Appeal fees in acomplaint by employees of the Abudemat center
Old system ref: 8368', N'Normal', N'El Obeid Field Office', N'ADM-2026', N'PO', N'omar.finance@demo.org', N'Admin Manager'),
    (8370, '2026-10-12', '2026-10-12T09:27:00', '2026-10-12T10:56:00', '2026-10-14T08:57:00', '2026-10-14T09:17:00', '2026-10-15T09:24:00', '2026-10-15T09:27:00', N'Operational Advance – Cost Allocation
Old system ref: 8370', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8371, '2026-10-12', '2026-10-12T13:03:00', '2026-10-12T13:21:00', '2026-10-13T11:15:00', '2026-10-13T11:36:00', '2026-10-15T09:07:00', '2026-10-15T09:26:00', N'Vehicle Rent For Mobile Clinic in Kabum Locality
Old system ref: 8371', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8372, '2026-10-12', '2026-10-12T10:10:00', '2026-10-12T11:55:00', '2026-10-13T11:59:00', '2026-10-13T12:40:00', '2026-10-14T14:29:00', '2026-10-14T14:48:00', N'Vehicle Rent For Mobile Clinic in Buram Locality
Old system ref: 8372', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8373, '2026-10-13', '2026-10-13T08:20:00', '2026-10-13T10:10:00', '2026-10-14T14:27:00', '2026-10-14T14:59:00', '2026-10-15T15:23:00', '2026-10-15T15:36:00', N'Vehicle Rent From Nyala to Kabum For Supervision
Old system ref: 8373', N'Urgent', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8374, '2026-10-13', '2026-10-13T09:59:00', '2026-10-13T10:57:00', '2026-10-13T11:30:00', '2026-10-13T12:00:00', '2026-10-15T10:11:00', '2026-10-15T10:16:00', N'Vehicle Rent From Nyala to Kabum For Supervision
Old system ref: 8374', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8375, '2026-10-14', '2026-10-14T13:19:00', '2026-10-14T14:23:00', '2026-10-15T09:09:00', '2026-10-15T09:55:00', '2026-10-15T12:35:00', '2026-10-15T12:52:00', N'Refreshment For Kabum Supervision Mission
Old system ref: 8375', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8376, '2026-10-14', '2026-10-14T11:54:00', '2026-10-14T13:00:00', '2026-10-18T11:08:00', '2026-10-18T11:39:00', '2026-10-20T08:19:00', '2026-10-20T08:34:00', N'Consumable items For Mobile Teams (Stationaries )
Old system ref: 8376', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8377, '2026-10-15', '2026-10-15T11:44:00', '2026-10-15T13:22:00', '2026-10-18T10:58:00', '2026-10-18T11:13:00', '2026-10-20T09:05:00', '2026-10-20T09:08:00', N'Laptop
Old system ref: 8377', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8378, '2026-10-15', '2026-10-15T12:28:00', '2026-10-15T12:46:00', '2026-10-19T08:06:00', '2026-10-19T08:55:00', '2026-10-20T12:16:00', '2026-10-20T12:35:00', N'Stationaries for PHCs requirement
Old system ref: 8378', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8379, '2026-10-18', '2026-10-18T11:36:00', '2026-10-18T12:22:00', '2026-10-20T08:32:00', '2026-10-20T09:19:00', '2026-10-20T15:04:00', '2026-10-20T15:27:00', N'Stationaries for PHCs
Old system ref: 8379', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8380, '2026-10-18', '2026-10-18T09:55:00', '2026-10-18T10:41:00', '2026-10-20T08:07:00', '2026-10-20T08:32:00', '2026-10-20T09:40:00', '2026-10-20T09:45:00', N'Guest House Renovation Expenses
Old system ref: 8380', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8381, '2026-10-19', '2026-10-19T10:07:00', '2026-10-19T11:52:00', '2026-10-19T12:21:00', '2026-10-19T12:57:00', '2026-10-21T10:57:00', '2026-10-21T11:06:00', N'UNICEF -Salary of feb 2026-suport staff
Old system ref: 8381', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8382, '2026-10-19', '2026-10-19T11:33:00', '2026-10-19T12:53:00', '2026-10-20T09:43:00', '2026-10-20T09:46:00', '2026-10-20T10:50:00', '2026-10-20T10:54:00', N'Request for Urological Surgery for the Child Mohammed Ibrahim
Old system ref: 8382', N'Normal', N'Port Sudan Office', N'WASH-2026', N'PO', N'mona.staff@demo.org', N'Project Manager'),
    (8383, '2026-10-19', '2026-10-19T10:12:00', '2026-10-19T11:04:00', '2026-10-21T09:24:00', '2026-10-21T09:45:00', '2026-10-25T08:07:00', '2026-10-25T08:24:00', N'IMC-Salary for Feb-2026
Old system ref: 8383', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8384, '2026-10-20', '2026-10-20T08:56:00', '2026-10-20T09:16:00', '2026-10-21T11:20:00', '2026-10-21T11:44:00', '2026-10-22T15:39:00', '2026-10-22T15:45:00', N'SHF-Salary for Februry
Old system ref: 8384', N'Urgent', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8385, '2026-10-20', '2026-10-20T10:29:00', '2026-10-20T11:27:00', '2026-10-21T15:32:00', '2026-10-22T08:15:00', '2026-10-25T14:43:00', '2026-10-25T15:17:00', N'UNFPA -Support staff -feb 2026
Old system ref: 8385', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8386, '2026-10-21', '2026-10-21T09:20:00', '2026-10-21T10:50:00', '2026-10-21T15:08:00', '2026-10-21T15:49:00', '2026-10-22T11:46:00', '2026-10-22T12:21:00', N'UNICEF -REN CAR
Old system ref: 8386', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8387, '2026-10-21', '2026-10-21T11:53:00', '2026-10-21T12:55:00', '2026-10-25T10:56:00', '2026-10-25T11:13:00', '2026-10-26T11:13:00', '2026-10-26T11:25:00', N'H&N Program Manger car''s maintance _cost
Old system ref: 8387', N'Urgent', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8388, '2026-10-22', '2026-10-22T13:11:00', '2026-10-22T15:03:00', '2026-10-25T08:33:00', '2026-10-25T08:39:00', '2026-10-26T10:42:00', '2026-10-26T10:55:00', N'Port Sudan Office_Admin cost
Old system ref: 8388', N'Normal', N'Port Sudan Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8389, '2026-10-22', '2026-10-22T12:04:00', '2026-10-22T12:48:00', '2026-10-25T08:36:00', '2026-10-25T08:44:00', '2026-10-25T10:28:00', '2026-10-25T10:43:00', N'NIDO Office lease agreement
Old system ref: 8389', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Project Manager'),
    (8390, '2026-10-25', '2026-10-25T09:02:00', '2026-10-25T10:05:00', '2026-10-25T12:40:00', '2026-10-25T12:46:00', '2026-10-26T08:07:00', '2026-10-26T08:36:00', N'Port sudan oficce rent & kassala car rent
Old system ref: 8390', N'Normal', N'Kassala Field Office', N'WASH-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8391, '2026-10-25', '2026-10-25T11:43:00', '2026-10-25T13:06:00', '2026-10-26T14:02:00', '2026-10-26T14:38:00', '2026-10-27T14:53:00', '2026-10-27T14:56:00', N'IMC-Salary for Feab-2026
Old system ref: 8391', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8392, '2026-10-26', '2026-10-26T11:29:00', '2026-10-26T12:58:00', '2026-10-26T15:31:00', '2026-10-26T15:45:00', '2026-10-28T12:20:00', '2026-10-28T12:36:00', N'Round-Trip Air Ticket Port Sudan ? Cairo ? Port Sudan
Old system ref: 8392', N'Normal', N'Port Sudan Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (8393, '2026-10-26', '2026-10-26T10:53:00', '2026-10-26T12:20:00', '2026-10-27T15:56:00', '2026-10-28T08:12:00', '2026-10-29T08:34:00', '2026-10-29T08:44:00', N'Incentive for 2 Support Staff Khartoum Office
Old system ref: 8393', N'Normal', N'Port Sudan Office', N'EDU-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Project Manager'),
    (8397, '2026-10-26', '2026-10-26T10:09:00', '2026-10-26T10:17:00', '2026-10-27T12:33:00', '2026-10-27T12:42:00', '2026-10-28T12:45:00', '2026-10-28T13:18:00', N'Port sudan guest house rent
Old system ref: 8397', N'Normal', N'Kassala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (8398, '2026-10-27', '2026-10-27T13:28:00', '2026-10-27T15:02:00', '2026-10-28T10:48:00', '2026-10-28T11:05:00', '2026-10-29T11:31:00', '2026-10-29T12:03:00', N'Vehicle rant for project implementation
Old system ref: 8398', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'mona.staff@demo.org', N'Admin Manager'),
    (8411, '2026-10-27', '2026-10-27T09:23:00', '2026-10-27T10:24:00', '2026-10-28T08:25:00', '2026-10-28T08:32:00', '2026-10-28T12:38:00', '2026-10-28T13:08:00', N'Supplies Transportation From Shataya to Kileak and Dagadosa For Nutrition Campaign
Old system ref: 8411', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8412, '2026-10-28', '2026-10-28T11:23:00', '2026-10-28T11:37:00', '2026-11-01T08:47:00', '2026-11-01T09:01:00', '2026-11-02T15:34:00', '2026-11-03T08:01:00', N'Transfer of KITs from one warehouse to another and cleaning office
Old system ref: 8412', N'Normal', N'El Obeid Field Office', N'WASH-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Project Manager'),
    (8413, '2026-10-28', '2026-10-28T12:18:00', '2026-10-28T13:07:00', '2026-11-01T08:56:00', '2026-11-01T09:29:00', '2026-11-02T09:17:00', '2026-11-02T09:43:00', N'Office rent for ElDeain Office
Old system ref: 8413', N'Normal', N'El Obeid Field Office', N'ADM-2026', N'DirectPurchase', N'omar.finance@demo.org', N'Admin Manager'),
    (8414, '2026-10-29', '2026-10-29T11:34:00', '2026-10-29T13:23:00', '2026-11-01T13:55:00', '2026-11-01T13:57:00', '2026-11-02T09:37:00', '2026-11-02T10:14:00', N'Vehicle Rent From Nyala to Alserief and Kalma IDPs Camps For Project Implementation
Old system ref: 8414', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8415, '2026-10-29', '2026-10-29T13:14:00', '2026-10-29T15:04:00', '2026-11-02T13:20:00', '2026-11-02T13:35:00', '2026-11-03T14:35:00', '2026-11-03T14:46:00', N'Vehicle Rent From Nyala to Alserief and Kalma IDPs Camps For Project implementation
Old system ref: 8415', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8416, '2026-11-01', '2026-11-01T09:15:00', '2026-11-01T10:03:00', '2026-11-01T13:00:00', '2026-11-01T13:15:00', '2026-11-02T12:20:00', '2026-11-02T12:37:00', N'Supplies Transportation From Shataya to Abrom , Shaway and Fedi Gerief
Old system ref: 8416', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8417, '2026-11-01', '2026-11-01T13:13:00', '2026-11-01T14:50:00', '2026-11-03T12:12:00', '2026-11-03T12:40:00', '2026-11-03T14:56:00', '2026-11-03T15:30:00', N'Provide Three important Native Goats For 100/HH (Two Female Goats and One Male Goat)
Old system ref: 8417', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8418, '2026-11-02', '2026-11-02T10:09:00', '2026-11-02T11:05:00', '2026-11-03T13:03:00', '2026-11-03T13:07:00', '2026-11-03T15:27:00', '2026-11-04T08:06:00', N'Printing Banner For Legal Literacy Session
Old system ref: 8418', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8419, '2026-11-02', '2026-11-02T11:12:00', '2026-11-02T12:52:00', '2026-11-02T14:47:00', '2026-11-02T14:50:00', '2026-11-04T11:02:00', '2026-11-04T11:21:00', N'Stationaries For Legal Literacy Session
Old system ref: 8419', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8420, '2026-11-02', '2026-11-02T08:55:00', '2026-11-02T10:46:00', '2026-11-04T09:26:00', '2026-11-04T09:46:00', '2026-11-05T08:35:00', '2026-11-05T08:51:00', N'Printing Materials For Legal Literacy Session
Old system ref: 8420', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8421, '2026-11-03', '2026-11-03T08:01:00', '2026-11-03T09:15:00', '2026-11-03T14:59:00', '2026-11-03T15:03:00', '2026-11-04T11:06:00', '2026-11-04T11:27:00', N'Incentive For Facilitators in Legal Literacy Sessions
Old system ref: 8421', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8422, '2026-11-03', '2026-11-03T08:35:00', '2026-11-03T09:57:00', '2026-11-04T08:59:00', '2026-11-04T09:05:00', '2026-11-04T10:42:00', '2026-11-04T11:00:00', N'Incentive For NIDO Staff in Legal literacy Session
Old system ref: 8422', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8423, '2026-11-04', '2026-11-04T10:34:00', '2026-11-04T11:12:00', '2026-11-04T15:02:00', '2026-11-04T15:25:00', '2026-11-05T11:31:00', '2026-11-05T11:58:00', N'Vehicle Rent For Participants Transportation (Legal Literacy Session)
Old system ref: 8423', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8424, '2026-11-04', '2026-11-04T11:02:00', '2026-11-04T11:15:00', '2026-11-04T15:24:00', '2026-11-04T15:57:00', '2026-11-08T13:57:00', '2026-11-08T14:03:00', N'DRR Training Documentation
Old system ref: 8424', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8425, '2026-11-05', '2026-11-05T12:49:00', '2026-11-05T14:38:00', '2026-11-08T09:34:00', '2026-11-08T10:09:00', '2026-11-09T09:17:00', '2026-11-09T09:43:00', N'Printing Banner For DRR Training
Old system ref: 8425', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8426, '2026-11-05', '2026-11-05T12:39:00', '2026-11-05T13:17:00', '2026-11-09T12:12:00', '2026-11-09T12:56:00', '2026-11-10T12:17:00', '2026-11-10T12:53:00', N'Stationaries and Printing Materials For DRR Training
Old system ref: 8426', N'Normal', N'Nyala Field Office', N'WASH-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8427, '2026-11-08', '2026-11-08T08:52:00', '2026-11-08T10:11:00', '2026-11-10T08:13:00', '2026-11-10T08:49:00', '2026-11-10T09:42:00', '2026-11-10T09:47:00', N'Vehicle Rent From Nyala To Shataya Locality For DRR Training
Old system ref: 8427', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8428, '2026-11-08', '2026-11-08T11:28:00', '2026-11-08T12:57:00', '2026-11-10T10:50:00', '2026-11-10T11:00:00', '2026-11-11T13:56:00', '2026-11-11T14:32:00', N'Vehicle Rent From Nyala to Shataya Locality For DRR Training
Old system ref: 8428', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8430, '2026-11-09', '2026-11-09T10:55:00', '2026-11-09T11:12:00', '2026-11-10T09:21:00', '2026-11-10T09:38:00', '2026-11-10T15:41:00', '2026-11-11T08:17:00', N'Incentive For Facilitators (DRR Training)
Old system ref: 8430', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8431, '2026-11-09', '2026-11-09T12:10:00', '2026-11-09T12:47:00', '2026-11-10T11:03:00', '2026-11-10T11:34:00', '2026-11-11T15:13:00', '2026-11-11T15:21:00', N'Incentive For NIDO Staff (DRR Training)
Old system ref: 8431', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8433, '2026-11-09', '2026-11-09T08:01:00', '2026-11-09T08:34:00', '2026-11-10T09:16:00', '2026-11-10T09:55:00', '2026-11-11T13:26:00', '2026-11-11T13:34:00', N'Incentive For Participants in DRR Training
Old system ref: 8433', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager'),
    (8434, '2026-11-10', '2026-11-10T10:18:00', '2026-11-10T11:00:00', '2026-11-12T08:57:00', '2026-11-12T09:41:00', '2026-11-12T10:10:00', '2026-11-12T10:15:00', N'Incentive For Facilitators (agricultural extension Session
Old system ref: 8434', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8435, '2026-11-10', '2026-11-10T08:56:00', '2026-11-10T09:30:00', '2026-11-11T09:14:00', '2026-11-11T09:51:00', '2026-11-12T13:05:00', '2026-11-12T13:42:00', N'Vehicle Rent From Nyala to Shataya For agricultural Extension Session
Old system ref: 8435', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8436, '2026-11-11', '2026-11-11T08:59:00', '2026-11-11T10:12:00', '2026-11-12T10:45:00', '2026-11-12T10:51:00', '2026-11-16T09:39:00', '2026-11-16T09:50:00', N'Printing Banner For agricultural Extension Session
Old system ref: 8436', N'Normal', N'Nyala Field Office', N'EDU-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8437, '2026-11-11', '2026-11-11T10:02:00', '2026-11-11T11:07:00', '2026-11-11T12:52:00', '2026-11-11T13:06:00', '2026-11-15T11:08:00', '2026-11-15T11:13:00', N'Soap -inkind For Participants (agricutural Extension Session)
Old system ref: 8437', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8438, '2026-11-12', '2026-11-12T10:43:00', '2026-11-12T11:28:00', '2026-11-15T09:46:00', '2026-11-15T10:34:00', '2026-11-16T13:51:00', '2026-11-16T13:55:00', N'Vehicle Rent From Nyala to Shataya For M&E Visit
Old system ref: 8438', N'Normal', N'Nyala Field Office', N'ADM-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8439, '2026-11-12', '2026-11-12T12:17:00', '2026-11-12T13:15:00', '2026-11-15T11:51:00', '2026-11-15T12:11:00', '2026-11-17T08:46:00', '2026-11-17T09:25:00', N'Vehicle Rent For FSL activities implementation
Old system ref: 8439', N'Normal', N'Nyala Field Office', N'WASH-2026', N'DirectPurchase', N'ahmed.staff@demo.org', N'Project Manager'),
    (8440, '2026-11-15', '2026-11-15T08:08:00', '2026-11-15T09:56:00', '2026-11-16T15:14:00', '2026-11-16T15:17:00', '2026-11-17T11:02:00', '2026-11-17T11:15:00', N'Communication Cost (Starlink Charge )
Old system ref: 8440', N'Normal', N'Nyala Field Office', N'ADM-2026', N'PO', N'ahmed.staff@demo.org', N'Admin Manager'),
    (8442, '2026-11-15', '2026-11-15T11:33:00', '2026-11-15T11:39:00', '2026-11-16T14:05:00', '2026-11-16T14:44:00', '2026-11-18T12:28:00', '2026-11-18T13:07:00', N'Salary Advance for the March-Hassan Beshara
Old system ref: 8442', N'Normal', N'Nyala Field Office', N'EDU-2026', N'PO', N'ahmed.staff@demo.org', N'Project Manager');
INSERT INTO #item VALUES
    (2102, 1, N'A6', N'Deploy Mobile Teams to Provide and integrated Nutrition and Health interventions', NULL, 1, 94.01),
    (2109, 1, N'A6', N'Print out letters', N'lot', 1, 12.88),
    (2109, 2, N'A6', N'32GB Flash', NULL, 2, 1.18),
    (2109, 3, N'A6', N'Photo copying document', N'lot', 1, 4.75),
    (2110, 1, N'A6', N'Print out letter', NULL, 1, 11.47),
    (2111, 1, N'A6', N'Stationary for office', NULL, 1, 16.45),
    (2114, 1, N'A4', N'ED-CMR ROVING tem Shaira Eldihin Alfardos staff Incentives for June 2025', NULL, 1, 92.98),
    (2115, 1, N'W5', N'ED- Staff incentives for Mobile clinic Eldeain, Khazan Alfarduse, Assalaya month of june 2025', NULL, 1, 290.03),
    (2117, 1, N'A6', N'Printing Banner for Activity Implemination', NULL, 1, 7.52),
    (2118, 1, N'W2', N'Cash For Personal Heigyn Items Beneficiaries', NULL, 1, 127.72),
    (2119, 1, N'W2', N'Cash For Personal Heigyn items Beneficiaries', NULL, 1, 127.72),
    (2121, 1, N'W2', N'Cash For Personal Heigyn items Beneficiaries', NULL, 1, 124.21),
    (2127, 1, N'A6', N'Stationaries For Training Of Data Collection', NULL, 1, 114.95),
    (2131, 1, N'A6', N'Printing CMAM Cards', NULL, 1, 21.15),
    (2134, 1, N'A3', N'Car rental for mobile clinic Nitga Locality', NULL, 1, 29.15),
    (2135, 1, N'W3', N'Supply Transportation From Dirbat to Taiba , Jawa , Komi , Dara and Sorc', NULL, 1, 66.66),
    (2136, 1, N'W1', N'AlManar comp building Materials', NULL, 1, 467.49),
    (2137, 1, N'A3', N'Supply Transportation From Buram to Alnadief , Kondi , Tagreeba , Kewara , Amango and Henaga', NULL, 1, 67.53),
    (2138, 1, N'W1', N'Building Toilet with local materials the comp', NULL, 1, 94.73),
    (2139, 1, N'W3', N'Supply Transportation From Supply Transportation From Nitaga , Negaa , Bangadeed , Taisha , Kerakeer and Umalkhairat', NULL, 1, 66.66),
    (2140, 1, N'A3', N'Supply Transportation From Supply Transportation From Nyala To Buram', NULL, 1, 39.39),
    (2141, 1, N'A3', N'Supply Transportation From Supply Transportation FromDirbat To Soni', NULL, 1, 5.15),
    (2144, 1, N'A3', N'Vehicle Rental For NIDO Office', NULL, 1, 49.23),
    (2145, 1, N'W3', N'Office rent from february and march 2025', NULL, 1, 4.49),
    (2146, 1, N'W3', N'Transportation cost for referral cases 12 persoun', NULL, 1, 19.34),
    (2147, 1, N'W3', N'Fuel For car 2 month february and march 2025', NULL, 1, 4.49),
    (2154, 1, N'W4', N'Implementation of MDSR', NULL, 1, 63.13),
    (2156, 1, N'A5', N'Cost Of Audit', NULL, 1, 182.20),
    (2157, 1, N'A4', N'Staff Life Cost for The Month of July', NULL, 1, 56.30),
    (2158, 1, N'W4', N'COST ALLOCATIONS', NULL, 1, 27.36),
    (2159, 1, N'A4', N'7.July UNHCR STAFF incentivces and salaries June-2025', NULL, 1, 230.02),
    (2160, 1, N'W5', N'SHF Staff Salaries The Month Of July - 2025', NULL, 1, 575.48),
    (2162, 1, N'A4', N'ED UNICEF Nutrition Staff Salaries Payroll', NULL, 1, 582.42),
    (2163, 1, N'W5', N'7.July UNHCR STAFF incentivces and salaries June-2025', NULL, 1, 251.12),
    (2164, 1, N'W5', N'UNFPA Support staff Salaries -June-2025', NULL, 1, 432.70),
    (2201, 1, N'W4', N'For office', NULL, 1, 6.25),
    (2219, 1, N'W2', N'Trainig', NULL, 1, 1.00),
    (2221, 1, N'A6', N'Stationaries', NULL, 1, 1.65),
    (2246, 1, N'A6', N'Stationaries for ED Office', NULL, 1, 4.70),
    (3248, 1, N'W4', N'Ink for printer', NULL, 1, 1.00),
    (3249, 1, N'A4', N'Supervision Cost', NULL, 1, 153.44),
    (3250, 1, N'W3', N'Car rent', NULL, 1, 34.99),
    (3251, 1, N'A4', N'UNFPA Support staff Salaries -June-2025', NULL, 1, 396.35),
    (3252, 1, N'W5', N'UNFPA Support staff Salaries - Oct -2025', NULL, 1, 233.01),
    (3254, 1, N'W5', N'10.OCt UNHCR Techical Staff STAFF -2025', NULL, 1, 84.01),
    (3255, 1, N'W5', N'10.OCT UNHCR Nyala Refera STAFF 2025', NULL, 1, 18.81),
    (3256, 1, N'W4', N'Tes', N'lot', 1, 1.00),
    (3257, 1, N'W5', N'UNHCR Salary for BELIL staff for Oct-2025', NULL, 1, 61.44),
    (3315, 1, N'A6', N'Request to Purchase Stationery for Kassala Office', NULL, 1, 35.15),
    (3316, 1, N'A3', N'Fuel for Vehicle- Kassala office', NULL, 1, 4.62),
    (3324, 1, N'W2', N'Abu Dangal School meals contribution', NULL, 1, 46.21),
    (3330, 1, N'A3', N'NIDO Office rent ( Kassala , Karrari and Port sudan )', NULL, 1, 124.88),
    (3331, 1, N'W3', N'Kassala Vehicle rent and Fuel for car', NULL, 1, 24.65),
    (3332, 1, N'W3', N'Car rent', NULL, 1, 20.10),
    (3350, 1, N'A2', N'Provision of 10 Mbps Dedicated Internet Service', NULL, 1, 389.69),
    (3351, 1, N'A2', N'Communication Devices', NULL, 1, 987.50),
    (3380, 1, N'W3', N'Vehicle Rental For Program activities', NULL, 10, 2.64),
    (3380, 2, N'W3', N'Vehicle Rental For Program activities', NULL, 1, 26.80),
    (3399, 1, N'W3', N'Supplies Transportation', N'lot', 1, 17.16),
    (3399, 2, N'W3', N'Supplies Transportation', NULL, 1, 17.42),
    (3861, 1, N'W3', N'Prado Refrigerator (Car Fridge/Cooler)', NULL, 1, 4.67),
    (3861, 2, N'W4', N'Installation of grilles, refrigerant gas refill, and oil servicing', NULL, 1, 20.84),
    (3862, 1, N'A3', N'Supplies Transportation From Nyala to Kabum', N'lot', 1, 61.17),
    (3863, 1, N'W3', N'Supplies Transportation From Nyala to Shataya', N'lot', 1, 60.38),
    (3864, 1, N'A3', N'Office Rent - November 2025', NULL, 1, 22.51),
    (3865, 1, N'W3', N'Fuel For Generator and Vehicle', N'lot', 1, 4.67),
    (3866, 1, N'A3', N'Rent car supervition', NULL, 1, 1.00),
    (3867, 1, N'A3', N'Car 37264 /85 LT of Fuel PMs', NULL, 1, 3.38),
    (3867, 2, N'A3', N'Car 14280 /85 LT of Diesel PMs', NULL, 1, 2.81),
    (3867, 3, N'A3', N'Car 14280 /85 LT of Diesel PMs', NULL, 1, 2.81),
    (3881, 1, N'W4', N'200GB backup spaces outside server', NULL, 1, 55.40),
    (3882, 1, N'A4', N'Refreshment', NULL, 15, 3.79),
    (3882, 2, N'A4', N'Participants for incentive', NULL, 15, 2.84),
    (3882, 3, N'A5', N'Facilitators fees', NULL, 4, 20.99),
    (3882, 4, N'A3', N'Vehicle rent', NULL, 4, 6.08),
    (3882, 5, N'A5', N'Documentation fees', NULL, 1, 26.24),
    (3882, 6, N'A4', N'Supportng staff', N'lot', 1, 1.89),
    (3882, 7, N'A6', N'Banner cost', NULL, 1, 5.08),
    (3882, 8, N'A5', N'Coordinator fees', NULL, 5, 2.62),
    (3883, 1, N'A5', N'Facilitation fees', NULL, 2, 36.44),
    (3883, 2, N'A4', N'DSA for coordinator', NULL, 2, 7.89),
    (3883, 3, N'A4', N'Support staff incentive', NULL, 2, 10.52),
    (3883, 4, N'A4', N'Refreshment cost', NULL, 5, 10.89),
    (3883, 5, N'A6', N'Banner cost', NULL, 6, 4.70),
    (3884, 1, N'W5', N'Incentive for GBV CM', NULL, 2, 5.17),
    (3884, 2, N'W5', N'Inventive for social worker', NULL, 2, 5.17),
    (3884, 3, N'W5', N'Incentive gor MW', NULL, 2, 3.45),
    (3884, 4, N'W4', N'Coordination cost', NULL, 2, 1.50),
    (3884, 5, N'W4', N'Referral cost for survivors', NULL, 2, 28.50),
    (3884, 6, N'W4', N'Land tranport', NULL, 2, 15.00),
    (3885, 1, N'W4', N'Coffe matriles', NULL, 3, 93.76),
    (3885, 2, N'W4', N'Volly ball playground', NULL, 3, 18.75),
    (3885, 3, N'W4', N'Hinaa matrialies', NULL, 3, 37.50),
    (3885, 4, N'W4', N'Kroushe matrialies', NULL, 3, 37.50),
    (3885, 5, N'W5', N'Salarlt for social worker', NULL, 3, 25.84),
    (3885, 6, N'W1', N'Consumable materials (water etc)', NULL, 3, 123.57),
    (3885, 7, N'W1', N'Makup materials', NULL, 3, 123.57),
    (3885, 8, N'W4', N'Drama band support', NULL, 3, 18.75),
    (3885, 9, N'W4', N'Galarey and open day', NULL, 1, 187.52),
    (3886, 1, N'W2', N'Sugar', N'lot', 1, 1.00),
    (3886, 2, N'W2', N'Tea', NULL, 1, 1.00),
    (3886, 3, N'W2', N'Green Tea', NULL, 1, 1.00),
    (3886, 4, N'W4', N'Meats', NULL, 15, 1.56),
    (3886, 5, N'W2', N'Milk', NULL, 1, 1.00),
    (3886, 6, N'W4', N'Spices', NULL, 1, 1.04),
    (3886, 7, N'W4', N'Lentils', N'lot', 1, 1.00),
    (3887, 1, N'A2', N'Communication for internet', NULL, 2, 5.06),
    (3888, 1, N'W5', N'Incentive for social workers', NULL, 3, 5.17),
    (3888, 2, N'W4', N'Referral cost for GBV cases', NULL, 3, 67.51),
    (3888, 3, N'W4', N'Awareness sessions on GBV Lum Sum (refreshment, banner, etc)', NULL, 3, 13.50),
    (3888, 4, N'W3', N'Vehicle rent', NULL, 3, 3.60),
    (3888, 5, N'W4', N'Coordination cost', NULL, 3, 3.38),
    (3888, 6, N'W5', N'Midwife', NULL, 3, 5.17),
    (3892, 1, N'A4', N'Facilitators', NULL, 2, 2.63),
    (3892, 2, N'A3', N'Resident participant Transportation', NULL, 10, 0.81),
    (3892, 3, N'A4', N'Non resident participant DSA', NULL, 3, 10.52),
    (3892, 4, N'A3', N'Transportation', NULL, 1, 9.72),
    (3892, 5, N'A4', N'Coordinator', NULL, 2, 2.63),
    (3892, 6, N'A4', N'Refreshments', NULL, 1, 13.15),
    (3892, 7, N'A6', N'Stationaries&other office supply', NULL, 1, 40.05),
    (3892, 8, N'A3', N'Vechile rent cost for training implementation', NULL, 1, 2.03),
    (3892, 9, N'A2', N'Communication\ internet connectivity', NULL, 1, 19.44),
    (3892, 10, N'A4', N'Incentive for Community leaders', NULL, 2, 1.18),
    (3895, 1, N'W4', N'Social warkers', NULL, 3, 30.00),
    (3895, 2, N'W2', N'GBV case Manger', NULL, 3, 18.39),
    (3895, 3, N'W4', N'Admain', NULL, 3, 7.50),
    (3895, 4, N'W5', N'Gurd+ cleaner', NULL, 2, 5.17),
    (3895, 5, N'W5', N'Midwife', NULL, 2, 15.51),
    (3895, 6, N'W5', N'WGSS coordinator', NULL, 1, 12.41),
    (3895, 7, N'W4', N'Running cost per month', NULL, 1, 168.77),
    (3895, 8, N'W4', N'Community animator', NULL, 2, 22.50),
    (3902, 1, N'W5', N'Salary advance', NULL, 1, 21.54),
    (3903, 1, N'W3', N'Fuel for car ElDeain Office', NULL, 6, 1.47),
    (3905, 1, N'A6', N'Peint letters', N'lot', 1, 5.64),
    (3905, 2, N'A6', N'Photography of letters', N'lot', 1, 3.29),
    (3905, 3, N'A6', N'Pen', NULL, 1, 1.00),
    (3905, 4, N'A6', N'Scanner file', N'lot', 1, 11.40),
    (3906, 1, N'W3', N'Vehicle rent with Megaphone for activity', NULL, 2, 8.89),
    (3910, 1, N'W1', N'Community MSGs IYCF Sesstion IEC Printing Materials', NULL, 50, 17.85),
    (3911, 1, N'W2', N'MSGs IYCF (in-kind for volunteers sugar 10KG and soap)', NULL, 20, 1.60),
    (3911, 2, N'W2', N'MSGs IYCF (in-kind for volunteers soap)', NULL, 20, 3.19),
    (3912, 1, N'W5', N'Community MSGs IYCF Sesstion (Incentive fot SMOH Staff)', NULL, 2, 4.79),
    (3913, 1, N'W5', N'Community MSGs IYCF Sesstion (Incentive fot NIDO Staff)', NULL, 2, 3.11),
    (3914, 1, N'W4', N'Community mobilization EPI Print IEC Matirials', NULL, 50, 2.60),
    (3915, 1, N'W4', N'Community mobilization EPI- Printing Banner', NULL, 1, 5.21),
    (3916, 1, N'W4', N'Community mobilization EPI- Inkind for volunteers (Soap&Sugar)', NULL, 20, 2.60),
    (3916, 2, N'W4', N'Community mobilization EPI- Inkind for volunteers (Soap&Sugar)', NULL, 20, 5.21),
    (3917, 1, N'W3', N'Community mobilization EPI- Vehicl ren to Alsref Camp with Magaphone', NULL, 2, 8.89),
    (3918, 1, N'A3', N'Community IYCF Session-( Vehicl ren with Magaphone for Campain)', NULL, 2, 9.00),
    (3920, 1, N'W4', N'Melancholiness', NULL, 2, 26.04),
    (3920, 2, N'W4', N'Oil', NULL, 5, 4.17),
    (3920, 3, N'W4', N'Sertia perfumes', NULL, 5, 1.04),
    (3920, 4, N'W4', N'Vaseline', NULL, 5, 2.60),
    (3920, 5, N'W2', N'Ten kilos of sugar', NULL, 1, 1.28),
    (3920, 6, N'W4', N'Flour packet', NULL, 1, 2.08),
    (3920, 7, N'W4', N'Packet of salt', NULL, 1, 1.56),
    (3920, 8, N'W4', N'Garken wadak', NULL, 1, 15.63),
    (3922, 1, N'W3', N'Vehicle rent from ElDeain to sharia for monitoring', NULL, 2, 18.45),
    (3924, 1, N'A3', N'Vehicle Rent With Megaphone For MUAC Screening', NULL, 1, 9.00),
    (3926, 1, N'E1', N'Hac rejestration nido office kassala', NULL, 1, 7.63),
    (3933, 1, N'W4', N'Banner for MUAC Screening Campagin', NULL, 1, 10.42),
    (3934, 1, N'W4', N'Facilitater for MUAC Screening Campagin', NULL, 1, 20.84),
    (3938, 1, N'W1', N'Stationaries and Printing Materials For MUAC', NULL, 1, 1372.95),
    (3940, 1, N'E2', N'Provide water for abuagoura center', NULL, 3, 7.76),
    (3941, 1, N'W4', N'Incitive Teamleader for MUAC Screening Campagin', NULL, 2, 2.08),
    (3942, 1, N'E2', N'Incentive for nurse', NULL, 1, 27.17),
    (3946, 1, N'A4', N'Support STAFF', NULL, 2, 1.10),
    (3946, 2, N'A3', N'Hall rent', NULL, 2, 2.25),
    (3946, 3, N'A6', N'Stationary cost', NULL, 1, 4.70),
    (3946, 4, N'A4', N'DSA for coordinator', NULL, 2, 1.64),
    (3946, 5, N'A6', N'Banner cost', NULL, 1, 4.70),
    (3946, 6, N'A6', N'Refrshment cost', NULL, 1, 24.01),
    (3948, 1, N'A6', N'Emergency Cash assistent for wmen at risk', N'lot', 1, 1316.19),
    (3948, 2, N'A5', N'Exchang Rate 10%', NULL, 1, 340.11),
    (3951, 1, N'W4', N'Cash advance for treatment of refugees in NTH', NULL, 1, 30.94),
    (3956, 1, N'E1', N'MOH faciltator', NULL, 2, 4.45),
    (3956, 2, N'E1', N'Announcer', NULL, 1, 5.56),
    (3957, 1, N'E2', N'SMoH Staff incentives alfrodous', NULL, 1, 28.46),
    (3957, 2, N'E2', N'SMoH- Staff incentives Abumatarig', NULL, 1, 28.46),
    (3957, 3, N'E2', N'SMoH Staff incentives Abukarinka camp', NULL, 1, 120.32),
    (3957, 4, N'E2', N'SMoH Staff incentives Alnamir', NULL, 1, 148.79),
    (3957, 5, N'E2', N'SMoH Staff incentives Kario Camp', NULL, 1, 28.46),
    (3957, 6, N'E2', N'SMoH Staff incentives Abujabra', NULL, 1, 266.52),
    (3958, 1, N'E2', N'Photogragper Facilitator', NULL, 1, 7.76),
    (3959, 1, N'E2', N'Incentive for Drama Show in Aboagura SSR center', NULL, 4, 6.47),
    (3960, 1, N'E2', N'DSA for NIDO staff for event in Aboagura SSR center', NULL, 2, 0.91),
    (3961, 1, N'E2', N'Suport staff-UNHCR', NULL, 1, 110.51),
    (3961, 2, N'E2', N'Techical Staff', NULL, 1, 90.84),
    (3961, 3, N'E2', N'Nyala Refera staff-UNHCR', NULL, 1, 20.34),
    (3961, 4, N'E2', N'AbuAgoura staff-UNHCR', NULL, 1, 64.07),
    (3961, 5, N'E2', N'Belil staff-UNHCR', NULL, 1, 66.44),
    (3963, 1, N'E1', N'A4 Paper', NULL, 2, 14.05),
    (3963, 2, N'E1', N'Catridge', NULL, 6, 2.34),
    (3963, 3, N'E1', N'Pen', NULL, 4, 1.17),
    (3964, 1, N'W2', N'Sugar 10 kg', NULL, 15, 1.60),
    (3964, 2, N'W2', N'Tea', NULL, 5, 2.24),
    (3964, 3, N'W2', N'Coffee', N'lot', 1, 8.94),
    (3964, 4, N'W2', N'Milk', NULL, 20, 0.64),
    (3964, 5, N'W4', N'Bicuat', NULL, 4, 2.86),
    (3965, 1, N'A3', N'Vehicle Rent For Project Implementation', NULL, 18, 1.69);
INSERT INTO #item VALUES
    (3966, 1, N'W3', N'Port office rent', NULL, 1, 27.77),
    (3966, 2, N'W3', N'Jamal house rent', NULL, 1, 22.22),
    (3966, 3, N'W3', N'Port sudan guest house rent', NULL, 1, 22.22),
    (3966, 4, N'W3', N'Kassala office rent', NULL, 1, 7.78),
    (3966, 5, N'W3', N'Kassala car rent', NULL, 1, 16.66),
    (3966, 6, N'W3', N'Kassala fuel for car', NULL, 1, 3.78),
    (3968, 1, N'E1', N'Vest + print logo full color 2', NULL, 10, 2.58),
    (3968, 2, N'E1', N'Print head paper 1', N'lot', 1, 4.68),
    (3968, 3, N'E1', N'Print jacket folder', N'lot', 1, 8.19),
    (3969, 1, N'E2', N'Incentive for MOH facilitator in hemorrhagic fevers training', NULL, 2, 6.21),
    (3971, 1, N'E2', N'Incentive for participants for hemorrhagic fevers training', NULL, 15, 3.88),
    (3972, 1, N'W2', N'Support Y-Peer groups to conduct outrech GBV service', NULL, 6, 8.05),
    (3974, 1, N'W2', N'Support Y-peer group to conduct outrech GBVservice', NULL, 3, 16.09),
    (3975, 1, N'E2', N'Incentive for nurse in ORP belil SSR _ November', NULL, 1, 27.17),
    (3976, 1, N'E2', N'Incentive for nurse in ORP belilSSR _ December', NULL, 1, 27.17),
    (3978, 1, N'A2', N'Activate wi-fi for three month (october ,Nevebmer and december)', NULL, 3, 45.57),
    (3979, 1, N'W4', N'Almaki pharmacy payments including drugs _ November', NULL, 1, 195.72),
    (3980, 1, N'W4', N'NTH payments for refugees treatment _ November', NULL, 1, 57.62),
    (3982, 1, N'W2', N'CVA for GBV Casse Management', NULL, 56, 3.83),
    (3982, 2, N'W2', N'CVA for GBV Casse Management', NULL, 11, 3.67),
    (3982, 3, N'W2', N'CVA for GBV Casse Management', NULL, 11, 3.51),
    (3982, 4, N'W2', N'CVA for GBV Casse Management', NULL, 1, 3.81),
    (3982, 5, N'W2', N'CVA for GBV Casse Management', NULL, 1, 1.00),
    (3982, 6, N'W4', N'Excange Rate', NULL, 1, 48.53),
    (3983, 1, N'W2', N'Provion of PSEA awarness session to the community in otash ,kalma', NULL, 2, 9.58),
    (3984, 1, N'W2', N'Provision of PSEA awaness session to the community in otash,kalma', NULL, 4, 7.66),
    (3991, 1, N'E1', N'Stationary $ drinking water for office', NULL, 1, 28.47),
    (3991, 2, N'E2', N'Drinking water for office', NULL, 1, 1.00),
    (3998, 1, N'W2', N'Sugar 50 kg', NULL, 1, 7.34),
    (3998, 2, N'W4', N'Oil', NULL, 1, 4.17),
    (3998, 3, N'W2', N'Tea', N'lot', 1, 1.28),
    (3998, 4, N'W2', N'Coffee', N'lot', 1, 1.60),
    (3999, 1, N'A3', N'Diesel For office genarotor', N'lot', 1, 8.10),
    (4001, 1, N'A5', N'Payment for international consultan for SMART survey in Shataya SD', NULL, 1, 2385.95),
    (4003, 1, N'E1', N'Notification cost', NULL, 79, 0.56),
    (4004, 1, N'E1', N'Review cost', NULL, 8, 3.37),
    (4005, 1, N'E1', N'Coordination cost', NULL, 2, 2.25),
    (4006, 1, N'E2', N'DSA for MDSR registerar', NULL, 1, 4.18),
    (4008, 1, N'E2', N'Incentive for supportstaff', NULL, 1, 1.00),
    (4009, 1, N'E2', N'DSA for paricipant for MDSR meeting', NULL, 10, 0.78),
    (4011, 1, N'E2', N'Coordinator of MDSR meeting', NULL, 2, 0.52),
    (4012, 1, N'W2', N'CVA FOR RH', NULL, 2, 6.13),
    (4013, 1, N'A6', N'Treat ment for CVA -SRH', NULL, 1, 165.46),
    (4013, 2, N'A5', N'Exchange rate 10%', NULL, 1, 42.76),
    (4014, 1, N'W4', N'Almaki payments for refugees treatment { Drugs} _ December', NULL, 1, 131.11),
    (4015, 1, N'W4', N'Almaki payments for refugees treatment { Drugs} _ December', N'lot', 1, 131.11),
    (4016, 1, N'W3', N'Car rent from ElDeain To ElManar for distribution KITs', NULL, 1, 5.55),
    (4016, 2, N'W3', N'Car rent from ElDeain to sabrin for distribution KITs', NULL, 1, 5.55),
    (4016, 3, N'W2', N'Perdim for staff of distribution KITs', NULL, 10, 1.28),
    (4017, 1, N'E2', N'Monthely incentive for midewife-roving team', NULL, 40, 5.23),
    (4019, 1, N'W4', N'Almaki payments for refugees treatments_ December', NULL, 1, 131.11),
    (4020, 1, N'W4', N'Soda', NULL, 15, 26.04),
    (4020, 2, N'W4', N'Jarkana wadak', NULL, 15, 15.63),
    (4020, 3, N'W4', N'Oil jar', NULL, 30, 4.17),
    (4020, 4, N'W4', N'Vaseline bucket', NULL, 30, 2.60),
    (4020, 5, N'W2', N'Sugar', NULL, 7, 7.38),
    (4020, 6, N'W4', N'Precise', NULL, 15, 2.86),
    (4020, 7, N'W4', N'Salt', NULL, 15, 2.08),
    (4020, 8, N'W4', N'Baku the fuse of sirte', NULL, 30, 2.08),
    (4020, 9, N'W4', N'Coal', NULL, 15, 1.56),
    (4020, 10, N'W1', N'Iron mold', NULL, 15, 68.65),
    (4020, 11, N'W3', N'Transportation matrrials', NULL, 1, 6.67),
    (4021, 1, N'W4', N'NTH Payments refugees treatments - december', NULL, 1, 45.92),
    (4022, 1, N'E2', N'Incentive for coordination roving team', NULL, 1, 2.61),
    (4023, 1, N'E2', N'Roving team -incentive for local focal point for roving team', NULL, 4, 2.61),
    (4024, 1, N'E2', N'Roving team -incentive for state coordinator', NULL, 2, 6.27),
    (4026, 1, N'W2', N'Conduct training session for humaitarian partner workin group RH\GBV', NULL, 2, 3.83),
    (4027, 1, N'W2', N'Conduct training session for humaitarian partner working group - PSEA', NULL, 10, 2.30),
    (4028, 1, N'W2', N'Conduct training session for humantarian partner working group', NULL, 5, 9.20),
    (4029, 1, N'W2', N'Conduct vocational and skill bilding training', NULL, 4, 12.87),
    (4031, 1, N'W2', N'Incentive for paricipant of soap making training', NULL, 30, 4.83),
    (4032, 1, N'E2', N'Incentive for coordination', NULL, 2, 4.94),
    (4033, 1, N'E2', N'Incentive for coordination', NULL, 3, 12.81),
    (4034, 1, N'E2', N'Incentive for coordintion', NULL, 2, 10.98),
    (4035, 1, N'W4', N'Cash voucher for 32 women -Alwehda hospital(CVA-RH)', NULL, 1, 166.69),
    (4036, 1, N'E1', N'SD Head of office- Nyala, South Darfur', NULL, 1, 84.13),
    (4036, 2, N'E2', N'Protection coordinator- Nyala, South Darfur', NULL, 1, 52.17),
    (4036, 3, N'E2', N'Community mobilzers/trainer-Nyala Yanoub', NULL, 1, 26.09),
    (4036, 4, N'E2', N'CommunitySocial workers ( case Worker) -Nyala', NULL, 2, 26.09),
    (4036, 5, N'E2', N'Project Program Focal Point-Nyala Yanoub', NULL, 1, 49.56),
    (4036, 6, N'E1', N'Agriculture Extension officer (Engneer )-Nyala Yanoub', NULL, 1, 89.74),
    (4036, 7, N'E1', N'FSL assistant-Nyala Yanoub', NULL, 1, 112.17),
    (4036, 8, N'E2', N'GBV/CP Protection Assistant-Nyala Yanoub', NULL, 1, 41.74),
    (4036, 9, N'E1', N'Finance officer-Nyala', NULL, 1, 56.09),
    (4036, 10, N'E2', N'Office cleaner-Nyala', NULL, 1, 7.83),
    (4036, 11, N'E2', N'Office Guard- Nyala', NULL, 3, 15.65),
    (4037, 1, N'W4', N'Cotton', NULL, 40, 1.30),
    (4037, 2, N'W4', N'Examination Gloves', NULL, 40, 0.78),
    (4037, 3, N'W4', N'Suture', NULL, 40, 3.13),
    (4037, 4, N'W4', N'Ioden', NULL, 40, 0.78),
    (4037, 5, N'W4', N'Ledocaine', N'lot', 1, 10.42),
    (4037, 6, N'W4', N'Face Mask', NULL, 40, 1.15),
    (4037, 7, N'W4', N'Sterilize Guez', NULL, 40, 1.82),
    (4037, 8, N'W2', N'Liquid Soap', N'lot', 1, 25.54),
    (4037, 9, N'W4', N'Bag', NULL, 40, 4.17),
    (4037, 10, N'W4', N'Surgical insterment', NULL, 40, 1.04),
    (4037, 11, N'W4', N'Sprit', NULL, 40, 1.04),
    (4037, 12, N'W4', N'Surgical Gloves', NULL, 40, 2.34),
    (4037, 13, N'W4', N'Umbelical Clamp', N'lot', 1, 8.33),
    (4037, 14, N'W2', N'Hand Sanitizer', NULL, 40, 0.70),
    (4037, 15, N'W2', N'Soap', N'lot', 1, 19.16),
    (4037, 16, N'W4', N'Plaster', NULL, 40, 0.65),
    (4038, 1, N'W4', N'Malaria Test', NULL, 60, 4.69),
    (4038, 2, N'W4', N'Urine Strips', NULL, 60, 4.43),
    (4038, 3, N'W4', N'Urine Container', N'lot', 1, 52.09),
    (4038, 4, N'W4', N'Suture', NULL, 65, 3.65),
    (4038, 5, N'W4', N'Ledocaine', NULL, 50, 0.52),
    (4038, 6, N'W4', N'Ioden', NULL, 30, 1.30),
    (4038, 7, N'W4', N'Strilize Guez', NULL, 20, 2.08),
    (4038, 8, N'W4', N'Non Strilize Guez', NULL, 20, 2.34),
    (4038, 9, N'W4', N'Face Mask', NULL, 20, 1.30),
    (4038, 10, N'W4', N'Cotton', NULL, 40, 1.56),
    (4038, 11, N'W4', N'Surgical Gloves', NULL, 20, 2.34),
    (4038, 12, N'W4', N'Examination Cloves', NULL, 20, 1.56),
    (4038, 13, N'W4', N'Hemometor', NULL, 2, 20.84),
    (4038, 14, N'W2', N'Hand Sanitizer', NULL, 10, 0.96),
    (4038, 15, N'W4', N'Normal Saline', NULL, 15, 10.42),
    (4038, 16, N'W4', N'Sprit', NULL, 20, 1.30),
    (4039, 1, N'W2', N'Breakfast', NULL, 25, 1.60),
    (4039, 2, N'W2', N'Sugar 10 kg', NULL, 4, 1.60),
    (4039, 3, N'W2', N'Tea', NULL, 2, 2.24),
    (4039, 4, N'W2', N'Date', NULL, 4, 2.55),
    (4039, 5, N'W2', N'Sweet', NULL, 3, 3.51),
    (4039, 6, N'W2', N'Coffee', N'lot', 1, 2.39),
    (4039, 7, N'W2', N'Milk', NULL, 4, 0.80),
    (4039, 8, N'W2', N'Biscuat', NULL, 4, 1.60),
    (4039, 9, N'W2', N'Water and Fruit', N'lot', 1, 17.89),
    (4040, 1, N'E1', N'MDSR Format Printing', N'lot', 1, 67.43),
    (4041, 1, N'E1', N'Soda', NULL, 3, 49.17),
    (4041, 2, N'E1', N'Oil', NULL, 6, 4.68),
    (4041, 3, N'E1', N'Perfumed', NULL, 5, 4.92),
    (4041, 4, N'E1', N'Flour', NULL, 6, 4.45),
    (4041, 5, N'E1', N'Metalik Bucket', NULL, 8, 0.79),
    (4041, 6, N'E1', N'Wood For Mixing', N'lot', 1, 2.81),
    (4042, 1, N'E1', N'Printing banner', NULL, 2, 5.90),
    (4043, 1, N'W2', N'Meals', NULL, 152, 0.96),
    (4043, 2, N'W2', N'Sugar', NULL, 6, 1.60),
    (4043, 3, N'W2', N'Tea', N'lot', 1, 1.92),
    (4043, 4, N'W2', N'Milk', NULL, 8, 0.64),
    (4043, 5, N'W2', N'Biscuat', NULL, 6, 1.60),
    (4043, 6, N'W2', N'Date', NULL, 6, 2.49),
    (4043, 7, N'W2', N'Sweet', N'lot', 1, 6.39),
    (4044, 1, N'A3', N'Vehicle Rent For IGA Training implementation', NULL, 10, 3.38),
    (4045, 1, N'A3', N'Vehicle Rent For IGA Materials Transportation', NULL, 2, 11.48),
    (4046, 1, N'W2', N'Cost For Documentation in IGA Training', NULL, 1, 16.09),
    (4047, 1, N'E1', N'Soda', NULL, 30, 49.17),
    (4047, 2, N'E1', N'Oil', NULL, 90, 4.68),
    (4047, 3, N'E1', N'Perfumed', NULL, 90, 4.92),
    (4047, 4, N'E1', N'Flour', NULL, 60, 4.45),
    (4047, 5, N'E1', N'Metalic bucket', NULL, 30, 0.78),
    (4047, 6, N'E1', N'Wood For Mixing', N'lot', 1, 14.05),
    (4048, 1, N'W2', N'Date', NULL, 2, 2.24),
    (4048, 2, N'W2', N'Sweet', NULL, 1, 3.83),
    (4048, 3, N'W2', N'Sugar', NULL, 2, 1.60),
    (4048, 4, N'W2', N'Tea', N'lot', 1, 1.00),
    (4048, 5, N'W2', N'Milk', NULL, 2, 0.80),
    (4048, 6, N'W2', N'Biscuat', NULL, 2, 1.60),
    (4048, 7, N'W2', N'Coffee', N'lot', 1, 1.00),
    (4048, 8, N'W4', N'Fruit', NULL, 1, 1.56),
    (4049, 1, N'A3', N'Transportation For Participants', NULL, 2, 4.86),
    (4050, 1, N'A3', N'Vehicle Rent For PSEA Training', NULL, 1, 2.03),
    (4051, 1, N'A3', N'Star-link Rental', NULL, 1, 2.16),
    (4052, 1, N'E1', N'Note book', N'lot', 1, 4.21),
    (4052, 2, N'E1', N'Clear bag', N'lot', 1, 4.21),
    (4052, 3, N'E1', N'Pen', NULL, 2, 1.40),
    (4052, 4, N'E1', N'Marker Pen', NULL, 2, 1.17),
    (4052, 5, N'E1', N'Flip Chart', NULL, 2, 2.34),
    (4052, 6, N'E1', N'Stapler', NULL, 2, 1.17),
    (4052, 7, N'E1', N'Stand', NULL, 1, 11.71),
    (4052, 8, N'E1', N'A4 Paper', NULL, 2, 1.40),
    (4052, 9, N'E1', N'Highboard', N'lot', 1, 4.78),
    (4053, 1, N'W2', N'Date', NULL, 10, 2.24),
    (4053, 2, N'W2', N'Sweet', NULL, 6, 3.59),
    (4053, 3, N'W2', N'Sugar', NULL, 6, 1.60),
    (4053, 4, N'W2', N'Tea', NULL, 2, 2.24),
    (4054, 1, N'A3', N'Vehicle Rent For GBV Awareness Session', NULL, 4, 6.38),
    (4056, 1, N'A6', N'MDSR Notification cost', NULL, 1, 40.36),
    (4056, 2, N'A3', N'MDSR Vehicle rent', NULL, 3, 11.25),
    (4056, 3, N'A6', N'MDSR Format prining', NULL, 1, 102.96),
    (4056, 4, N'A4', N'MDSR Staff incentive', NULL, 1, 23.02),
    (4057, 1, N'E1', N'Rehabilitation of woman center inElfardouse', NULL, 1, 901.85),
    (4058, 1, N'W4', N'Water For Alwihda Hospital', NULL, 2, 39.07),
    (4059, 1, N'W4', N'Water For Almalam Hospital', NULL, 2, 39.07),
    (4060, 1, N'W4', N'Coordintion cost', NULL, 1, 61.88),
    (4060, 2, N'W2', N'Cash voucher assistant', NULL, 1, 111.52),
    (4061, 1, N'E2', N'Incentive For Social Worker', NULL, 2, 43.91),
    (4062, 1, N'E2', N'Incentive For GBV Case Manager', NULL, 2, 43.91),
    (4063, 1, N'E2', N'Incentive of admin assistant \reception', NULL, 1, 21.95),
    (4065, 1, N'E2', N'Incentive of Guard+ cleaner', NULL, 2, 10.98),
    (4066, 1, N'E2', N'IMC-PHA- Incentive Communty Leaders for the month of Dec-2025', NULL, 2, 8.56),
    (4067, 1, N'E2', N'Incentive of midwife', NULL, 2, 32.93),
    (4068, 1, N'W4', N'Payment for orthopedicn operation for refugee case', NULL, 1, 43.32),
    (4069, 1, N'E2', N'Incentive for midewives', NULL, 40, 5.23),
    (4070, 1, N'W1', N'Coffee Materials', NULL, 1, 4324.80),
    (4072, 1, N'E2', N'Incentive for focal point', NULL, 1, 50.18),
    (4073, 1, N'W2', N'Sugar 50kg', NULL, 25, 7.02),
    (4073, 2, N'W2', N'Coffee', NULL, 6, 26.02),
    (4073, 3, N'W4', N'Kanoon', NULL, 6, 4.69),
    (4073, 4, N'W2', N'Coffee Cup', NULL, 10, 0.96),
    (4073, 5, N'W4', N'Spone', NULL, 5, 0.73);
INSERT INTO #item VALUES
    (4073, 6, N'W4', N'Charchol', NULL, 12, 1.82),
    (4073, 7, N'W4', N'Trays', NULL, 12, 1.30),
    (4073, 8, N'W2', N'Strainer', NULL, 6, 0.96),
    (4073, 9, N'W4', N'Kettle', NULL, 10, 2.08),
    (4074, 1, N'E2', N'Incentive for coordination', NULL, 1, 28.75),
    (4075, 1, N'E1', N'General Director', NULL, 1, 49.07),
    (4075, 2, N'E2', N'Program Coordinator', NULL, 1, 17.12),
    (4075, 3, N'E1', N'Finance officer', NULL, 1, 24.54),
    (4075, 4, N'E1', N'Project Manager', NULL, 1, 122.68),
    (4075, 5, N'E2', N'Community Mobilizor', NULL, 2, 28.53),
    (4075, 6, N'E1', N'M&E Officer', NULL, 1, 24.54),
    (4075, 7, N'E1', N'Cook', NULL, 1, 2.45),
    (4075, 8, N'E2', N'Cleaner', NULL, 1, 1.14),
    (4075, 9, N'E1', N'Data clerk', NULL, 1, 24.54),
    (4076, 1, N'A6', N'Volly ball', NULL, 10, 11.85),
    (4077, 1, N'E2', N'Incentive for state coordinator', NULL, 1, 137.99),
    (4078, 1, N'E1', N'Green Hinna', NULL, 60, 1.36),
    (4078, 2, N'E1', N'Baigan', N'lot', 1, 21.07),
    (4078, 3, N'E1', N'Mahalabia', NULL, 50, 1.40),
    (4078, 4, N'E1', N'Tapes', N'lot', 1, 16.39),
    (4078, 5, N'E1', N'Lotion', NULL, 50, 0.94),
    (4079, 1, N'W4', N'Big needle', NULL, 20, 1.56),
    (4079, 2, N'W4', N'Small needle', NULL, 20, 1.15),
    (4079, 3, N'W4', N'Suture', NULL, 200, 1.04),
    (4080, 1, N'W2', N'Water For Women Center', NULL, 2, 40.23),
    (4081, 1, N'E2', N'Incentive for notification', NULL, 1, 91.42),
    (4082, 1, N'A6', N'Powder', N'lot', 1, 18.80),
    (4082, 2, N'A6', N'Rouge', N'lot', 1, 14.10),
    (4082, 3, N'A6', N'Manakier', N'lot', 1, 7.05),
    (4082, 4, N'A6', N'Eyelashes', N'lot', 1, 7.05),
    (4082, 5, N'A6', N'Marker Pen', NULL, 15, 0.94),
    (4082, 6, N'A6', N'Tattoo', NULL, 35, 0.56),
    (4082, 7, N'A6', N'Foundation', NULL, 20, 0.71),
    (4082, 8, N'A6', N'Sticky', N'lot', 1, 4.70),
    (4082, 9, N'A6', N'Lotion', NULL, 20, 0.94),
    (4083, 1, N'W3', N'Vehicle Rent For Y-Peer Referral activity', NULL, 24, 4.20),
    (4084, 1, N'E2', N'Incentive for review cost', NULL, 1, 108.20),
    (4085, 1, N'E1', N'MDSR format cost', NULL, 1, 67.43),
    (4086, 1, N'W2', N'Date', NULL, 20, 2.24),
    (4086, 2, N'W2', N'Sweet', NULL, 14, 2.55),
    (4087, 1, N'E2', N'Incentive for coordinator', NULL, 1, 12.54),
    (4088, 1, N'W2', N'Date', NULL, 25, 2.24),
    (4088, 2, N'W2', N'Sweet', NULL, 20, 2.87),
    (4088, 3, N'W4', N'Sound system', NULL, 1, 26.04),
    (4088, 4, N'W4', N'Chairs', N'lot', 1, 36.46),
    (4088, 5, N'W4', N'Tent', NULL, 3, 26.04),
    (4088, 6, N'W2', N'Sugar', NULL, 15, 1.60),
    (4088, 7, N'W2', N'Tea', NULL, 5, 2.55),
    (4088, 8, N'W2', N'Water', NULL, 20, 1.60),
    (4089, 1, N'A6', N'M DSR1', NULL, 1, 88.45),
    (4090, 1, N'E2', N'Incentiive for MDSRregistrar', NULL, 1, 36.80),
    (4091, 1, N'E1', N'MDSR Format Printing', N'lot', 1, 67.43),
    (4092, 1, N'A3', N'Vehicle Rent For CVA Registration', NULL, 2, 2.45),
    (4093, 1, N'E2', N'Incentive for supprt staff', NULL, 1, 2.40),
    (4094, 1, N'E2', N'Incentive of coordination', NULL, 1, 4.81),
    (4095, 1, N'E2', N'DSA for resident participant', NULL, 10, 3.61),
    (4096, 1, N'E2', N'Incentive for alwehda and almalam tech staff', NULL, 1, 131.85),
    (4097, 1, N'A3', N'Vehicle Rent From Nyala to Almalam', NULL, 5, 4.50),
    (4098, 1, N'E2', N'DSA For Staff Visit Almalam Locality', NULL, 2, 7.51),
    (4099, 1, N'A3', N'Vehicle Rent For Monitoring to Women Centers', NULL, 20, 4.25),
    (4101, 1, N'W2', N'Tuktuk for Health promotor officer', NULL, 14, 1.92),
    (4102, 1, N'A2', N'PS-ID-10M] Internet (Dedicated, Port Sudan, 10Mbps', NULL, 1, 91.15),
    (4102, 2, N'A6', N'Vat', NULL, 1, 16.92),
    (4103, 1, N'W1', N'MilanoToilet Seat Hinge', NULL, 1, 25.74),
    (4103, 2, N'W4', N'Workmanship', NULL, 1, 1.30),
    (4104, 1, N'W2', N'Water for ElDeain Office', NULL, 3, 3.83),
    (4104, 2, N'W4', N'Support office', NULL, 1, 54.02),
    (4105, 1, N'E2', N'Incentive for volunteers', NULL, 6, 10.40),
    (4106, 1, N'E1', N'Print logo " European Union in caps', N'lot', 1, 18.54),
    (4109, 1, N'W3', N'Transportion for health poromtion volunteers', N'lot', 1, 1.39),
    (4110, 1, N'W2', N'Breakfast for participant for one day training campaign in Buram', N'lot', 1, 83.15),
    (4111, 1, N'W2', N'Breakfast for participant for One day Training Campaign in Shataia', N'lot', 1, 53.64),
    (4112, 1, N'A2', N'Communication fees for Jan-26', NULL, 6, 5.06),
    (4113, 1, N'A5', N'Facilitator fees for Health promption training', NULL, 9, 8.50),
    (4114, 1, N'E1', N'Pen', NULL, 4, 1.40),
    (4114, 2, N'E1', N'A4 Paper', NULL, 2, 23.41),
    (4114, 3, N'E1', N'Clear bag', NULL, 6, 1.87),
    (4114, 4, N'E1', N'Stapler', NULL, 10, 1.40),
    (4114, 5, N'E1', N'Staplies', N'lot', 1, 4.68),
    (4114, 6, N'E1', N'Catridge', NULL, 3, 3.75),
    (4115, 1, N'E1', N'Office support ,kassala office', NULL, 1, 30.60),
    (4116, 1, N'A2', N'Communication', NULL, 1, 10.13),
    (4125, 1, N'W2', N'Sugar 50 kg', NULL, 1, 7.34),
    (4125, 2, N'W4', N'Oil', NULL, 1, 4.17),
    (4125, 3, N'W2', N'Tea', N'lot', 1, 1.28),
    (4125, 4, N'W2', N'Coffee', N'lot', 1, 1.60),
    (4126, 1, N'E2', N'Facilitators', NULL, 3, 5.49),
    (4126, 2, N'E2', N'Meals for participant', NULL, 3, 22.21),
    (4126, 3, N'E2', N'Coordinator', NULL, 3, 3.14),
    (4126, 4, N'E3', N'Transportation for participant', NULL, 30, 26.23),
    (4126, 5, N'E2', N'Per diem for perticipant', NULL, 30, 3.14),
    (4126, 6, N'E1', N'Venue', NULL, 3, 11.71),
    (4126, 7, N'E1', N'Stationaries', NULL, 1, 68.65),
    (4126, 8, N'E1', N'Banner', NULL, 1, 4.68),
    (4127, 1, N'A6', N'Top-up for Port Sudan Office', NULL, 6, 2.35),
    (4128, 1, N'W3', N'Vehicle Rent', NULL, 2, 4.44),
    (4129, 1, N'A5', N'HAC regestration fees - renewal for Red Sea office', NULL, 1, 145.76),
    (4130, 1, N'E2', N'Incitive for Facilitator', NULL, 2, 4.36),
    (4131, 1, N'W2', N'Refershment for MSGs,CHVs and Inkind', NULL, 1, 159.65),
    (4132, 1, N'A6', N'Statiannris and printing Matieral', NULL, 1, 188.03),
    (4133, 1, N'W3', N'Vehicle Rent From Nyala to Abo agora For Events', NULL, 2, 4.95),
    (4134, 1, N'W3', N'Vehicle Rent From Nyala to abo agora For Events', NULL, 2, 4.95),
    (4135, 1, N'E1', N'Printing banner For Events', NULL, 1, 5.56),
    (4136, 1, N'W2', N'Date', NULL, 1, 28.45),
    (4136, 2, N'W2', N'Sweet', NULL, 5, 3.79),
    (4136, 3, N'W2', N'Water', NULL, 10, 1.52),
    (4136, 4, N'W2', N'Meals For Team', NULL, 10, 1.33),
    (4137, 1, N'W4', N'Generator', NULL, 1, 61.89),
    (4137, 2, N'W4', N'Tent', NULL, 2, 77.36),
    (4137, 3, N'W4', N'Plastic Chairs', N'lot', 1, 55.70),
    (4137, 4, N'W4', N'VIP Chairs', NULL, 10, 4.77),
    (4137, 5, N'W4', N'Sound System', NULL, 1, 61.89),
    (4137, 6, N'W3', N'Transportation', NULL, 1, 13.20),
    (4137, 7, N'W5', N'Worker', NULL, 5, 5.69),
    (4138, 1, N'W3', N'Supplies Transportation From Nyala to EJM Locality', N'lot', 1, 8.67),
    (4139, 1, N'A3', N'Supplies Transportation From Nyala to Kabum , Shataya and Karkada', N'lot', 1, 34.89),
    (4140, 1, N'W3', N'Supplies Transportation From Buram to all Sites', N'lot', 1, 13.33),
    (4141, 1, N'W3', N'Supplies Transportation From Nyala to Buram Locality', N'lot', 1, 26.00),
    (4142, 1, N'A3', N'Car Rental For Buram Mobile Team', NULL, 22, 1.69),
    (4143, 1, N'W3', N'Vehicle Rent For Mobile Teams East jabal Marra Locality', NULL, 22, 1.67),
    (4144, 1, N'A3', N'Vehicle Rent From Nyala to Buram Suppervission Visit', NULL, 9, 3.38),
    (4145, 1, N'W4', N'Malaria Test', NULL, 20, 3.65),
    (4145, 2, N'W4', N'Urine Strips', NULL, 20, 3.65),
    (4145, 3, N'W4', N'Cotton', NULL, 20, 1.56),
    (4145, 4, N'W4', N'Examination Gloves', NULL, 20, 1.82),
    (4145, 5, N'W4', N'Surgical Gloves', NULL, 20, 2.34),
    (4145, 6, N'W4', N'Suture', NULL, 15, 3.13),
    (4145, 7, N'W4', N'Ioden', NULL, 10, 1.04),
    (4145, 8, N'W4', N'Ledocaine', NULL, 5, 0.62),
    (4145, 9, N'W4', N'Strilize Guez', NULL, 15, 1.56),
    (4145, 10, N'W4', N'Non Strilize Guez', NULL, 15, 1.56),
    (4146, 1, N'W3', N'Vehicle rental', NULL, 10, 2.01),
    (4148, 1, N'W2', N'Truker of water for Port Sudan Office', NULL, 23, 0.57),
    (4149, 1, N'W3', N'Car rent from ElDeain to Elfradous for mobile GBV', NULL, 14, 5.33),
    (4150, 1, N'A3', N'Fuel cost for car in ElDeain Office', NULL, 6, 1.35),
    (4151, 1, N'W4', N'Guest House Cost For Dec 2025', NULL, 1, 39.07),
    (4151, 2, N'W4', N'Electricty for Guest Hosue', NULL, 1, 1.82),
    (4151, 3, N'W2', N'Drinking&washing water for Guest house Dec 2025', NULL, 1, 2.55),
    (4151, 4, N'W2', N'Office Breakfast For Dec 2025', NULL, 22, 1.12),
    (4151, 5, N'W2', N'Refremenet for Office (sugar,Tea ,Coffee)', NULL, 2, 1.12),
    (4151, 6, N'W4', N'Electricty for Port Sudan Office 2025', NULL, 1, 1.56),
    (4151, 7, N'W4', N'Refilling Cylinder Gas for office and Guest House', NULL, 2, 3.39),
    (4151, 8, N'W2', N'Water for Office', NULL, 2, 0.80),
    (4151, 9, N'W2', N'Tuk tok (Refilling Gas and water)', N'lot', 1, 1.00),
    (4151, 10, N'W2', N'Invoice (Soap,Boarder milk,Tea)', NULL, 1, 2.30),
    (4151, 11, N'W2', N'Invoice (Boader Milk and water )', NULL, 1, 4.21),
    (4151, 12, N'W2', N'Invoice (Coffee and Boarder Milk )', NULL, 1, 1.47),
    (4151, 13, N'W4', N'Spices: cloves, fennel, coriander', NULL, 1, 3.13),
    (4153, 1, N'W4', N'UNCEF Salary for Medical Doctor Jan-2026', NULL, 1, 125.01),
    (5152, 1, N'E2', N'Incentive for health & nuitrtion volunteers Q3', NULL, 5, 10.41),
    (5153, 1, N'A5', N'Facilitor fees for health & poromtion workshop', NULL, 5, 8.50),
    (5154, 1, N'E2', N'Yousif Salary discripancy for Yousef Ismael Gumma', NULL, 1, 186.43),
    (5156, 1, N'E1', N'Printing Visibility (Labcoat)', NULL, 35, 4.68),
    (5156, 2, N'E1', N'Signboards', NULL, 3, 25.75),
    (5156, 3, N'E1', N'T-Shirt', NULL, 5, 2.34),
    (5157, 1, N'W2', N'Soap', NULL, 100, 3.19),
    (5157, 2, N'W2', N'Sugar 10 kg', NULL, 150, 1.60),
    (5157, 3, N'W4', N'Brooms', NULL, 120, 1.56),
    (5157, 4, N'W4', N'Ebreeg', N'lot', 1, 50.01),
    (5157, 5, N'W2', N'Hygiene Towel', NULL, 31, 0.57),
    (5158, 1, N'E1', N'Printing Reporting Format', NULL, 62, 1.87),
    (5158, 2, N'E1', N'Printing IEC Materials', NULL, 60, 2.34),
    (5158, 3, N'E1', N'Registration book', NULL, 20, 1.22),
    (5159, 1, N'A3', N'Vehicle Rent For Health Supplies Transportation', NULL, 1, 42.21),
    (5160, 1, N'A3', N'Transportation For Health Supplies', NULL, 1, 42.21),
    (5161, 1, N'W3', N'Transportation Of Health Supplies', NULL, 1, 16.11),
    (5162, 1, N'A3', N'Transportation Of Health Supplies', NULL, 1, 37.99),
    (5163, 1, N'A6', N'MDSR -review cost', NULL, 1, 85.36),
    (5164, 1, N'E2', N'Support cost for women center -incentive for social worker', NULL, 1, 76.84),
    (5165, 1, N'E2', N'Support cost for women center -incentive for community animator', NULL, 1, 43.91),
    (5166, 1, N'E2', N'Supoort for women center - incentive WGSS coordination', NULL, 1, 26.33),
    (5167, 1, N'W1', N'Vocational skill building -incentive for coordination', NULL, 1, 86.50),
    (5168, 1, N'E2', N'Emergency CVA -incentive for coordination', NULL, 1, 31.36),
    (5169, 1, N'E2', N'PSEA training - incentive for support staff', NULL, 1, 2.35),
    (5170, 1, N'E2', N'CVA for GBV CM-incentive for coordination', NULL, 1, 16.46),
    (5172, 1, N'A6', N'Roving Team activities', NULL, 1, 297.83),
    (5173, 1, N'W2', N'PSEA Training (Refreshment)', NULL, 1, 79.32),
    (5175, 1, N'W3', N'Apartment Rental', NULL, 1, 33.33),
    (5176, 1, N'E2', N'UNICEF Support staff Salaries Jan 2026', NULL, 1, 268.27),
    (5177, 1, N'W5', N'IMC PHA Community health Worker Incentive for- Jan-2025', NULL, 1, 132.10),
    (5178, 1, N'E2', N'SHF-2- Staff Salaries for the Month of Jan 2026', NULL, 1, 389.17),
    (5179, 1, N'W3', N'Office rent at all port sudan karrari,kassala and car rent ,stationary,fuel for car', NULL, 1, 132.76),
    (5180, 1, N'A3', N'Supplies Transportation', NULL, 1, 49.75),
    (5181, 1, N'A3', N'Supplies Transportation', NULL, 1, 100.28),
    (5182, 1, N'W3', N'Supplies Transportation', NULL, 1, 76.91),
    (5184, 1, N'A3', N'Supplies Transportation', NULL, 1, 42.43),
    (5186, 1, N'A3', N'Vehicle Rent For Project implementation', NULL, 1, 56.27),
    (5187, 1, N'W3', N'Office Rent', NULL, 1, 22.22),
    (5188, 1, N'W5', N'IMC-PHA- Support staff Salaries for Jan 26', NULL, 1, 191.82),
    (5192, 1, N'W3', N'Vehicles rental for Health promotion workshop', NULL, 1, 3.33),
    (5194, 1, N'E1', N'Rehabitation Kilik PHC', NULL, 1, 65.63),
    (5195, 1, N'E1', N'Stationary', NULL, 1, 16.86),
    (5196, 1, N'E1', N'Opration Cost Buram Guesehuse', NULL, 1, 272.76),
    (5197, 1, N'W3', N'Quest house rent kassala', NULL, 1, 13.89),
    (5198, 1, N'E1', N'Shataya Rehabilitation', NULL, 1, 84.28),
    (5199, 1, N'A3', N'Car rent -kassala', NULL, 1, 16.88),
    (5202, 1, N'A4', N'IMC -BHA Insentive for Lead Mother Support Group for Dec.2025 and Jan 2026', NULL, 1, 105.22),
    (5203, 1, N'W4', N'Campain Shataya Locality', NULL, 1, 189.61),
    (5204, 1, N'E1', N'Campain Shataya Locality', NULL, 1, 304.36),
    (5207, 1, N'W3', N'Transportation LNS from Nyala to Buram', NULL, 1, 139.98);
INSERT INTO #item VALUES
    (5208, 1, N'A3', N'Transportation LNS from Nyala to Shataia locality', NULL, 1, 110.30),
    (5209, 1, N'W4', N'Operational Advance January 2026', NULL, 1, 139.08),
    (5212, 1, N'A3', N'Rental car for Mobile Nutrition for Buram Loclailty', NULL, 1, 40.52),
    (5213, 1, N'W3', N'Rental Car for Mobile Nutrition in January for Buran Locality', NULL, 1, 39.99),
    (5214, 1, N'A3', N'Rental Car for Mobile Nutrition in January for Kubum Locality', NULL, 1, 40.52),
    (5215, 1, N'W3', N'Rental Car for Mobile Nutrition in Dec for Kubum Locality', NULL, 1, 39.99),
    (5216, 1, N'A3', N'Rental Car for Mobile Nutrition in Dec for East Jabal Mara Locality', NULL, 1, 40.52),
    (6211, 1, N'E2', N'NIDO Salaries for the Month of Jan 2025', NULL, 1, 139.38),
    (6212, 1, N'A6', N'Rehabitation for Leaba SC Jabal Marra Locality', NULL, 1, 580.77),
    (6214, 1, N'W4', N'Registration support – Huda’s daughter', NULL, 1, 10.42),
    (6216, 1, N'W3', N'Rent car for mobile haelth in buram Jan-26', NULL, 1, 39.99),
    (6217, 1, N'A3', N'Rent car for mobile haelth in East jaal marra -Dec', NULL, 1, 49.52),
    (6218, 1, N'W3', N'Rent car for mobile haelth in East jaal marra -Jan', NULL, 1, 48.88),
    (6220, 1, N'A3', N'Rental Car for Nutrition Mobile in Dec for East jabal Marra Locality', NULL, 1, 49.52),
    (6221, 1, N'W3', N'Rental Car for Nutrition Mobile for Jan-26 for East jabal Marra Locality', NULL, 1, 48.88),
    (6222, 1, N'A3', N'Rental Car for Nutrition Mobile in Jan for Shataia Locality', NULL, 1, 31.51),
    (6223, 1, N'W3', N'Rental Car for Nutrition Mobile in Dec for Shataia Locality', NULL, 1, 31.11),
    (6224, 1, N'A3', N'Rental car for program activity to Buram locality for ten days', NULL, 1, 35.73),
    (6225, 1, N'W3', N'Rental car for program activity to East-Jabbal Marra locality', NULL, 1, 59.44),
    (6226, 1, N'A3', N'Rental car for program activity to Shataia locality', NULL, 1, 46.99),
    (6231, 1, N'W4', N'20% of Remain payment of ERP system', NULL, 1, 703.21),
    (6232, 1, N'A2', N'Internet activation for guest house', NULL, 1, 34.75),
    (6233, 1, N'A2', N'Internet for Office (Max-net ) of Fab 2026', NULL, 1, 127.61),
    (6234, 1, N'W3', N'Air ticket booking', NULL, 1, 36.49),
    (6235, 1, N'A3', N'Rental Car for Mobile Health in Dec for Shataia locality', NULL, 1, 31.51),
    (6236, 1, N'A3', N'Rental Car for Mobile Health in January for Shataia locality', NULL, 1, 31.51),
    (6237, 1, N'W3', N'Car Rent From Lieba To Feana For Supply Transportaion', NULL, 1, 12.22),
    (6239, 1, N'W3', N'Transportion & Staionary for H&P workshop', NULL, 1, 1.72),
    (7240, 1, N'W5', N'Per diem for 2 support Staff', NULL, 1, 6.51),
    (7242, 1, N'E1', N'Stationry for Office', NULL, 1, 31.47),
    (7243, 1, N'W3', N'Rental car for Mobile Health in East Jabal Marra for January', NULL, 1, 48.88),
    (7244, 1, N'E1', N'Printing of Roll-Up Stands', NULL, 1, 14.98),
    (7246, 1, N'W5', N'DSA for NIDO Staff Conduted Monitoring to all PHC in Buram Locality', NULL, 1, 25.13),
    (7247, 1, N'E2', N'DSA for NIDO Staff Conduted Monitoring to all PHC in Shataia Locality', NULL, 1, 27.22),
    (7248, 1, N'E1', N'Request for Administration Advance', NULL, 1, 23.41),
    (7249, 1, N'W5', N'Incentives for Volunteers batch 4', NULL, 1, 57.16),
    (7250, 1, N'A3', N'Transportion & staionary for H&P workshop', NULL, 1, 1.96),
    (7251, 1, N'E1', N'Quest house Suport', NULL, 1, 3.75),
    (7254, 1, N'W2', N'Shataya - Two water Container', NULL, 1, 10.86),
    (7255, 1, N'W1', N'Shataya-iron washing and Complaints box', NULL, 1, 370.70),
    (7256, 1, N'W1', N'Office Maintenanc', NULL, 1, 137.30),
    (7257, 1, N'E1', N'Quest house euppies', NULL, 1, 55.49),
    (7258, 1, N'A3', N'Rental Car for Health Mobile in January to Kubum Locality', NULL, 1, 40.52),
    (7259, 1, N'W3', N'Rental Car for Health Mobile in Dec to Kubum Locality', NULL, 1, 39.99),
    (7260, 1, N'E1', N'Wooden flooring for the storage room', NULL, 1, 468.25),
    (7261, 1, N'E1', N'Office stationery items', NULL, 1, 9.83),
    (7262, 1, N'W1', N'Maintenanc for Kailik and Abrum-PHC', NULL, 1, 2740.07),
    (7263, 1, N'A5', N'Legal protection training', NULL, 1, 728.81),
    (7264, 1, N'E2', N'Icentive for Supervisor form SMoH in Buram Campaign', NULL, 1, 65.34),
    (7265, 1, N'A4', N'Icentive for Data Entry form SMoH in Buram Campaign', NULL, 1, 35.07),
    (7266, 1, N'E2', N'Icentive for Reporting form SMoH in Buram Campaign', NULL, 1, 13.07),
    (7267, 1, N'E2', N'Icentive for Participant in Buram Integrated Nut Campaign', NULL, 1, 408.35),
    (7268, 1, N'A3', N'Rental car for Transportaion Participant for Buram Campaign', NULL, 1, 69.78),
    (7269, 1, N'W5', N'Incentive for Team leader in Buram Nut Campaign', NULL, 1, 35.90),
    (7271, 1, N'W3', N'Rental Car from Nyala to Buram for Nut Campaign', NULL, 1, 38.88),
    (7272, 1, N'W3', N'Rental Car from Nyala to Buram for Nut Campaign 2', NULL, 1, 38.88),
    (7273, 1, N'A3', N'Rental Car from Nyala to Buram for Nut Campaign 3', NULL, 1, 39.39),
    (7274, 1, N'W3', N'Rental Local Car from Buram for Nut Campaign', NULL, 1, 12.00),
    (7275, 1, N'E1', N'Banner for Integrated Nutrition Campaign in Buram', NULL, 1, 9.36),
    (7276, 1, N'W4', N'Print Format and LNS .Referall Cards', NULL, 1, 83.34),
    (7277, 1, N'W4', N'Incentive for Participant Distrbuation LNS on all Site', NULL, 1, 156.27),
    (7278, 1, N'A4', N'Incentive for Coordinator in Burm Integrated Nut Campaign', NULL, 1, 21.92),
    (7279, 1, N'W5', N'Incentive for Health promotion in Burm Integrated Nut Campaign', NULL, 1, 47.86),
    (7280, 1, N'A3', N'Transportation LNS from Buram to all Site for Nut Campaign', NULL, 1, 38.49),
    (7281, 1, N'W3', N'Rental Car for Routine Supervison to all PHC in Buram Locality', NULL, 1, 43.33),
    (7283, 1, N'A3', N'Rental Sound System and generator for Health Pormotion in Buram', NULL, 1, 16.88),
    (7284, 1, N'E3', N'Visibilty for Supervisor & Team Leader in Buram Nut Campaign', NULL, 1, 347.22),
    (7285, 1, N'W3', N'Includes support.medical treatment,transportation', NULL, 1, 73.22),
    (7286, 1, N'A3', N'Monthly incentives for fuel', NULL, 1, 1.13),
    (7287, 1, N'E1', N'Emergency response for whooping cough', NULL, 1, 171.38),
    (7288, 1, N'A4', N'Incetive for Supervisor from SMoH in Shataia Campaign', NULL, 1, 65.76),
    (7289, 1, N'W5', N'Incetive for Data Enrtr from SMoH in Shataia Campaign', NULL, 1, 38.29),
    (7290, 1, N'W5', N'Incetive fo Reportig from SMoH in Shataia Campaign', NULL, 1, 14.36),
    (7291, 1, N'A4', N'Incetive fo Participant in Shataia Campaign', NULL, 1, 328.80),
    (7292, 1, N'A3', N'Rental car for Transportation CNVs from Site to Shataia', NULL, 1, 52.90),
    (7293, 1, N'W5', N'Icentive for Team leader in Shataia campaign', NULL, 1, 21.54),
    (7294, 1, N'E1', N'Stationery for Shataia Campaign', NULL, 1, 30.44),
    (7295, 1, N'A3', N'Rental car from Nyala to Shataia for Campaign', NULL, 1, 39.39),
    (7296, 1, N'W3', N'Rental Car from Nyala to Shataia for Campaign 2', NULL, 1, 38.88),
    (7297, 1, N'A3', N'Rental Car from Nyala to Shataia for Campaign 2', NULL, 1, 39.39),
    (7298, 1, N'W3', N'Rental Car from Nyala to Shataia for Campaign 3', NULL, 1, 38.88),
    (7299, 1, N'A3', N'Rental Local Car for Shataia for Campaign', NULL, 1, 8.10),
    (7300, 1, N'E1', N'Banner for Shataia Campaign', NULL, 1, 9.36),
    (7301, 1, N'W4', N'Print Format , LNS ,OTPs & Referral Cards for Shatatai Campaign', NULL, 1, 50.01),
    (7302, 1, N'W4', N'Incentive for Disitrbuation LNS in Shataia Campaign', NULL, 1, 78.13),
    (7303, 1, N'W5', N'Incentive for Coordinator from SMOH in Shataia Campaign', NULL, 1, 23.93),
    (7304, 1, N'W5', N'Incentive for Health poromotion from SMOH in Shataia Campaign', NULL, 1, 47.86),
    (7305, 1, N'A3', N'Rental Sound System for Health Poromotion in Shataia', NULL, 1, 16.88),
    (7306, 1, N'E3', N'Visibility for Supervisor & Team Leader', NULL, 1, 347.22),
    (7307, 1, N'W3', N'East jabal marra-transportation', NULL, 1, 66.66),
    (7308, 1, N'W4', N'East jabal marr-trnsportation', NULL, 1, 375.04),
    (7310, 1, N'A3', N'East jabal marra -transportation', NULL, 1, 382.67),
    (7311, 1, N'W3', N'Shelter Centers -transportation', NULL, 1, 69.99),
    (7312, 1, N'W3', N'IDPes centers -transportation , Vaccination of Measls', NULL, 1, 225.52),
    (7313, 1, N'W3', N'IDPes Centers-transportation', NULL, 1, 50.55),
    (7315, 1, N'A3', N'Suppervition state -transportation', NULL, 1, 141.81),
    (7316, 1, N'W3', N'Suppervition state -transportation', NULL, 1, 43.33),
    (7317, 1, N'W3', N'SDstate suppervition -transportation', NULL, 1, 55.99),
    (7318, 1, N'W3', N'SDstate suppervition-transportation', NULL, 1, 203.30),
    (7320, 1, N'A3', N'NYALA NORTH-transportation', NULL, 1, 151.94),
    (7321, 1, N'A3', N'Nyala North -transportation', NULL, 1, 368.03),
    (7322, 1, N'W2', N'Nyala north -health promation', NULL, 1, 124.53),
    (7323, 1, N'W3', N'NYALA-TRANSPORTATION', NULL, 1, 159.98),
    (7324, 1, N'W3', N'NYALA -TRANSPORTATION', NULL, 1, 219.97),
    (7325, 1, N'A3', N'NYALA NORTH -TRANSPORTATION', NULL, 1, 216.09),
    (7326, 1, N'W3', N'Nyala -transportation', NULL, 1, 219.97),
    (7328, 1, N'A3', N'NYALA-TRANSPORTATION', NULL, 1, 222.85),
    (7329, 1, N'W3', N'Nyala -transportation', NULL, 1, 66.66),
    (7330, 1, N'E2', N'Fasting bag nido office staff in ED', NULL, 1, 23.96),
    (7331, 1, N'W3', N'NYALA NOURTH -TRANSPORTATION', NULL, 1, 99.99),
    (7332, 1, N'E1', N'Kassala office Support of Ramadan', NULL, 1, 60.64),
    (7333, 1, N'E1', N'Air condition & motor for Quest house', NULL, 1, 72.58),
    (7334, 1, N'A3', N'Vehicle Rent for NIDO office for January2026', NULL, 1, 30.39),
    (8334, 1, N'E1', N'Fasting bag', NULL, 1, 269.71),
    (8335, 1, N'W3', N'Support transportation supply', NULL, 1, 20.58),
    (8337, 1, N'W2', N'East jabal marra -Health promation', NULL, 1, 166.04),
    (8338, 1, N'W2', N'In Kind and Refreshment', NULL, 1, 159.65),
    (8339, 1, N'W5', N'Incentive for facilitator', NULL, 1, 9.09),
    (8341, 1, N'A3', N'Vehicle Rental Car Agreement for health education session', NULL, 1, 9.00),
    (8342, 1, N'W4', N'Ramadan Items for Guest House', NULL, 1, 53.34),
    (8343, 1, N'A6', N'DRR traning for 2 days', NULL, 1, 282.04),
    (8344, 1, N'W3', N'Fuel car -kassala', NULL, 1, 3.78),
    (8346, 1, N'W4', N'Ramdan Items for Port Sudan Office', NULL, 1, 96.89),
    (8347, 1, N'E2', N'DSA for NIDO staff- visit shattaya', NULL, 1, 6.53),
    (8348, 1, N'W3', N'Rental Car for Monitoring to all PHC in East Jabal Marra', NULL, 1, 33.33),
    (8349, 1, N'A3', N'Vehicle Registration & Licensing Fees – Administrative Expenses', NULL, 1, 9.57),
    (8350, 1, N'E2', N'DSA for NIDO staff - conduct field mission', NULL, 1, 6.53),
    (8351, 1, N'E2', N'Incetive for SMoH Staff Conducted Evaluation to all PHC', NULL, 1, 135.90),
    (8352, 1, N'A3', N'Rental car for Evaluation to Kubum & Shataia PHC', NULL, 1, 51.21),
    (8353, 1, N'W3', N'Rental car for Evaluation to Kubum & Shataia PHC', NULL, 1, 50.55),
    (8354, 1, N'W5', N'DSA for NIDO staff - conduct field mission', NULL, 1, 7.18),
    (8355, 1, N'A3', N'Rental car for Routine Supervison to all PHC in Shataia Locality', NULL, 1, 55.15),
    (8356, 1, N'W5', N'DSA for facilitator CBPNs', NULL, 1, 13.40),
    (8357, 1, N'W5', N'DSA for facililator for training CBPNs', NULL, 1, 9.57),
    (8358, 1, N'W5', N'DSA for representativefo ministry of agriculutre', NULL, 1, 15.32),
    (8359, 1, N'W5', N'DSA for facilitator of agriculture session', NULL, 1, 15.32),
    (8360, 1, N'W3', N'Vehicle rent for shattaya locality', NULL, 1, 13.33),
    (8361, 1, N'W3', N'Vehcile rent for shattaya -conduct field mission', NULL, 1, 31.11),
    (8362, 1, N'E1', N'Stationariess for training participant', NULL, 1, 18.73),
    (8363, 1, N'W2', N'Refreshment for training', NULL, 1, 6.39),
    (8364, 1, N'A3', N'Vehcile rent for transiportation of participant CBPN training', NULL, 1, 22.51),
    (8365, 1, N'W5', N'DSA for NIDO staff -conduct field mission', NULL, 1, 7.18),
    (8367, 1, N'E1', N'Printing Matericis and Stasianniory', NULL, 1, 177.93),
    (8368, 1, N'A5', N'Appeal fees in acomplaint by employees of the Abudemat center', NULL, 1, 109.32),
    (8370, 1, N'W4', N'Operational Advance – Cost Allocation', NULL, 1, 31.25),
    (8371, 1, N'W3', N'Vehicle Rent For Mobile Clinic in Kabum Locality', NULL, 1, 14.44),
    (8372, 1, N'A3', N'Vehicle Rent For Mobile Clinic in Buram Locality', NULL, 1, 24.76),
    (8373, 1, N'W3', N'Vehicle Rent From Nyala to Kabum For Supervision', NULL, 1, 26.66),
    (8374, 1, N'A3', N'Vehicle Rent From Nyala to Kabum For Supervision', NULL, 1, 23.64),
    (8375, 1, N'E3', N'Refreshment For Kabum Supervision Mission', NULL, 1, 115.74),
    (8376, 1, N'E1', N'Consumable items For Mobile Teams (Stationaries )', NULL, 1, 85.03),
    (8377, 1, N'W4', N'Laptop', NULL, 1, 125.39),
    (8378, 1, N'E1', N'Stationaries for PHCs requirement', NULL, 1, 266.76),
    (8379, 1, N'A6', N'Stationaries for PHCs', NULL, 1, 330.22),
    (8380, 1, N'W4', N'Guest House Renovation Expenses', NULL, 1, 45.73),
    (8381, 1, N'W5', N'UNICEF -Salary of feb 2026-suport staff', NULL, 1, 352.21),
    (8382, 1, N'W4', N'Request for Urological Surgery for the Child Mohammed Ibrahim', NULL, 1, 143.25),
    (8383, 1, N'E2', N'IMC-Salary for Feb-2026', NULL, 1, 190.58),
    (8384, 1, N'E2', N'SHF-Salary for Februry', NULL, 1, 436.45),
    (8385, 1, N'A4', N'UNFPA -Support staff -feb 2026', NULL, 1, 453.01),
    (8386, 1, N'W3', N'UNICEF -REN CAR', NULL, 1, 10.28),
    (8387, 1, N'W3', N'H&N Program Manger car''s maintance _cost', NULL, 1, 6.28),
    (8388, 1, N'W4', N'Port Sudan Office_Admin cost', NULL, 1, 43.91),
    (8389, 1, N'W4', N'NIDO Office lease agreement', NULL, 1, 13.02),
    (8390, 1, N'W3', N'Port sudan oficce rent & kassala car rent', NULL, 1, 44.44),
    (8391, 1, N'W5', N'IMC-Salary for Feab-2026', NULL, 1, 206.90),
    (8392, 1, N'A3', N'Round-Trip Air Ticket Port Sudan ? Cairo ? Port Sudan', NULL, 1, 11.91),
    (8393, 1, N'E2', N'Incentive for 2 Support Staff Khartoum Office', NULL, 1, 47.91),
    (8397, 1, N'A3', N'Port sudan guest house rent', NULL, 1, 22.51),
    (8398, 1, N'A3', N'Vehicle rant for project implementation', NULL, 1, 50.65),
    (8411, 1, N'W3', N'Supplies Transportation From Shataya to Kileak and Dagadosa For Nutrition Campaign', NULL, 1, 77.77),
    (8412, 1, N'W2', N'Transfer of KITs from one warehouse to another and cleaning office', NULL, 1, 30.01),
    (8413, 1, N'A3', N'Office rent for ElDeain Office', NULL, 1, 15.19),
    (8414, 1, N'A3', N'Vehicle Rent From Nyala to Alserief and Kalma IDPs Camps For Project Implementation', NULL, 1, 123.80),
    (8415, 1, N'W3', N'Vehicle Rent From Nyala to Alserief and Kalma IDPs Camps For Project implementation', NULL, 1, 122.20),
    (8416, 1, N'A3', N'Supplies Transportation From Shataya to Abrom , Shaway and Fedi Gerief', NULL, 1, 101.29),
    (8417, 1, N'W2', N'Provide Three important Native Goats For 100/HH (Two Female Goats and One Male Goat)', NULL, 1, 1149.51),
    (8418, 1, N'A5', N'Printing Banner For Legal Literacy Session', NULL, 1, 18.22),
    (8419, 1, N'A5', N'Stationaries For Legal Literacy Session', NULL, 1, 121.47),
    (8420, 1, N'A5', N'Printing Materials For Legal Literacy Session', NULL, 1, 364.40),
    (8421, 1, N'A5', N'Incentive For Facilitators in Legal Literacy Sessions', NULL, 1, 97.17),
    (8422, 1, N'A5', N'Incentive For NIDO Staff in Legal literacy Session', NULL, 1, 48.59),
    (8423, 1, N'W3', N'Vehicle Rent For Participants Transportation (Legal Literacy Session)', NULL, 1, 33.88),
    (8424, 1, N'W2', N'DRR Training Documentation', NULL, 1, 31.93),
    (8425, 1, N'E1', N'Printing Banner For DRR Training', NULL, 1, 7.02),
    (8426, 1, N'W1', N'Stationaries and Printing Materials For DRR Training', NULL, 1, 1716.19),
    (8427, 1, N'W3', N'Vehicle Rent From Nyala To Shataya Locality For DRR Training', NULL, 1, 17.78),
    (8428, 1, N'W3', N'Vehicle Rent From Nyala to Shataya Locality For DRR Training', NULL, 1, 17.78),
    (8430, 1, N'E2', N'Incentive For Facilitators (DRR Training)', NULL, 1, 21.78),
    (8431, 1, N'E2', N'Incentive For NIDO Staff (DRR Training)', NULL, 1, 9.80),
    (8433, 1, N'E2', N'Incentive For Participants in DRR Training', NULL, 1, 261.35),
    (8434, 1, N'W5', N'Incentive For Facilitators (agricultural extension Session', NULL, 1, 19.14),
    (8435, 1, N'W3', N'Vehicle Rent From Nyala to Shataya For agricultural Extension Session', NULL, 1, 17.78),
    (8436, 1, N'E1', N'Printing Banner For agricultural Extension Session', NULL, 1, 6.56),
    (8437, 1, N'W2', N'Soap -inkind For Participants (agricutural Extension Session)', NULL, 1, 79.83),
    (8438, 1, N'A3', N'Vehicle Rent From Nyala to Shataya For M&E Visit', NULL, 1, 24.31),
    (8439, 1, N'W3', N'Vehicle Rent For FSL activities implementation', NULL, 1, 73.32),
    (8440, 1, N'A2', N'Communication Cost (Starlink Charge )', NULL, 1, 262.50),
    (8442, 1, N'E2', N'Salary Advance for the March-Hassan Beshara', NULL, 1, 131.98);

BEGIN TRANSACTION;

-- requests already loaded by an earlier run are skipped
DELETE p FROM #pr p
WHERE EXISTS (SELECT 1 FROM dbo.PurchaseDocuments d WHERE d.DocType = 'PR' AND d.Justification LIKE N'%Old system ref: ' + CAST(p.Ref AS NVARCHAR(20)));
DELETE i FROM #item i WHERE NOT EXISTS (SELECT 1 FROM #pr p WHERE p.Ref = i.Ref);

-- what the requests need: the sample users, locations, budget lines and the PR route
DECLARE @msg NVARCHAR(2000);
SELECT TOP 1 @msg = N'User not found: ' + p.RequesterEmail + N'. Run ERB6_02_sample_data.sql first.'
FROM #pr p WHERE NOT EXISTS (SELECT 1 FROM dbo.Users u WHERE u.Email = p.RequesterEmail AND u.IsActive = 1 AND u.SignatureImage IS NOT NULL);
IF @msg IS NOT NULL THROW 50001, @msg, 1;
SELECT TOP 1 @msg = N'Location not found: ' + p.LocationName FROM #pr p WHERE NOT EXISTS (SELECT 1 FROM dbo.Locations l WHERE l.LocationName = p.LocationName);
IF @msg IS NOT NULL THROW 50001, @msg, 1;
SELECT TOP 1 @msg = N'Budget line not found: ' + p.ProjectCode + N' ' + i.BudgetCode
FROM #item i JOIN #pr p ON p.Ref = i.Ref
WHERE NOT EXISTS (SELECT 1 FROM dbo.BudgetLines b JOIN dbo.Projects pj ON pj.ProjectId = b.ProjectId WHERE pj.ProjectCode = p.ProjectCode AND b.BudgetCode = i.BudgetCode);
IF @msg IS NOT NULL THROW 50001, @msg, 1;

DECLARE @tpl INT = (SELECT TOP 1 TemplateId FROM dbo.WorkflowTemplates WHERE DocType = 'PR' AND TemplateName = N'PR standard route');
IF @tpl IS NULL OR (SELECT COUNT(*) FROM dbo.WorkflowTemplateSteps WHERE TemplateId = @tpl) <> 3
    THROW 50001, N'The 3-step "PR standard route" was not found.', 1;
DECLARE @step1 NVARCHAR(200) = (SELECT StepName FROM dbo.WorkflowTemplateSteps WHERE TemplateId = @tpl AND StepOrder = 1);
DECLARE @step2 NVARCHAR(200) = (SELECT StepName FROM dbo.WorkflowTemplateSteps WHERE TemplateId = @tpl AND StepOrder = 2);
DECLARE @step3 NVARCHAR(200) = (SELECT StepName FROM dbo.WorkflowTemplateSteps WHERE TemplateId = @tpl AND StepOrder = 3);

-- the approvers: the first active user with a signature in each role
DECLARE @budgetApprover INT = (SELECT TOP 1 u.UserId FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId = u.RoleId
                               WHERE r.RoleName = N'Budget Approver' AND u.IsActive = 1 AND u.SignatureImage IS NOT NULL ORDER BY u.UserId);
IF @budgetApprover IS NULL THROW 50001, N'No active Budget Approver with a signature.', 1;
IF OBJECT_ID('tempdb..#approver') IS NOT NULL DROP TABLE #approver;
SELECT r.RoleName, MIN(u.UserId) AS UserId INTO #approver
FROM dbo.Users u JOIN dbo.Roles r ON r.RoleId = u.RoleId
WHERE r.RoleName IN (N'Project Manager', N'Admin Manager') AND u.IsActive = 1 AND u.SignatureImage IS NOT NULL
GROUP BY r.RoleName;
SELECT TOP 1 @msg = N'No active ' + p.ApproverRole + N' with a signature.' FROM #pr p WHERE NOT EXISTS (SELECT 1 FROM #approver a WHERE a.RoleName = p.ApproverRole);
IF @msg IS NOT NULL THROW 50001, @msg, 1;

-- the budget must have room for all of it (amounts are in the budget line currency)
IF OBJECT_ID('tempdb..#need') IS NOT NULL DROP TABLE #need;
SELECT b.BudgetLineId, SUM(ROUND(i.Quantity * i.UnitPrice, 2)) AS Amount INTO #need
FROM #item i JOIN #pr p ON p.Ref = i.Ref
JOIN dbo.Projects pj ON pj.ProjectCode = p.ProjectCode
JOIN dbo.BudgetLines b ON b.ProjectId = pj.ProjectId AND b.BudgetCode = i.BudgetCode
GROUP BY b.BudgetLineId;
SELECT TOP 1 @msg = N'Budget line ' + b.BudgetCode + N' has only ' + FORMAT(b.ApprovedAmount - b.SpentAmount - b.CommittedAmount, 'N2')
                  + N' ' + RTRIM(b.Currency) + N' available, but the sample requests need ' + FORMAT(n.Amount, 'N2') + N'. Nothing was changed.'
FROM #need n JOIN dbo.BudgetLines b ON b.BudgetLineId = n.BudgetLineId
WHERE n.Amount > b.ApprovedAmount - b.SpentAmount - b.CommittedAmount;
IF @msg IS NOT NULL THROW 50002, @msg, 1;

-- numbers continue after the last PR-2026-nnnn, in date order
DECLARE @base INT = ISNULL((SELECT MAX(TRY_CAST(SUBSTRING(DocNumber, 9, 10) AS INT)) FROM dbo.PurchaseDocuments
                            WHERE DocType = 'PR' AND DocNumber LIKE 'PR-2026-%'), 0);
IF OBJECT_ID('tempdb..#doc') IS NOT NULL DROP TABLE #doc;
SELECT p.Ref,
       N'PR-2026-' + RIGHT(N'0000' + CAST(@base + ROW_NUMBER() OVER (ORDER BY p.DocDate, p.CreatedAt, p.Ref) AS NVARCHAR(10)), 4) AS DocNumber,
       ru.UserId AS CreatorId, a.UserId AS FinalApproverId, CAST(NULL AS INT) AS DocumentId, CAST(NULL AS INT) AS InstanceId
INTO #doc
FROM #pr p
JOIN dbo.Users ru ON ru.Email = p.RequesterEmail
JOIN #approver a ON a.RoleName = p.ApproverRole;
IF @base + (SELECT COUNT(*) FROM #doc) > 9999 THROW 50001, N'More than 9999 PR numbers in 2026.', 1;

-- the requests (Approved: the route below is complete)
INSERT INTO dbo.PurchaseDocuments (DocType, DocNumber, CreatedById, LocationId, DocDate, RequiredByDate, Justification, Priority, Status,
                                   CurrentHolderId, Currency, TotalEstimatedAmount, FulfilmentType, CreatedAt, UpdatedAt)
SELECT 'PR', d.DocNumber, d.CreatorId, l.LocationId, p.DocDate, DATEADD(DAY, 14, p.DocDate), p.Justification, p.Priority, N'Approved',
       NULL, pj.Currency, t.Total, p.FulfilmentType, p.CreatedAt, p.Step3SignedAt
FROM #pr p
JOIN #doc d ON d.Ref = p.Ref
JOIN dbo.Locations l ON l.LocationName = p.LocationName
JOIN dbo.Projects pj ON pj.ProjectCode = p.ProjectCode
CROSS APPLY (SELECT SUM(ROUND(i.Quantity * i.UnitPrice, 2)) AS Total FROM #item i WHERE i.Ref = p.Ref) t;

UPDATE d SET DocumentId = pd.DocumentId
FROM #doc d JOIN dbo.PurchaseDocuments pd ON pd.DocType = 'PR' AND pd.DocNumber = d.DocNumber;

INSERT INTO dbo.PurchaseDocumentItems (DocumentId, LineNumber, BudgetLineId, ItemDescription, Unit, Quantity, EstimatedUnitPrice)
SELECT d.DocumentId, i.LineNumber, b.BudgetLineId, i.ItemDescription, i.Unit, i.Quantity, i.UnitPrice
FROM #item i
JOIN #pr p ON p.Ref = i.Ref
JOIN #doc d ON d.Ref = i.Ref
JOIN dbo.Projects pj ON pj.ProjectCode = p.ProjectCode
JOIN dbo.BudgetLines b ON b.ProjectId = pj.ProjectId AND b.BudgetCode = i.BudgetCode;

-- the last approval commits the estimated value on the budget lines
UPDATE b SET CommittedAmount = b.CommittedAmount + n.Amount
FROM dbo.BudgetLines b JOIN #need n ON n.BudgetLineId = b.BudgetLineId;

-- the approval route: started, signed by the requester, the budget approver and the final approver, completed
INSERT INTO dbo.WorkflowInstances (DocType, DocumentId, TemplateId, Status, CurrentStepOrder, StartedById, StartedAt, CompletedAt)
SELECT 'PR', d.DocumentId, @tpl, N'Completed', NULL, d.CreatorId, p.SubmittedAt, p.Step3SignedAt
FROM #doc d JOIN #pr p ON p.Ref = d.Ref;

UPDATE d SET InstanceId = wi.InstanceId
FROM #doc d JOIN dbo.WorkflowInstances wi ON wi.DocType = 'PR' AND wi.DocumentId = d.DocumentId AND wi.TemplateId = @tpl;

INSERT INTO dbo.WorkflowTasks (InstanceId, StepOrder, StepName, AssignedToId, AssignedById, Status, AssignedAt, OpenedAt, DueAt, CompletedAt, Comments, SignatureImage, SignedAt)
SELECT d.InstanceId, 1, @step1, d.CreatorId, d.CreatorId, N'Approved', DATEADD(MILLISECOND, 1, p.SubmittedAt), DATEADD(MILLISECOND, 1, p.SubmittedAt), NULL,
       DATEADD(MILLISECOND, 1, p.SubmittedAt), NULL, u.SignatureImage, DATEADD(MILLISECOND, 1, p.SubmittedAt)
FROM #doc d JOIN #pr p ON p.Ref = d.Ref JOIN dbo.Users u ON u.UserId = d.CreatorId
UNION ALL
SELECT d.InstanceId, 2, @step2, @budgetApprover, d.CreatorId, N'Approved', DATEADD(MILLISECOND, 2, p.SubmittedAt), p.Step2OpenedAt, NULL,
       p.Step2SignedAt, NULL, u.SignatureImage, p.Step2SignedAt
FROM #doc d JOIN #pr p ON p.Ref = d.Ref JOIN dbo.Users u ON u.UserId = @budgetApprover
UNION ALL
SELECT d.InstanceId, 3, @step3, d.FinalApproverId, @budgetApprover, N'Approved', DATEADD(MILLISECOND, 1, p.Step2SignedAt), p.Step3OpenedAt, NULL,
       p.Step3SignedAt, NULL, u.SignatureImage, p.Step3SignedAt
FROM #doc d JOIN #pr p ON p.Ref = d.Ref JOIN dbo.Users u ON u.UserId = d.FinalApproverId;

INSERT INTO dbo.WorkflowHistory (InstanceId, TaskId, Action, FromUserId, ToUserId, ActionAt, Note)
SELECT h.InstanceId, h.TaskId, h.Action, h.FromUserId, h.ToUserId, h.ActionAt, h.Note
FROM #doc d
JOIN #pr p ON p.Ref = d.Ref
JOIN dbo.WorkflowTasks t1 ON t1.InstanceId = d.InstanceId AND t1.StepOrder = 1
JOIN dbo.WorkflowTasks t2 ON t2.InstanceId = d.InstanceId AND t2.StepOrder = 2
JOIN dbo.WorkflowTasks t3 ON t3.InstanceId = d.InstanceId AND t3.StepOrder = 3
CROSS APPLY (VALUES
    (1, d.InstanceId, NULL,       N'Started',   d.CreatorId,      NULL,              p.SubmittedAt,                              N'PR standard route'),
    (2, d.InstanceId, t1.TaskId,  N'Signed',    d.CreatorId,      NULL,              DATEADD(MILLISECOND, 1, p.SubmittedAt),     @step1),
    (3, d.InstanceId, t2.TaskId,  N'Sent',      d.CreatorId,      @budgetApprover,   DATEADD(MILLISECOND, 2, p.SubmittedAt),     @step2),
    (4, d.InstanceId, t2.TaskId,  N'Opened',    @budgetApprover,  NULL,              p.Step2OpenedAt,                            NULL),
    (5, d.InstanceId, t2.TaskId,  N'Signed',    @budgetApprover,  NULL,              p.Step2SignedAt,                            N'Approved and signed.'),
    (6, d.InstanceId, t3.TaskId,  N'Sent',      @budgetApprover,  d.FinalApproverId, DATEADD(MILLISECOND, 1, p.Step2SignedAt),   @step3),
    (7, d.InstanceId, t3.TaskId,  N'Opened',    d.FinalApproverId, NULL,             p.Step3OpenedAt,                            NULL),
    (8, d.InstanceId, t3.TaskId,  N'Signed',    d.FinalApproverId, NULL,             p.Step3SignedAt,                            N'Approved and signed.'),
    (9, d.InstanceId, NULL,       N'Completed', NULL,             NULL,              DATEADD(MILLISECOND, 1, p.Step3SignedAt),   N'Route complete.')
) AS h(Seq, InstanceId, TaskId, Action, FromUserId, ToUserId, ActionAt, Note)
ORDER BY h.ActionAt, h.Seq;

COMMIT TRANSACTION;

-- Quick check
SELECT (SELECT COUNT(*) FROM #doc) AS RequestsAdded,
       (SELECT COUNT(*) FROM #doc d JOIN dbo.PurchaseDocuments pd ON pd.DocumentId = d.DocumentId WHERE pd.FulfilmentType = 'DirectPurchase') AS DirectPurchase,
       (SELECT COUNT(*) FROM #doc d JOIN dbo.PurchaseDocuments pd ON pd.DocumentId = d.DocumentId WHERE pd.FulfilmentType = 'PO') AS ThroughPO;
SELECT pj.ProjectCode, b.BudgetCode, b.Description, RTRIM(b.Currency) AS Currency, b.ApprovedAmount, b.CommittedAmount, b.SpentAmount,
       b.ApprovedAmount - b.CommittedAmount - b.SpentAmount AS Available
FROM dbo.BudgetLines b JOIN dbo.Projects pj ON pj.ProjectId = b.ProjectId ORDER BY pj.ProjectCode, b.BudgetCode;
GO
