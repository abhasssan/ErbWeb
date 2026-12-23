using System.Globalization;
using System.Text;
using ErbWeb.Data;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>One budget line with its live balances, in its own currency and in the base currency.</summary>
public sealed class BudgetReportLine
{
    public int ProjectId { get; set; }
    public string ProjectCode { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string? DonorName { get; set; }
    public int BudgetLineId { get; set; }
    public string BudgetCode { get; set; } = "";
    public string? BudgetGroup { get; set; }
    public string? SubActivity { get; set; }
    public string? Description { get; set; }
    public string Currency { get; set; } = "";
    public decimal ExchangeRate { get; set; }
    public decimal Approved { get; set; }
    public decimal Committed { get; set; }
    public decimal Spent { get; set; }
    public decimal Available => Approved - Committed - Spent;

    public decimal ApprovedBase => Math.Round(Approved * ExchangeRate, 2);
    public decimal CommittedBase => Math.Round(Committed * ExchangeRate, 2);
    public decimal SpentBase => Math.Round(Spent * ExchangeRate, 2);
    public decimal AvailableBase => ApprovedBase - CommittedBase - SpentBase;

    /// <summary>Share of the approved amount that is spent, and spent or committed (0-100+).</summary>
    public decimal SpentPercent => Approved == 0 ? 0 : Math.Round(100m * Spent / Approved, 1);
    public decimal UsedPercent => Approved == 0 ? 0 : Math.Round(100m * (Spent + Committed) / Approved, 1);
}

/// <summary>Posted spending on budget lines in one month, for one project (base currency).</summary>
public sealed record MonthlySpend(DateOnly Month, int ProjectId, string ProjectCode, decimal AmountBase);

/// <summary>Posted spending grouped by a name (expense account or supplier), base currency.</summary>
public sealed record SpendGroup(string Name, decimal AmountBase, int Entries);

public sealed record BudgetReportFilter(int? ProjectId, DateOnly From, DateOnly To);

/// <summary>
/// What one office paid from a budget line, through one sub-budget, in the chosen period.
/// Amounts are in the line's own currency; TotalBase uses the rate saved on each payment.
/// </summary>
public sealed class OfficeSpendRow
{
    public string ProjectCode { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string? BudgetGroup { get; set; }
    public string BudgetCode { get; set; } = "";
    public string? Description { get; set; }
    public string SubBudget { get; set; } = "";
    public string Currency { get; set; } = "";
    /// <summary>Paid by payment vouchers for purchase orders and direct purchases.</summary>
    public decimal Vouchers { get; set; }
    /// <summary>Expenses of closed advance settlements.</summary>
    public decimal Settlements { get; set; }
    /// <summary>Salaries of the office's employees charged to the budget (alter_37), by payment date.</summary>
    public decimal Salaries { get; set; }
    public decimal Total => Vouchers + Settlements + Salaries;
    public decimal TotalBase { get; set; }
}

public sealed class BudgetReportData
{
    public string BaseCurrency { get; set; } = "USD";
    public List<BudgetReportLine> Lines { get; set; } = new();
    public List<MonthlySpend> Monthly { get; set; } = new();
    public List<DateOnly> Months { get; set; } = new();
    public List<SpendGroup> ByAccount { get; set; } = new();
    public List<SpendGroup> BySupplier { get; set; } = new();
    /// <summary>Posted spending in the chosen period (base currency).</summary>
    public decimal PeriodSpendBase { get; set; }

    /// <summary>
    /// True for a user limited to one location. They get the budget lines (all offices together), their own office's
    /// payments, and the journal sections of their own office's lines only.
    /// </summary>
    public bool OfficeOnly { get; set; }
    public string? OfficeName { get; set; }
    public List<OfficeSpendRow> OfficeSpend { get; set; } = new();
}

/// <summary>
/// Budget reports. Budget vs actual uses the live balances on the budget lines (Approved, Committed, Spent),
/// so it always shows the position today. The spending sections use posted journal entry lines that carry a
/// budget line (expense lines), so they can be split by month, expense account and supplier.
/// A user limited to one location also gets their office's payments, and the spending sections count only their office's
/// journal lines (see LocationRules).
/// </summary>
public sealed class BudgetReportService(IDbContextFactory<ErbDbContext> factory)
{
    public async Task<BudgetReportData> GetAsync(BudgetReportFilter filter, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var report = new BudgetReportData
        {
            BaseCurrency = (await db.AccountingSettings.AsNoTracking().Select(s => s.BaseCurrency).FirstOrDefaultAsync())?.Trim() ?? "USD"
        };

        // ---- budget vs actual (live balances)
        var lines = from b in db.BudgetLines.AsNoTracking()
                    join p in db.Projects.AsNoTracking() on b.ProjectId equals p.ProjectId
                    select new { b, p };
        if (filter.ProjectId is int pid) lines = lines.Where(x => x.p.ProjectId == pid);
        report.Lines = (await lines.OrderBy(x => x.p.ProjectCode).ThenBy(x => x.b.BudgetCode).ToListAsync())
            .Select(x => new BudgetReportLine
            {
                ProjectId = x.p.ProjectId, ProjectCode = x.p.ProjectCode, ProjectName = x.p.ProjectName, DonorName = x.p.DonorName,
                BudgetLineId = x.b.BudgetLineId, BudgetCode = x.b.BudgetCode, BudgetGroup = x.b.BudgetGroup, SubActivity = x.b.SubActivity,
                Description = x.b.Description,
                Currency = x.b.Currency.Trim(), ExchangeRate = x.b.ExchangeRate,
                Approved = x.b.ApprovedAmount, Committed = x.b.CommittedAmount, Spent = x.b.SpentAmount
            }).ToList();

        // ---- a branch user: the own office's payments, and only that office's journal lines below
        var scope = await LocationRules.ScopeAsync(db, userId);
        if (!scope.Unlimited)
        {
            report.OfficeOnly = true;
            report.OfficeName = await db.Locations.AsNoTracking().Where(l => l.LocationId == scope.LocationId)
                .Select(l => l.LocationName).FirstOrDefaultAsync();
            report.OfficeSpend = await OfficeSpendAsync(db, filter, scope.Only);
        }
        var journalLines = db.JournalEntryLines.AsNoTracking()
            .ForOffice(scope.Unlimited ? Offices.AllOffices : scope.Only, new List<int>());

        // ---- posted spending in the period. A reversed entry stays in (its reversal entry is posted and cancels it).
        var spend = from l in journalLines
                    join j in db.JournalEntries.AsNoTracking() on l.JEId equals j.JEId
                    join a in db.ChartOfAccounts.AsNoTracking() on l.AccountId equals a.AccountId
                    where l.BudgetLineId != null && (j.Status == "Posted" || j.Status == "Reversed")
                          && j.EntryDate >= filter.From && j.EntryDate <= filter.To
                    select new { j.JEId, j.EntryDate, l.ProjectId, l.SupplierId, a.AccountCode, a.AccountName, Amount = l.DebitBase - l.CreditBase };
        if (filter.ProjectId is int pid2) spend = spend.Where(x => x.ProjectId == pid2);
        var rows = await spend.ToListAsync();

        var projects = await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.ProjectId, p => p.ProjectCode);
        var suppliers = await db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.SupplierId, s => s.SupplierName);

        report.PeriodSpendBase = rows.Sum(r => r.Amount);
        report.Months = MonthsBetween(filter.From, filter.To);
        report.Monthly = rows
            .GroupBy(r => (Month: new DateOnly(r.EntryDate.Year, r.EntryDate.Month, 1), ProjectId: r.ProjectId ?? 0))
            .Select(g => new MonthlySpend(g.Key.Month, g.Key.ProjectId, projects.GetValueOrDefault(g.Key.ProjectId, "No project"), g.Sum(r => r.Amount)))
            .OrderBy(m => m.Month).ThenBy(m => m.ProjectCode).ToList();
        report.ByAccount = rows
            .GroupBy(r => $"{r.AccountCode} {r.AccountName}")
            .Select(g => new SpendGroup(g.Key, g.Sum(r => r.Amount), g.Select(r => r.JEId).Distinct().Count()))
            .OrderByDescending(g => g.AmountBase).ToList();
        report.BySupplier = rows
            .GroupBy(r => r.SupplierId is int s ? suppliers.GetValueOrDefault(s, "Unknown supplier") : "No supplier (advances and manual entries)")
            .Select(g => new SpendGroup(g.Key, g.Sum(r => r.Amount), g.Select(r => r.JEId).Distinct().Count()))
            .OrderByDescending(g => g.AmountBase).ToList();
        return report;
    }

    /// <summary>
    /// What an office paid in the period, taken from its own documents. These are the two actions that raise Spent on
    /// a budget line: paying a voucher for an order or direct purchase (by payment date), and closing an advance
    /// settlement (by closing date). The same dates are used on their journal entries.
    /// </summary>
    private static async Task<List<OfficeSpendRow>> OfficeSpendAsync(ErbDbContext db, BudgetReportFilter filter, int office)
    {
        // an advance voucher has no lines: the money counts when the advance is settled
        var paid = await (from l in db.PaymentVoucherLines.AsNoTracking()
                          join v in db.PaymentVouchers.AsNoTracking() on l.PVId equals v.PVId
                          join d in db.PurchaseDocuments.AsNoTracking() on l.DocumentId equals d.DocumentId
                          where (v.Status == "Paid" || v.Status == "Closed") && d.LocationId == office
                                && (v.PaymentDate ?? v.PVDate) >= filter.From && (v.PaymentDate ?? v.PVDate) <= filter.To
                          select new { l.BudgetLineId, l.SubBudgetLineId, l.Amount, l.ExchangeRate }).ToListAsync();

        var start = filter.From.ToDateTime(TimeOnly.MinValue);
        var end = filter.To == DateOnly.MaxValue ? DateTime.MaxValue : filter.To.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var settled = await (from l in db.AdvanceSettlementLines.AsNoTracking()
                             join s in db.AdvanceSettlements.AsNoTracking() on l.SettlementId equals s.SettlementId
                             join a in db.Advances.AsNoTracking() on s.AdvanceId equals a.AdvanceId
                             where s.Status == "Closed" && a.LocationId == office && s.ClosedAt >= start && s.ClosedAt < end
                             select new { l.BudgetLineId, l.SubBudgetLineId, l.Amount, l.ExchangeRate }).ToListAsync();

        var salaries = await SalaryTransactions.OfOfficeAsync(db, office, filter.From, filter.To);
        var all = paid.Select(x => (x.BudgetLineId, x.SubBudgetLineId, Voucher: x.Amount, Settlement: 0m, Salary: 0m, Base: Money.Line(x.Amount, x.ExchangeRate)))
            .Concat(settled.Select(x => (x.BudgetLineId, x.SubBudgetLineId, Voucher: 0m, Settlement: x.Amount, Salary: 0m, Base: Money.Line(x.Amount, x.ExchangeRate))))
            .Concat(salaries.Select(c => (c.BudgetLineId, c.SubBudgetLineId, Voucher: 0m, Settlement: 0m, Salary: c.LineAmount, Base: Money.Line(c.LineAmount, c.LineExchangeRate))))
            .ToList();
        if (all.Count == 0) return new();

        var lineIds = all.Select(x => x.BudgetLineId).Distinct().ToList();
        var lines = await (from b in db.BudgetLines.AsNoTracking()
                           join p in db.Projects.AsNoTracking() on b.ProjectId equals p.ProjectId
                           where lineIds.Contains(b.BudgetLineId)
                           select new { b.BudgetLineId, b.ProjectId, p.ProjectCode, p.ProjectName, b.BudgetGroup, b.BudgetCode, b.Description, b.Currency })
                          .ToDictionaryAsync(x => x.BudgetLineId);

        var subIds = all.Where(x => x.SubBudgetLineId != null).Select(x => x.SubBudgetLineId!.Value).Distinct().ToList();
        var subs = await (from sl in db.SubBudgetLines.AsNoTracking()
                          join h in db.SubBudgets.AsNoTracking() on sl.SubBudgetId equals h.SubBudgetId
                          where subIds.Contains(sl.SubBudgetLineId)
                          select new { sl.SubBudgetLineId, h.SubBudgetName, h.BudgetQuarter, h.BudgetYear })
                         .ToDictionaryAsync(x => x.SubBudgetLineId, x => $"{x.SubBudgetName} (Q{x.BudgetQuarter} {x.BudgetYear})");

        return all
            .Where(x => filter.ProjectId is null || lines[x.BudgetLineId].ProjectId == filter.ProjectId)
            .GroupBy(x => (x.BudgetLineId, x.SubBudgetLineId))
            .Select(g =>
            {
                var line = lines[g.Key.BudgetLineId];
                return new OfficeSpendRow
                {
                    ProjectCode = line.ProjectCode, ProjectName = line.ProjectName, BudgetGroup = line.BudgetGroup,
                    BudgetCode = line.BudgetCode, Description = line.Description, Currency = line.Currency.Trim(),
                    SubBudget = g.Key.SubBudgetLineId is int id ? subs.GetValueOrDefault(id, "") : "(no sub-budget)",
                    Vouchers = g.Sum(x => x.Voucher), Settlements = g.Sum(x => x.Settlement), Salaries = g.Sum(x => x.Salary), TotalBase = g.Sum(x => x.Base)
                };
            })
            .OrderBy(r => r.ProjectCode).ThenBy(r => r.BudgetCode).ThenBy(r => r.SubBudget)
            .ToList();
    }

    public async Task<List<(int Id, string Label)>> GetProjectsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.Projects.AsNoTracking().OrderBy(p => p.ProjectCode).Select(p => new { p.ProjectId, p.ProjectCode, p.ProjectName }).ToListAsync();
        return rows.Select(p => (p.ProjectId, $"{p.ProjectCode} - {p.ProjectName}")).ToList();
    }

    /// <summary>All project codes in a fixed order, so each project keeps its chart color whatever the filter.</summary>
    public async Task<List<string>> GetProjectCodesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Projects.AsNoTracking().OrderBy(p => p.ProjectId).Select(p => p.ProjectCode).ToListAsync();
    }

    public static List<DateOnly> MonthsBetween(DateOnly from, DateOnly to)
    {
        var months = new List<DateOnly>();
        for (var m = new DateOnly(from.Year, from.Month, 1); m <= to && months.Count < 60; m = m.AddMonths(1)) months.Add(m);
        return months;
    }

    // ------------------------------------------------------------ CSV (opens in Excel)

    public async Task<byte[]> BuildCsvAsync(BudgetReportFilter filter, int userId)
    {
        var report = await GetAsync(filter, userId);
        var inv = CultureInfo.InvariantCulture;
        var b = report.BaseCurrency;
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", "Project", "Project name", "Budget group", "Budget line", "Sub-activity", "Description", "Currency",
            "Approved", "Committed", "Spent", "Available", "Spent %", "Used %",
            "Exchange rate", $"Approved ({b})", $"Committed ({b})", $"Spent ({b})", $"Available ({b})"));
        foreach (var l in report.Lines)
        {
            sb.AppendLine(string.Join(",", Csv(l.ProjectCode), Csv(l.ProjectName), Csv(l.BudgetGroup), Csv(l.BudgetCode), Csv(l.SubActivity),
                Csv(l.Description), Csv(l.Currency),
                l.Approved.ToString("0.00", inv), l.Committed.ToString("0.00", inv), l.Spent.ToString("0.00", inv), l.Available.ToString("0.00", inv),
                l.SpentPercent.ToString("0.0", inv), l.UsedPercent.ToString("0.0", inv), l.ExchangeRate.ToString("0.######", inv),
                l.ApprovedBase.ToString("0.00", inv), l.CommittedBase.ToString("0.00", inv), l.SpentBase.ToString("0.00", inv), l.AvailableBase.ToString("0.00", inv)));
        }
        sb.AppendLine();
        if (report.OfficeOnly)
        {
            sb.AppendLine(Csv($"The figures above are for all offices together. Below: paid by {report.OfficeName ?? "your office"}, " +
                              $"{filter.From:yyyy-MM-dd} to {filter.To:yyyy-MM-dd}"));
            sb.AppendLine(string.Join(",", "Project", "Project name", "Budget group", "Budget line", "Description", "Sub-budget", "Currency",
                "Payment vouchers", "Advance settlements", "Salaries", "Total", $"Total ({b})"));
            foreach (var r in report.OfficeSpend)
                sb.AppendLine(string.Join(",", Csv(r.ProjectCode), Csv(r.ProjectName), Csv(r.BudgetGroup), Csv(r.BudgetCode),
                    Csv(r.Description), Csv(r.SubBudget), Csv(r.Currency), r.Vouchers.ToString("0.00", inv), r.Settlements.ToString("0.00", inv), r.Salaries.ToString("0.00", inv),
                    r.Total.ToString("0.00", inv), r.TotalBase.ToString("0.00", inv)));
        }

        if (report.OfficeOnly)
        {
            sb.AppendLine();
            sb.AppendLine(Csv($"Posted spending of {report.OfficeName ?? "your office"}"));
        }
        sb.AppendLine(string.Join(",", "Month", "Project", $"Posted spending ({b})"));
        foreach (var m in report.Monthly)
            sb.AppendLine(string.Join(",", m.Month.ToString("yyyy-MM", inv), Csv(m.ProjectCode), m.AmountBase.ToString("0.00", inv)));

        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if ("=+-@\t\r".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
