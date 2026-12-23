using System.Globalization;
using System.Text;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// ---------------------------------------------------------------- office expenses

/// <param name="Office">All offices, the main office or a location id. A user limited to a location always gets that one.</param>
public sealed record ExpenseReportFilter(DateOnly From, DateOnly To, int? ProjectId, int Office);

/// <summary>One posted journal line on an expense account. Amounts are debit minus credit, so a reversal is negative.</summary>
public sealed class OfficeExpenseLine
{
    public DateOnly Date { get; set; }
    public string JENumber { get; set; } = "";
    public string JEType { get; set; } = "";
    public int LineNumber { get; set; }
    public string Office { get; set; } = "";
    public string Account { get; set; } = "";
    public string Project { get; set; } = "";
    public string BudgetCode { get; set; } = "";
    public string? Description { get; set; }
    public string? Supplier { get; set; }
    public string? Employee { get; set; }
    public string? Source { get; set; }
    public string Currency { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal AmountBase { get; set; }
    public string Month => Date.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    public string BudgetLine => Project.Length == 0 ? "(no project)" : BudgetCode.Length == 0 ? $"{Project} (no budget line)" : $"{Project} / {BudgetCode}";
}

public sealed record ExpenseGroup(string Name, decimal AmountBase, int Entries);

public sealed class ExpenseReport
{
    public bool Allowed { get; set; }
    public bool OfficeFixed { get; set; }
    public string OfficeName { get; set; } = "";
    public string BaseCurrency { get; set; } = "USD";
    public List<OfficeExpenseLine> Lines { get; set; } = new();
    public decimal TotalBase => Lines.Sum(l => l.AmountBase);
    public List<ExpenseGroup> ByMonth => Group(l => l.Month).OrderBy(g => g.Name).ToList();
    public List<ExpenseGroup> ByAccount => Group(l => l.Account).OrderByDescending(g => g.AmountBase).ToList();
    public List<ExpenseGroup> ByBudgetLine => Group(l => l.BudgetLine).OrderBy(g => g.Name).ToList();
    public List<ExpenseGroup> BySupplier => Group(l => l.Supplier ?? "(no supplier: advances and manual entries)").OrderByDescending(g => g.AmountBase).ToList();
    public List<ExpenseGroup> ByOffice => Group(l => l.Office).OrderBy(g => g.Name).ToList();

    private IEnumerable<ExpenseGroup> Group(Func<OfficeExpenseLine, string> key) =>
        Lines.GroupBy(key).Select(g => new ExpenseGroup(g.Key, g.Sum(l => l.AmountBase), g.Select(l => l.JENumber).Distinct().Count()));
}

// ---------------------------------------------------------------- branch cash

/// <param name="Office">A branch, or <see cref="Offices.AllOffices"/> for every branch.</param>
public sealed record CashReportFilter(DateOnly From, DateOnly To, int Office);

/// <summary>One posted movement of a cash box, in the box's currency.</summary>
public sealed record CashMovement(DateOnly Date, string JENumber, string JEType, string? Description, string? Payee, string? Source,
                                  decimal In, decimal Out, decimal Balance);

/// <summary>Cash that has moved but is not in the books yet: no posted journal entry.</summary>
public sealed record PendingCash(DateOnly Date, string Number, string What, string? Payee, decimal In, decimal Out);

public sealed class CashBoxStatement
{
    public string Office { get; set; } = "";
    public string Currency { get; set; } = "";
    public string Account { get; set; } = "";
    public decimal Opening { get; set; }
    public List<CashMovement> Movements { get; set; } = new();
    public decimal Received => Movements.Sum(m => m.In);
    public decimal PaidOut => Movements.Sum(m => m.Out);
    public decimal Remaining => Opening + Received - PaidOut;
    /// <summary>The balance of every posted entry, whatever its date.</summary>
    public decimal PostedBalance { get; set; }
    public List<PendingCash> Pending { get; set; } = new();
    public decimal ExpectedNow => PostedBalance + Pending.Sum(p => p.In - p.Out);
}

public sealed class CashReport
{
    public bool Allowed { get; set; }
    public bool OfficeFixed { get; set; }
    public string OfficeName { get; set; } = "";
    public List<CashBoxStatement> Boxes { get; set; } = new();
}

/// <summary>
/// The reports of one office, for finance officers: expenses by the office on each journal line, and the branch cash
/// boxes by their cash accounts. Both use posted journal entries (a reversed entry stays in; its reversal cancels it).
/// A user limited to a location always gets that location (see Offices.ViewAsync).
/// </summary>
public sealed class OfficeReportService(IDbContextFactory<ErbDbContext> factory)
{
    public async Task<List<(int Id, string Label)>> GetProjectsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.Projects.AsNoTracking().OrderBy(p => p.ProjectCode).Select(p => new { p.ProjectId, p.ProjectCode, p.ProjectName }).ToListAsync();
        return rows.Select(p => (p.ProjectId, $"{p.ProjectCode} - {p.ProjectName}")).ToList();
    }

    public async Task<OfficeView> GetViewAsync(int userId, int requested)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await Offices.ViewAsync(db, userId, requested);
    }

    public async Task<List<OfficeOption>> GetBranchesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await Offices.BranchesAsync(db);
    }

    public async Task<ExpenseReport> GetExpensesAsync(ExpenseReportFilter filter, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var view = await Offices.ViewAsync(db, userId, filter.Office);
        var report = new ExpenseReport
        {
            Allowed = view.Allowed, OfficeFixed = view.Fixed, OfficeName = view.Name,
            BaseCurrency = (await db.AccountingSettings.AsNoTracking().Select(s => s.BaseCurrency).FirstOrDefaultAsync())?.Trim() ?? "USD"
        };
        if (!view.Allowed) return report;

        var mainIds = await Offices.MainIdsAsync(db);
        var query = from l in db.JournalEntryLines.AsNoTracking().ForOffice(view.Office, mainIds)
                    join j in db.JournalEntries.AsNoTracking() on l.JEId equals j.JEId
                    join a in db.ChartOfAccounts.AsNoTracking() on l.AccountId equals a.AccountId
                    where a.AccountType == "Expense" && (j.Status == "Posted" || j.Status == "Reversed")
                          && j.EntryDate >= filter.From && j.EntryDate <= filter.To
                    select new { Line = l, Entry = j, a.AccountCode, a.AccountName };
        if (filter.ProjectId is int projectId) query = query.Where(x => x.Line.ProjectId == projectId);
        var rows = await query.OrderBy(x => x.Entry.EntryDate).ThenBy(x => x.Entry.JEId).ThenBy(x => x.Line.LineNumber).ToListAsync();

        var offices = await Offices.NamesAsync(db);
        var projects = await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.ProjectId, p => p.ProjectCode);
        var budgetIds = rows.Where(r => r.Line.BudgetLineId != null).Select(r => r.Line.BudgetLineId!.Value).Distinct().ToList();
        var budgets = await db.BudgetLines.AsNoTracking().Where(b => budgetIds.Contains(b.BudgetLineId))
            .ToDictionaryAsync(b => b.BudgetLineId, b => b.BudgetCode);
        var suppliers = await SupplierNamesAsync(db, rows.Select(r => r.Line.SupplierId));
        var employees = await UserNamesAsync(db, rows.Select(r => r.Line.EmployeeId));
        var sources = await SourceNumbersAsync(db, rows.Select(r => r.Entry).DistinctBy(e => e.JEId).ToList());

        report.Lines = rows.Select(r => new OfficeExpenseLine
        {
            Date = r.Entry.EntryDate, JENumber = r.Entry.JENumber, JEType = r.Entry.JEType, LineNumber = r.Line.LineNumber,
            Office = Offices.NameOf(r.Line.LocationId, offices, mainIds),
            Account = $"{r.AccountCode.Trim()} {r.AccountName}",
            Project = r.Line.ProjectId is int p ? projects.GetValueOrDefault(p, "") : "",
            BudgetCode = r.Line.BudgetLineId is int b ? budgets.GetValueOrDefault(b, "") : "",
            Description = r.Line.Description ?? r.Entry.Description,
            Supplier = r.Line.SupplierId is int s ? suppliers.GetValueOrDefault(s) : null,
            Employee = r.Line.EmployeeId is int e ? employees.GetValueOrDefault(e) : null,
            Source = sources.GetValueOrDefault(r.Entry.JEId),
            Currency = r.Line.Currency.Trim(),
            Amount = r.Line.DebitAmount - r.Line.CreditAmount,
            AmountBase = r.Line.DebitBase - r.Line.CreditBase
        }).ToList();
        return report;
    }

    public async Task<CashReport> GetCashAsync(CashReportFilter filter, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var view = await Offices.ViewAsync(db, userId, filter.Office);
        var report = new CashReport
        {
            Allowed = view.Allowed, OfficeFixed = view.Fixed,
            OfficeName = !view.Fixed && view.Office == Offices.AllOffices ? "All branches" : view.Name
        };
        if (!view.Allowed) return report;

        var boxQuery = db.PaymentAccounts.AsNoTracking().Where(a => a.PaymentMethod == CashBoxes.Method && a.LocationId != null);
        if (view.Office != Offices.AllOffices) boxQuery = boxQuery.Where(a => a.LocationId == view.Office);
        var boxes = await boxQuery.ToListAsync();
        var names = await Offices.NamesAsync(db);
        var accountIds = boxes.Select(b => b.AccountId).Distinct().ToList();
        var accounts = await db.ChartOfAccounts.AsNoTracking().Where(a => accountIds.Contains(a.AccountId))
            .ToDictionaryAsync(a => a.AccountId, a => $"{a.AccountCode.Trim()} {a.AccountName}");

        foreach (var box in boxes.OrderBy(b => names.GetValueOrDefault(b.LocationId!.Value, "")).ThenBy(b => b.Currency))
        {
            var currency = box.Currency.Trim();
            // the whole account belongs to the box, whatever office a line shows
            var rows = await (from l in db.JournalEntryLines.AsNoTracking()
                              join j in db.JournalEntries.AsNoTracking() on l.JEId equals j.JEId
                              where l.AccountId == box.AccountId && l.Currency == currency && (j.Status == "Posted" || j.Status == "Reversed")
                              orderby j.EntryDate, j.JEId, l.LineNumber
                              select new { Line = l, Entry = j }).ToListAsync();
            var inPeriod = rows.Where(r => r.Entry.EntryDate >= filter.From && r.Entry.EntryDate <= filter.To).ToList();
            var suppliers = await SupplierNamesAsync(db, inPeriod.Select(r => r.Line.SupplierId));
            var employees = await UserNamesAsync(db, inPeriod.Select(r => r.Line.EmployeeId));
            var sources = await SourceNumbersAsync(db, inPeriod.Select(r => r.Entry).DistinctBy(e => e.JEId).ToList());

            var statement = new CashBoxStatement
            {
                Office = names.GetValueOrDefault(box.LocationId!.Value, ""), Currency = currency,
                Account = accounts.GetValueOrDefault(box.AccountId, ""),
                Opening = rows.Where(r => r.Entry.EntryDate < filter.From).Sum(r => r.Line.DebitAmount - r.Line.CreditAmount),
                PostedBalance = rows.Sum(r => r.Line.DebitAmount - r.Line.CreditAmount),
                Pending = await PendingCashAsync(db, box.LocationId!.Value, currency)
            };
            var balance = statement.Opening;
            foreach (var r in inPeriod)
            {
                balance += r.Line.DebitAmount - r.Line.CreditAmount;
                statement.Movements.Add(new CashMovement(r.Entry.EntryDate, r.Entry.JENumber, r.Entry.JEType,
                    r.Entry.Description ?? r.Line.Description,
                    r.Line.SupplierId is int s ? suppliers.GetValueOrDefault(s) : r.Line.EmployeeId is int e ? employees.GetValueOrDefault(e) : null,
                    sources.GetValueOrDefault(r.Entry.JEId), r.Line.DebitAmount, r.Line.CreditAmount, balance));
            }
            report.Boxes.Add(statement);
        }
        return report;
    }

    /// <summary>
    /// Cash vouchers paid from a branch box, and cash refunds received into it, that have no posted journal entry.
    /// </summary>
    public static async Task<List<PendingCash>> PendingCashAsync(ErbDbContext db, int locationId, string currency)
    {
        var vouchers = await db.PaymentVouchers.AsNoTracking()
            .Where(v => (v.Status == "Paid" || v.Status == "Closed") && v.PaymentMethod == CashBoxes.Method
                        && v.CashLocationId == locationId && v.Currency == currency
                        && !db.JournalEntries.Any(j => j.PVId == v.PVId && j.Status == "Posted"))
            .Select(v => new { v.PVNumber, v.PVDate, v.PaymentDate, v.GrossAmount, v.TaxWithheld, v.SupplierId, v.AdvanceId, v.PayeeUserId, v.PayeeName })
            .ToListAsync();
        var refunds = await db.AdvanceSettlements.AsNoTracking()
            .Where(s => s.Status == "Closed" && s.RefundMethod == CashBoxes.Method && s.RefundCashLocationId == locationId
                        && s.Currency == currency && s.RefundAmount > 0
                        && !db.JournalEntries.Any(j => j.SettlementId == s.SettlementId && j.Status == "Posted"))
            .Select(s => new { s.SettlementNumber, s.RefundDate, s.SettlementDate, s.RefundAmount, s.AdvanceId })
            .ToListAsync();

        var advanceIds = vouchers.Where(v => v.AdvanceId != null).Select(v => v.AdvanceId!.Value)
            .Concat(refunds.Select(r => r.AdvanceId)).Distinct().ToList();
        var requesters = await db.Advances.AsNoTracking().Where(a => advanceIds.Contains(a.AdvanceId))
            .ToDictionaryAsync(a => a.AdvanceId, a => a.RequesterId);
        // a direct voucher can pay an employee or another payee by name
        var employees = await UserNamesAsync(db, requesters.Values.Select(v => (int?)v).Concat(vouchers.Select(v => v.PayeeUserId)));
        var suppliers = await SupplierNamesAsync(db, vouchers.Select(v => v.SupplierId));
        string? Employee(int advanceId) => requesters.TryGetValue(advanceId, out var u) ? employees.GetValueOrDefault(u) : null;

        return vouchers.Select(v => new PendingCash(v.PaymentDate ?? v.PVDate, v.PVNumber, "Payment",
                v.AdvanceId is int a ? Employee(a) : v.SupplierId is int s ? suppliers.GetValueOrDefault(s)
                : v.PayeeUserId is int pu ? employees.GetValueOrDefault(pu) : v.PayeeName,
                0m, v.GrossAmount - v.TaxWithheld))
            .Concat(refunds.Select(r => new PendingCash(r.RefundDate ?? r.SettlementDate, r.SettlementNumber, "Unspent advance returned",
                Employee(r.AdvanceId), r.RefundAmount ?? 0m, 0m)))
            .OrderBy(p => p.Date).ThenBy(p => p.Number).ToList();
    }

    // ------------------------------------------------------------ names

    private static async Task<Dictionary<int, string>> SupplierNamesAsync(ErbDbContext db, IEnumerable<int?> ids)
    {
        var wanted = ids.Where(i => i != null).Select(i => i!.Value).Distinct().ToList();
        return wanted.Count == 0 ? new()
            : await db.Suppliers.AsNoTracking().Where(s => wanted.Contains(s.SupplierId)).ToDictionaryAsync(s => s.SupplierId, s => s.SupplierName);
    }

    private static async Task<Dictionary<int, string>> UserNamesAsync(ErbDbContext db, IEnumerable<int?> ids)
    {
        var wanted = ids.Where(i => i != null).Select(i => i!.Value).Distinct().ToList();
        return wanted.Count == 0 ? new()
            : await db.Users.AsNoTracking().Where(u => wanted.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);
    }

    /// <summary>The voucher or settlement number of each entry; a reversal shows the one of the entry it reverses.</summary>
    private static async Task<Dictionary<int, string?>> SourceNumbersAsync(ErbDbContext db, List<JournalEntry> entries)
    {
        var originalIds = entries.Where(e => e.ReversalOfJEId != null).Select(e => e.ReversalOfJEId!.Value).Distinct().ToList();
        var originals = originalIds.Count == 0 ? new Dictionary<int, JournalEntry>()
            : await db.JournalEntries.AsNoTracking().Where(j => originalIds.Contains(j.JEId)).ToDictionaryAsync(j => j.JEId);
        var sources = entries.ToDictionary(e => e.JEId,
            e => e.ReversalOfJEId is int r && originals.TryGetValue(r, out var o) ? o : e);

        var pvIds = sources.Values.Where(e => e.PVId != null).Select(e => e.PVId!.Value).Distinct().ToList();
        var vouchers = await db.PaymentVouchers.AsNoTracking().Where(v => pvIds.Contains(v.PVId)).ToDictionaryAsync(v => v.PVId, v => v.PVNumber);
        var seIds = sources.Values.Where(e => e.SettlementId != null).Select(e => e.SettlementId!.Value).Distinct().ToList();
        var settlements = await db.AdvanceSettlements.AsNoTracking().Where(s => seIds.Contains(s.SettlementId))
            .ToDictionaryAsync(s => s.SettlementId, s => s.SettlementNumber);

        return sources.ToDictionary(x => x.Key, x => x.Value.PVId is int pv ? vouchers.GetValueOrDefault(pv)
            : x.Value.SettlementId is int se ? settlements.GetValueOrDefault(se) : null);
    }

    // ------------------------------------------------------------ CSV (opens in Excel)

    public async Task<byte[]?> BuildExpenseCsvAsync(ExpenseReportFilter filter, int userId)
    {
        var report = await GetExpensesAsync(filter, userId);
        if (!report.Allowed) return null;
        var b = report.BaseCurrency;
        var sb = new StringBuilder();
        sb.AppendLine(Csv($"Expenses of {report.OfficeName}, {filter.From:yyyy-MM-dd} to {filter.To:yyyy-MM-dd}, posted journal entries"));
        sb.AppendLine(string.Join(",", $"Total ({b})", Number(report.TotalBase)));

        void Section(string title, List<ExpenseGroup> groups)
        {
            sb.AppendLine();
            sb.AppendLine(string.Join(",", Csv(title), "Entries", $"Amount ({b})"));
            foreach (var g in groups) sb.AppendLine(string.Join(",", Csv(g.Name), g.Entries.ToString(CultureInfo.InvariantCulture), Number(g.AmountBase)));
        }
        Section("Month", report.ByMonth);
        Section("Expense account", report.ByAccount);
        Section("Project and budget line", report.ByBudgetLine);
        Section("Supplier", report.BySupplier);
        if (!report.OfficeFixed && filter.Office == Offices.AllOffices) Section("Office", report.ByOffice);

        sb.AppendLine();
        sb.AppendLine(string.Join(",", "Date", "Month", "Entry", "Type", "Line", "Office", "Account", "Project", "Budget line", "Description",
            "Supplier", "Employee", "Source", "Currency", "Amount", $"Amount ({b})"));
        foreach (var l in report.Lines)
            sb.AppendLine(string.Join(",", l.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), l.Month, Csv(l.JENumber), Csv(l.JEType),
                l.LineNumber.ToString(CultureInfo.InvariantCulture), Csv(l.Office), Csv(l.Account), Csv(l.Project), Csv(l.BudgetCode), Csv(l.Description),
                Csv(l.Supplier), Csv(l.Employee), Csv(l.Source), Csv(l.Currency), Number(l.Amount), Number(l.AmountBase)));
        return Bytes(sb);
    }

    public async Task<byte[]?> BuildCashCsvAsync(CashReportFilter filter, int userId)
    {
        var report = await GetCashAsync(filter, userId);
        if (!report.Allowed) return null;
        var sb = new StringBuilder();
        sb.AppendLine(Csv($"Branch cash: {report.OfficeName}, {filter.From:yyyy-MM-dd} to {filter.To:yyyy-MM-dd}"));
        foreach (var box in report.Boxes)
        {
            sb.AppendLine();
            sb.AppendLine(Csv($"{box.Office} - {box.Currency} - {box.Account}"));
            sb.AppendLine(string.Join(",", "Opening", Number(box.Opening)));
            sb.AppendLine(string.Join(",", "Received", Number(box.Received)));
            sb.AppendLine(string.Join(",", "Paid out", Number(box.PaidOut)));
            sb.AppendLine(string.Join(",", "Remaining (posted)", Number(box.Remaining)));
            sb.AppendLine(string.Join(",", "Date", "Entry", "Type", "Description", "Payee", "Source", "In", "Out", "Balance"));
            foreach (var m in box.Movements)
                sb.AppendLine(string.Join(",", m.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Csv(m.JENumber), Csv(m.JEType),
                    Csv(m.Description), Csv(m.Payee), Csv(m.Source), Number(m.In), Number(m.Out), Number(m.Balance)));
            sb.AppendLine();
            sb.AppendLine(Csv("Waiting to be posted (all dates)"));
            sb.AppendLine(string.Join(",", "Date", "Document", "What", "Payee", "In", "Out"));
            foreach (var p in box.Pending)
                sb.AppendLine(string.Join(",", p.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Csv(p.Number), Csv(p.What),
                    Csv(p.Payee), Number(p.In), Number(p.Out)));
            sb.AppendLine(string.Join(",", "Posted balance (all dates)", Number(box.PostedBalance)));
            sb.AppendLine(string.Join(",", "Expected cash in the box now", Number(box.ExpectedNow)));
        }
        return Bytes(sb);
    }

    private static byte[] Bytes(StringBuilder sb) => new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble()
        .Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();

    private static string Number(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if ("=+-@\t\r".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
