using System.Globalization;
using ClosedXML.Excel;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

public sealed record PayColumn(string Title, bool IsNumber = false, bool IsTotalled = false);

/// <summary>A payroll report as a table: the page shows it and the Excel file holds the same.</summary>
public sealed class PayReport
{
    public string Kind { get; init; } = "";
    public string Title { get; init; } = "";
    public string TitleAr { get; init; } = "";
    public string? Note { get; init; }
    public List<PayColumn> Columns { get; init; } = new();
    /// <summary>The cells: text, decimal, int or null.</summary>
    public List<object?[]> Rows { get; init; } = new();
    /// <summary>One line per currency.</summary>
    public List<object?[]> Totals { get; init; } = new();
}

/// <summary>The reports of a payroll month (alter_41). They read the saved pay sheets, so an approved month always shows the same figures.</summary>
public sealed class PayrollReportService(IDbContextFactory<ErbDbContext> factory, PageAccess pages)
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static readonly (string Kind, string Title, string TitleAr)[] Kinds =
    [
        ("payroll", "Payroll", "كشف الرواتب"),
        ("projects", "Cost by project", "التكلفة حسب المشروع"),
        ("allocations", "Allocations by employee", "توزيع الرواتب على المشاريع"),
        ("service", "Service staff allocations", "توزيع موظفي الخدمات"),
        ("tax", "Income tax", "ضريبة الدخل"),
        ("zakat", "Zakat", "الزكاة"),
        ("nettax", "Net tax to pay", "صافي الضريبة"),
        ("nsi", "Social insurance", "التأمين الاجتماعي"),
        ("bank", "Bank payments", "كشف البنك"),
        ("delegates", "Shared bank accounts", "الحسابات المشتركة"),
        ("reconciliation", "Changes from the month before", "الفروقات عن الشهر السابق")
    ];

    private static readonly CultureInfo En = CultureInfo.InvariantCulture;

    private sealed record Data(PayrollMonth Month, List<PayrollSheet> Sheets, Dictionary<int, string> Offices, string BaseCurrency);

    private static async Task<Data?> LoadAsync(ErbDbContext db, DateOnly month)
    {
        var start = new DateOnly(month.Year, month.Month, 1);
        var row = await db.PayrollMonths.AsNoTracking().FirstOrDefaultAsync(m => m.MonthStart == start);
        if (row is null) return null;
        return new Data(row, await db.PayrollSheets.AsNoTracking().Include(s => s.Items).Where(s => s.MonthId == row.MonthId).OrderBy(s => s.EmployeeName).ToListAsync(),
            await db.Locations.AsNoTracking().ToDictionaryAsync(l => l.LocationId, l => l.LocationName),
            (await db.AccountingSettings.AsNoTracking().Select(s => s.BaseCurrency).FirstOrDefaultAsync())?.Trim() ?? "USD");
    }

    /// <summary>One report of the month, or null when the user may not see it or the month has no payroll.</summary>
    public async Task<PayReport?> GetAsync(string kind, DateOnly month, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await PayrollService.BlockedAsync(db, pages, userId, AppPages.HrPayroll, edit: false) is not null) return null;
        return await LoadAsync(db, month) is { } data ? await BuildAsync(db, kind, data) : null;
    }

    private static async Task<PayReport> BuildAsync(ErbDbContext db, string kind, Data d)
    {
        var info = Kinds.FirstOrDefault(k => k.Kind == kind);
        if (info.Kind is null) info = Kinds[0];
        var office = (PayrollSheet s) => s.LocationId is int l ? d.Offices.GetValueOrDefault(l, "") : "";
        decimal InBase(PayrollSheet s, decimal amount) => Money.Line(amount, s.ExchangeRate);

        PayReport Make(List<PayColumn> columns, List<object?[]> rows, string? note = null)
        {
            var currency = columns.FindIndex(c => c.Title == "Currency");
            var totals = rows.Count == 0 ? [] : rows.GroupBy(r => currency < 0 ? "" : r[currency] as string ?? "").OrderBy(g => g.Key).Select(g =>
            {
                var line = new object?[columns.Count];
                line[0] = "Total";
                if (currency > 0) line[currency] = g.Key;
                for (var i = 1; i < columns.Count; i++) if (columns[i].IsTotalled) line[i] = g.Sum(r => Convert.ToDecimal(r[i] ?? 0m, En));
                return line;
            }).ToList();
            return new PayReport { Kind = info.Kind, Title = info.Title, TitleAr = info.TitleAr, Columns = columns, Rows = rows, Totals = columns.Any(c => c.IsTotalled) ? totals : [], Note = note };
        }
        static PayColumn T(string title) => new(title);
        static PayColumn N(string title) => new(title, true, true);
        static PayColumn P(string title) => new(title, true);

        switch (info.Kind)
        {
            case "projects":
            case "allocations":
            {
                var (parts, missing) = await SplitAsync(db, d);
                var note = missing.Count == 0 ? null : $"No approved timesheet yet, so not divided: {string.Join(", ", missing.Take(15))}{(missing.Count > 15 ? $" and {missing.Count - 15} more" : "")}.";
                if (info.Kind == "allocations")
                    return Make([T("Project"), T("Project name"), T("Code"), T("Employee"), T("Office"), T("Currency"), P("Percent"), N("Salary and allowances"), N("Employer insurance"), N("Cost"), N($"Cost {d.BaseCurrency}")],
                        parts.Select(p => new object?[] { p.Code, p.Name, p.Sheet.EmployeeCode, p.Sheet.EmployeeName, office(p.Sheet), p.Sheet.Currency.Trim(), p.Percent, p.Cost - p.Nsi, p.Nsi, p.Cost, InBase(p.Sheet, p.Cost) }).ToList(), note);
                return Make([T("Project"), T("Project name"), T("Currency"), new("Employees", true), N("Salary and allowances"), N("Employer insurance"), N("Cost"), N($"Cost {d.BaseCurrency}")],
                    parts.GroupBy(p => (p.Code, p.Name, Currency: p.Sheet.Currency.Trim())).OrderBy(g => g.Key.Code)
                        .Select(g => new object?[] { g.Key.Code, g.Key.Name, g.Key.Currency, g.Select(p => p.Sheet.UserId).Distinct().Count(), g.Sum(p => p.Cost - p.Nsi), g.Sum(p => p.Nsi), g.Sum(p => p.Cost), g.Sum(p => InBase(p.Sheet, p.Cost)) }).ToList(), note);
            }
            case "service":
            {
                // service staff work for every project of their office: their cost is shown in the proportions of the programme staff there
                var (parts, _) = await SplitAsync(db, d);
                var rows = new List<object?[]>();
                List<string> none = new();
                foreach (var s in d.Sheets.Where(s => s.StaffGroup == "Service"))
                {
                    var shares = parts.Where(p => p.Sheet.StaffGroup == "Programme" && p.Sheet.LocationId == s.LocationId).GroupBy(p => (p.Code, p.Name))
                        .Select(g => (g.Key, Weight: g.Sum(p => InBase(p.Sheet, p.Cost)))).Where(x => x.Weight > 0).OrderBy(x => x.Key.Code).ToList();
                    if (shares.Count == 0) { none.Add(s.EmployeeName); continue; }
                    var cost = PayrollCalculator.Split(s.Cost, shares.Select(x => x.Weight).ToList());
                    var percent = PayrollCalculator.Split(100m, shares.Select(x => x.Weight).ToList());
                    for (var i = 0; i < shares.Count; i++)
                        rows.Add([s.EmployeeCode, s.EmployeeName, office(s), shares[i].Key.Code, s.Currency.Trim(), percent[i], cost[i], InBase(s, cost[i])]);
                }
                return Make([T("Code"), T("Employee"), T("Office"), T("Project"), T("Currency"), P("Percent"), N("Cost"), N($"Cost {d.BaseCurrency}")], rows,
                    "Service staff divided like the programme staff of the same office. It is a proposal for their timesheets; the budget is charged by the approved timesheet."
                    + (none.Count == 0 ? "" : $" No approved programme timesheet in the office of: {string.Join(", ", none.Take(15))}."));
            }
            case "tax":
                return Make([T("Code"), T("Employee"), T("Office"), T("Currency"), N("Basic salary"), N("Insurance"), N("Taxable amount"), N("Income tax"), N("Allowance tax"), N("Other tax"), N("Total tax"), N($"Total tax {d.BaseCurrency}")],
                    d.Sheets.Select(s => (s, Tax: s.IncomeTax + s.AllowanceTax + s.OtherTax)).Where(x => x.Tax > 0)
                        .Select(x => new object?[] { x.s.EmployeeCode, x.s.EmployeeName, office(x.s), x.s.Currency.Trim(), x.s.Basic, x.s.EmployeeNsi, x.s.TaxableAmount, x.s.IncomeTax, x.s.AllowanceTax, x.s.OtherTax, x.Tax, InBase(x.s, x.Tax) }).ToList());
            case "zakat":
                return Make([T("Code"), T("Employee"), T("Office"), T("Currency"), N("Gross salary"), N("Zakat"), N($"Zakat {d.BaseCurrency}")],
                    d.Sheets.Where(s => s.Zakat > 0).Select(s => new object?[] { s.EmployeeCode, s.EmployeeName, office(s), s.Currency.Trim(), s.Gross, s.Zakat, InBase(s, s.Zakat) }).ToList(),
                    $"Nissab {d.Month.Nissab.ToString("N2", En)} and basic needs {d.Month.BasicNeeds.ToString("N2", En)} {d.BaseCurrency}.");
            case "nettax":
                return Make([T("Code"), T("Employee"), T("Office"), T("Currency"), N("Total tax"), N("Less zakat"), N("Tax to pay"), N($"Tax to pay {d.BaseCurrency}")],
                    d.Sheets.Where(s => s.IncomeTax + s.AllowanceTax + s.OtherTax > 0)
                        .Select(s => new object?[] { s.EmployeeCode, s.EmployeeName, office(s), s.Currency.Trim(), s.IncomeTax + s.AllowanceTax + s.OtherTax, s.Zakat, s.TaxToPay, InBase(s, s.TaxToPay) }).ToList());
            case "nsi":
                return Make([T("Code"), T("Employee"), T("Office"), T("Currency"), N("Gross salary"), N("Employee share"), N("Employer share"), N("Total"), N($"Total {d.BaseCurrency}")],
                    d.Sheets.Where(s => s.EmployeeNsi + s.EmployerNsi > 0)
                        .Select(s => new object?[] { s.EmployeeCode, s.EmployeeName, office(s), s.Currency.Trim(), s.Gross, s.EmployeeNsi, s.EmployerNsi, s.EmployeeNsi + s.EmployerNsi, InBase(s, s.EmployeeNsi) + InBase(s, s.EmployerNsi) }).ToList());
            case "bank":
                return Make([T("Code"), T("Employee"), T("Bank"), T("Branch"), T("Account"), T("Account in the name of"), T("Currency"), N("Net pay"), N($"Net pay {d.BaseCurrency}")],
                    d.Sheets.OrderBy(s => s.BankAccount is null ? 1 : 0).ThenBy(s => s.BankName).ThenBy(s => s.EmployeeName)
                        .Select(s => new object?[] { s.EmployeeCode, s.EmployeeName, s.BankName, s.BankBranch, s.BankAccount, s.AccountHolder ?? s.EmployeeName, s.Currency.Trim(), s.Net, InBase(s, s.Net) }).ToList(),
                    d.Sheets.Any(s => s.BankAccount is null) ? "The employees at the end have no bank account entered." : null);
            case "delegates":
                return Make([T("Account"), T("Bank"), T("Account in the name of"), T("Code"), T("Employee"), T("Currency"), N("Net pay"), N($"Net pay {d.BaseCurrency}")],
                    d.Sheets.Where(s => s.BankAccount is not null).GroupBy(s => s.BankAccount!.Replace(" ", "").ToUpperInvariant())
                        .Where(g => g.Count() > 1 || g.Any(s => s.AccountHolder is { } h && !string.Equals(h, s.EmployeeName, StringComparison.OrdinalIgnoreCase))).SelectMany(g => g)
                        .Select(s => new object?[] { s.BankAccount, s.BankName, s.AccountHolder ?? s.EmployeeName, s.EmployeeCode, s.EmployeeName, s.Currency.Trim(), s.Net, InBase(s, s.Net) }).ToList(),
                    "Accounts used by more than one employee, or in the name of somebody else.");
            case "reconciliation":
                return await ReconciliationAsync(db, d, office, Make);
            default:
            {
                List<(int Id, string Name)> Types(string k) => d.Sheets.SelectMany(s => s.Items).Where(i => i.Kind == k).GroupBy(i => i.ItemId).Select(g => (g.Key, g.First().Name)).OrderBy(x => x.Key).ToList();
                List<(int Id, string Name)> allowances = Types(PayrollItem.Allowance), deductions = Types(PayrollItem.Deduction), taxes = Types(PayrollItem.Tax);
                static object? Item(PayrollSheet s, int id) => s.Items.FirstOrDefault(i => i.ItemId == id)?.Amount ?? 0m;
                List<PayColumn> columns = [T("Code"), T("Employee"), T("Job title"), T("Office"), T("Group"), T("Currency"), P("Salary"), P("Days"), N("Gross"), N("Cost of living"), N("Transport"), N("Basic")];
                columns.AddRange(allowances.Select(a => N(a.Name)));
                columns.AddRange([N("Total allowances"), N("Insurance"), N("Income tax"), N("Allowance tax")]);
                columns.AddRange(taxes.Select(a => N(a.Name)));
                columns.AddRange([N("Zakat"), N("Tax to pay")]);
                columns.AddRange(deductions.Select(a => N(a.Name)));
                columns.AddRange([N("Total deductions"), N("Net pay"), N("Employer insurance"), N("Cost")]);
                return Make(columns, d.Sheets.Select(s => (object?[])
                [
                    s.EmployeeCode, s.EmployeeName, s.JobTitle, office(s), s.StaffGroup, s.Currency.Trim(), s.MonthlySalary, s.PaidDays, s.Gross, s.CostOfLiving, s.Transport, s.Basic,
                    .. allowances.Select(a => Item(s, a.Id)), s.Allowances, s.EmployeeNsi, s.IncomeTax, s.AllowanceTax, .. taxes.Select(a => Item(s, a.Id)), s.Zakat, s.TaxToPay,
                    .. deductions.Select(a => Item(s, a.Id)), s.TotalDeductions, s.Net, s.EmployerNsi, s.Cost
                ]).ToList(), "Cost of living and transport are parts of the gross salary. Tax to pay is the tax less zakat.");
            }
        }
    }

    private sealed record Part(PayrollSheet Sheet, string Code, string Name, decimal Percent, decimal Cost, decimal Nsi);

    /// <summary>The cost of every employee divided by the approved timesheet of the month.</summary>
    private static async Task<(List<Part> Parts, List<string> Missing)> SplitAsync(ErbDbContext db, Data d)
    {
        var (year, month) = (d.Month.MonthStart.Year, d.Month.MonthStart.Month);
        var rows = await (from a in db.TsAllocations.AsNoTracking()
                          join t in db.TsTimesheets.AsNoTracking() on a.TimesheetId equals t.TimesheetId
                          join p in db.Projects.AsNoTracking() on a.ProjectId equals p.ProjectId
                          where t.Year == year && t.Month == month && (t.Status == "Approved" || t.Status == "Locked")
                          orderby a.AllocationId
                          select new { t.UserId, a, p.ProjectCode, p.ProjectName }).ToListAsync();
        var byUser = rows.ToLookup(r => r.UserId);
        var parts = new List<Part>();
        List<string> missing = new();
        foreach (var s in d.Sheets)
        {
            var mine = byUser[s.UserId].ToList();
            var weights = PayrollLinks.Weights(mine.Select(r => r.a).ToList());
            if (weights.Sum() <= 0) { missing.Add(s.EmployeeName); continue; }
            var cost = PayrollCalculator.Split(s.Cost, weights);
            var nsi = PayrollCalculator.Split(s.EmployerNsi, weights);
            var percent = PayrollCalculator.Split(100m, weights);
            for (var i = 0; i < mine.Count; i++)
                if (weights[i] > 0) parts.Add(new Part(s, mine[i].ProjectCode, mine[i].ProjectName, percent[i], cost[i], nsi[i]));
        }
        return (parts.OrderBy(p => p.Code).ThenBy(p => p.Sheet.EmployeeName).ToList(), missing);
    }

    private static async Task<PayReport> ReconciliationAsync(ErbDbContext db, Data d, Func<PayrollSheet, string> office, Func<List<PayColumn>, List<object?[]>, string?, PayReport> make)
    {
        // by date, so January follows December of the year before
        var before = await db.PayrollMonths.AsNoTracking().Where(m => m.MonthStart < d.Month.MonthStart && m.Status != PayrollMonth.Draft).OrderByDescending(m => m.MonthStart).FirstOrDefaultAsync();
        List<PayColumn> columns = [new("Code"), new("Employee"), new("Office"), new("State"), new("Currency"), new("Net before", true, true), new("Net now", true, true), new("Difference", true, true), new("What changed")];
        if (before is null) return make(columns, new(), "There is no earlier payroll month to compare with.");
        var old = await db.PayrollSheets.AsNoTracking().Include(s => s.Items).Where(s => s.MonthId == before.MonthId).ToDictionaryAsync(s => s.UserId);
        var now = d.Sheets.ToDictionary(s => s.UserId);
        var rows = new List<object?[]>();
        foreach (var id in old.Keys.Union(now.Keys))
        {
            var (a, b) = (old.GetValueOrDefault(id), now.GetValueOrDefault(id));
            var changes = new List<string>();
            var otherCurrency = a is not null && b is not null && a.Currency.Trim() != b.Currency.Trim();
            if (a is not null && b is not null)
            {
                void Add(string name, decimal x, decimal y) { if (x != y) changes.Add($"{name} {x.ToString("N2", En)} to {y.ToString("N2", En)}"); }
                if (otherCurrency) changes.Add($"Currency {a.Currency.Trim()} to {b.Currency.Trim()}");
                Add("Salary", a.MonthlySalary, b.MonthlySalary);
                if (a.PaidDays != b.PaidDays) changes.Add($"Days {a.PaidDays} to {b.PaidDays}");
                foreach (var item in a.Items.Concat(b.Items).DistinctBy(i => i.ItemId).OrderBy(i => i.ItemId))
                    Add(item.Name, a.Items.FirstOrDefault(i => i.ItemId == item.ItemId)?.Amount ?? 0m, b.Items.FirstOrDefault(i => i.ItemId == item.ItemId)?.Amount ?? 0m);
                Add("Insurance", a.EmployeeNsi, b.EmployeeNsi);
                Add("Tax to pay", a.TaxToPay, b.TaxToPay);
                Add("Zakat", a.Zakat, b.Zakat);
                if (changes.Count == 0 && a.Net == b.Net) continue;
            }
            var s = b ?? a!;
            var state = a is null ? "New" : b is null ? "Left" : "Changed";
            if (otherCurrency)
            {
                rows.Add([s.EmployeeCode, s.EmployeeName, office(s), state, a!.Currency.Trim(), a.Net, 0m, -a.Net, string.Join("; ", changes)]);
                rows.Add([s.EmployeeCode, s.EmployeeName, office(s), state, b!.Currency.Trim(), 0m, b.Net, b.Net, ""]);
            }
            else rows.Add([s.EmployeeCode, s.EmployeeName, office(s), state, s.Currency.Trim(), a?.Net ?? 0m, b?.Net ?? 0m, (b?.Net ?? 0m) - (a?.Net ?? 0m), string.Join("; ", changes)]);
        }
        return make(columns, rows.OrderBy(r => r[3] as string == "New" ? 0 : r[3] as string == "Left" ? 1 : 2).ThenBy(r => r[1] as string).ToList(),
                    $"Compared with {PayrollService.MonthName(before.MonthStart)}. Employees without a change are not listed.");
    }

    // ============================================================ Excel

    /// <summary>The month as an Excel file: one report, or all of them on their own sheets.</summary>
    public async Task<(byte[] Bytes, string FileName)?> ExcelAsync(string? kind, DateOnly month, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await PayrollService.BlockedAsync(db, pages, userId, AppPages.HrPayroll, edit: false) is not null) return null;
        if (await LoadAsync(db, month) is not { } data) return null;
        var kinds = Kinds.Where(k => string.IsNullOrEmpty(kind) || k.Kind == kind).Select(k => k.Kind).ToList();
        if (kinds.Count == 0) return null;
        using var workbook = new XLWorkbook();
        foreach (var k in kinds) AddSheet(workbook, await BuildAsync(db, k, data), data.Month);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return (stream.ToArray(), $"payroll-{data.Month.MonthStart:yyyy-MM}{(kinds.Count == 1 ? "-" + kinds[0] : "")}.xlsx");
    }

    private static void AddSheet(XLWorkbook workbook, PayReport r, PayrollMonth month)
    {
        var ws = workbook.Worksheets.Add(r.Title.Length > 31 ? r.Title[..31] : r.Title);
        ws.Cell(1, 1).Value = $"{r.Title}, {PayrollService.MonthName(month.MonthStart)}{(month.Status == PayrollMonth.Approved ? "" : " (not approved)")}";
        ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        if (r.Note is not null) ws.Cell(2, 1).Value = r.Note;
        const int head = 4;
        for (var c = 0; c < r.Columns.Count; c++) ws.Cell(head, c + 1).Value = r.Columns[c].Title;
        var heading = ws.Range(head, 1, head, r.Columns.Count);
        heading.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#BDD7EE"));
        var row = head + 1;
        foreach (var line in r.Rows.Concat(r.Totals))
        {
            for (var c = 0; c < line.Length; c++)
            {
                var cell = ws.Cell(row, c + 1);
                // text is set as text: an account number keeps its zeros and nothing runs as a formula
                switch (line[c])
                {
                    case decimal v: cell.Value = v; cell.Style.NumberFormat.Format = "#,##0.00"; break;
                    case int v: cell.Value = v; break;
                    case string v: cell.SetValue(v); cell.Style.NumberFormat.Format = "@"; break;
                }
            }
            if (row - head > r.Rows.Count) ws.Range(row, 1, row, r.Columns.Count).Style.Font.SetBold().Border.SetTopBorder(XLBorderStyleValues.Thin);
            row++;
        }
        ws.SheetView.FreezeRows(head);
        ws.Columns(1, r.Columns.Count).AdjustToContents(head, Math.Min(row, head + 200), 8, 45);
    }
}
