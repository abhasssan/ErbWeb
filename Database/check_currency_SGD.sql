/* READ-ONLY: changes nothing. Shows where the mistyped currency SGD is used (it should be SDG).
   In SSMS, connect to the server, choose the ErbWeb database in the toolbar, and press Execute. */
SET NOCOUNT ON;
DECLARE @bad NCHAR(3) = N'SGD', @good NCHAR(3) = N'SDG', @sql NVARCHAR(MAX) = N'';

SELECT DB_NAME() AS DatabaseName, BaseCurrency FROM dbo.AccountingSettings;

-- 1. every table with a currency column
SELECT @sql = @sql + CASE WHEN @sql = N'' THEN N'' ELSE N' UNION ALL ' END
    + N'SELECT N''' + t.name + N'.' + c.name + N''' AS Place, SUM(CASE WHEN ' + QUOTENAME(c.name) + N' = @bad THEN 1 ELSE 0 END) AS SGD_rows, '
    + N'SUM(CASE WHEN ' + QUOTENAME(c.name) + N' = @good THEN 1 ELSE 0 END) AS SDG_rows FROM '
    + QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name)
FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id
WHERE c.name LIKE N'%Currency%' AND TYPE_NAME(c.system_type_id) IN (N'nchar', N'nvarchar', N'char', N'varchar');
SET @sql = N'SELECT * FROM (' + @sql + N') x WHERE SGD_rows > 0 OR SDG_rows > 0 ORDER BY Place';
EXEC sp_executesql @sql, N'@bad NCHAR(3), @good NCHAR(3)', @bad, @good;

-- 2. the rates (compare them with your real SDG rate)
SELECT 'Project' AS Kind, ProjectCode AS Code, Currency, ExchangeRate FROM dbo.Projects WHERE Currency IN (@bad, @good)
UNION ALL SELECT 'Budget line', BudgetCode, Currency, ExchangeRate FROM dbo.BudgetLines WHERE Currency IN (@bad, @good)
UNION ALL SELECT 'Advance', AdvanceNumber, Currency, ExchangeRate FROM dbo.Advances WHERE Currency IN (@bad, @good);

-- 3. documents in SGD by status (Paid or Posted ones must not be edited directly)
SELECT DocType AS Kind, Status, COUNT(*) AS Documents FROM dbo.PurchaseDocuments WHERE Currency = @bad GROUP BY DocType, Status
UNION ALL SELECT 'Advance', Status, COUNT(*) FROM dbo.Advances WHERE Currency = @bad GROUP BY Status
UNION ALL SELECT 'Payment voucher', Status, COUNT(*) FROM dbo.PaymentVouchers WHERE Currency = @bad GROUP BY Status
UNION ALL SELECT 'Journal entry', j.Status, COUNT(DISTINCT j.JEId) FROM dbo.JournalEntries j
          JOIN dbo.JournalEntryLines l ON l.JEId = j.JEId WHERE l.Currency = @bad GROUP BY j.Status;
