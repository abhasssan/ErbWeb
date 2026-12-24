using System.Globalization;
using System.Text;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Charging salaries to the budgets (alter_37). Finance chooses the budget line of each project part of the approved timesheets and
// charges them with the payment date. A charge adds to Spent on the budget line (and its sub-budget line), in the line's currency.
// A charge is never edited: it is reversed with a reason, which takes the same amount out of Spent again.

/// <summary>One part of an approved timesheet: what is to be charged, or was charged, to which budget line.</summary>
public sealed class SalaryCostRow
{
    public int AllocationId { get; init; }
    public int TimesheetId { get; init; }
    public int EmployeeId { get; init; }
    public string Employee { get; init; } = "";
    public int ProjectId { get; init; }
    public string ProjectCode { get; init; } = "";
    public bool IsCompany { get; init; }
    public decimal Percentage { get; init; }
    public decimal Amount { get; init; }
    public string Currency { get; init; } = "";
    public decimal AmountBase { get; init; }
    public decimal SalaryRate { get; init; }
    public int? BudgetLineId { get; init; }
    public int? SubBudgetLineId { get; init; }
    public string? LineLabel { get; init; }
    public HrSalaryCharge? Charge { get; init; }
    public string? JENumber { get; init; }
    public string? JEStatus { get; init; }
    /// <summary>The amount is the full cost from the payroll of the month (alter_41), not the salary alone.</summary>
    public bool FromPayroll { get; init; }
    /// <summary>The payroll of the month is not approved yet, so it cannot be charged.</summary>
    public bool WaitsForPayroll { get; init; }
}

/// <summary>A line of the summary: a project and budget line in the month (base currency).</summary>
public sealed record ProjectCostRow(string ProjectCode, string ProjectName, string BudgetLine, int Employees, decimal Allocated, decimal Charged)
{
    public decimal NotCharged => Allocated - Charged;
}

/// <summary>A budget line that can take a salary, with what is left on it.</summary>
public sealed record SalaryLineOption(int ProjectId, int BudgetLineId, int? SubBudgetLineId, string Label, string Currency, decimal Rate, decimal Available)
{
    public string Key => $"{BudgetLineId}:{SubBudgetLineId}";
}

public sealed class SalaryChargeService(IDbContextFactory<ErbDbContext> factory, PageAccess pages)
{
    private static async Task<(HrScope Scope, Result? Blocked)> GateAsync(ErbDbContext db, PageAccess pages, int userId, bool edit)
    {
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        if (!(edit ? scope.Rights.CanEdit(AppPages.HrProjectCosts) : scope.Rights.CanView(AppPages.HrProjectCosts)))
            return (scope, Result.Fail("Your role may only view \"Project salary costs\". An administrator can give it Edit on the Roles page."));
        if (!scope.SeesSalaries) return (scope, Result.Fail("This needs the tick \"See salaries\" on the Roles page."));
        return (scope, edit ? await LocationRules.SetupBlockedAsync(db, userId) : null);   // budgets are changed by the main office
    }

    // ============================================================ Reading

    /// <summary>The month by project and budget line, approved and locked timesheets only. No names, so the page's own tick is enough.</summary>
    public async Task<List<ProjectCostRow>> GetSummaryAsync(int year, int month, int? projectId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        if (!scope.Rights.CanView(AppPages.HrProjectCosts) || !scope.Location.Unlimited) return new();
        var rows = await (from a in db.TsAllocations.AsNoTracking()
                          join t in db.TsTimesheets.AsNoTracking() on a.TimesheetId equals t.TimesheetId
                          join p in db.Projects.AsNoTracking() on a.ProjectId equals p.ProjectId
                          where t.Year == year && t.Month == month && (t.Status == "Approved" || t.Status == "Locked") && a.Amount > 0
                                && (projectId == null || a.ProjectId == projectId)
                          select new { a, t, t.UserId, p.ProjectCode, p.ProjectName }).ToListAsync();
        var parts = await PayrollLinks.PartsAsync(db, rows.Select(r => r.t).ToList());
        var sheets = rows.Select(r => r.a.TimesheetId).Distinct().ToList();
        var charges = await db.HrSalaryCharges.AsNoTracking().Where(c => sheets.Contains(c.TimesheetId) && c.ReversedAt == null).ToListAsync();
        var labels = await LineLabelsAsync(db, rows.Select(r => (r.a.BudgetLineId, r.a.SubBudgetLineId)));
        return rows.GroupBy(r => (r.ProjectCode, r.ProjectName, r.a.BudgetLineId, r.a.SubBudgetLineId))
            .Select(g => new ProjectCostRow(g.Key.ProjectCode, g.Key.ProjectName, LabelOf(labels, g.Key.BudgetLineId, g.Key.SubBudgetLineId) ?? "(not chosen)",
                g.Select(r => r.UserId).Distinct().Count(), g.Sum(r => Money.Line(parts[r.a.AllocationId].Amount, parts[r.a.AllocationId].Rate)),
                g.Sum(r => charges.FirstOrDefault(c => c.TimesheetId == r.a.TimesheetId && c.ProjectId == r.a.ProjectId)?.AmountBase ?? 0m)))
            .OrderBy(r => r.ProjectCode).ThenBy(r => r.BudgetLine).ToList();
    }

    private static string? LabelOf(Dictionary<(int, int?), string> labels, int? line, int? sub) => line is int l ? labels.GetValueOrDefault((l, sub)) : null;

    private static async Task<Dictionary<(int, int?), string>> LineLabelsAsync(ErbDbContext db, IEnumerable<(int? Line, int? Sub)> keys)
    {
        var wanted = keys.Where(k => k.Line is not null).Select(k => (Line: k.Line!.Value, k.Sub)).Distinct().ToList();
        var ids = wanted.Select(k => k.Line).Distinct().ToList();
        var lines = await db.BudgetLines.AsNoTracking().Where(b => ids.Contains(b.BudgetLineId)).Select(b => new { b.BudgetLineId, b.BudgetCode, b.Description })
            .ToDictionaryAsync(b => b.BudgetLineId, b => string.IsNullOrWhiteSpace(b.Description) ? b.BudgetCode : $"{b.BudgetCode} - {b.Description}");
        var subs = await BudgetLookups.SubBudgetNamesAsync(db, wanted.Select(k => k.Sub));
        return wanted.ToDictionary(k => (k.Line, k.Sub), k => BudgetLookups.Label(lines.GetValueOrDefault(k.Line, ""), subs, k.Sub));
    }

    /// <summary>Every part of the month's approved timesheets with its employee, for charging. Only for users who may see salaries.</summary>
    public async Task<(List<SalaryCostRow> Rows, string? Error)> GetRowsAsync(int year, int month, int? projectId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var (scope, blocked) = await GateAsync(db, pages, userId, edit: false);
        if (blocked is { } b) return (new(), b.Error);
        var company = await CompanyBudgets.GetAsync(db);
        var rows = await (from a in db.TsAllocations.AsNoTracking()
                          join t in db.TsTimesheets.AsNoTracking() on a.TimesheetId equals t.TimesheetId
                          join u in db.Users.AsNoTracking() on t.UserId equals u.UserId
                          join p in db.Projects.AsNoTracking() on a.ProjectId equals p.ProjectId
                          where t.Year == year && t.Month == month && (t.Status == "Approved" || t.Status == "Locked") && a.Amount > 0
                                && (projectId == null || a.ProjectId == projectId)
                          orderby u.FullName, p.ProjectCode
                          select new { a, t, u.FullName, u.LocationId, p.ProjectCode }).ToListAsync();
        rows = rows.Where(r => scope.Location.Allows(r.LocationId)).ToList();
        var sheets = rows.Select(r => r.t.TimesheetId).Distinct().ToList();
        var charges = await db.HrSalaryCharges.AsNoTracking().Where(c => sheets.Contains(c.TimesheetId) && c.ReversedAt == null).ToListAsync();
        var jeIds = charges.Where(c => c.JEId != null).Select(c => c.JEId!.Value).Distinct().ToList();
        var entries = await db.JournalEntries.AsNoTracking().Where(j => jeIds.Contains(j.JEId)).Select(j => new { j.JEId, j.JENumber, j.Status }).ToDictionaryAsync(j => j.JEId);
        var labels = await LineLabelsAsync(db, rows.Select(r => (r.a.BudgetLineId, r.a.SubBudgetLineId)));
        var parts = await PayrollLinks.PartsAsync(db, rows.Select(r => r.t).ToList());
        return (rows.Select(r =>
        {
            var part = parts[r.a.AllocationId];
            var charge = charges.FirstOrDefault(c => c.TimesheetId == r.t.TimesheetId && c.ProjectId == r.a.ProjectId);
            var entry = charge?.JEId is int j ? entries.GetValueOrDefault(j) : null;
            return new SalaryCostRow
            {
                AllocationId = r.a.AllocationId, TimesheetId = r.t.TimesheetId, EmployeeId = r.t.UserId, Employee = r.FullName, ProjectId = r.a.ProjectId,
                ProjectCode = r.ProjectCode, IsCompany = r.a.ProjectId == company?.ProjectId, Percentage = r.a.Percentage, Amount = part.Amount,
                Currency = part.Currency, AmountBase = Money.Line(part.Amount, part.Rate), SalaryRate = part.Rate, BudgetLineId = r.a.BudgetLineId,
                FromPayroll = part.MonthId is not null, WaitsForPayroll = part.MonthId is not null && !part.PayrollApproved,
                SubBudgetLineId = r.a.SubBudgetLineId, LineLabel = LabelOf(labels, r.a.BudgetLineId, r.a.SubBudgetLineId), Charge = charge,
                JENumber = entry?.JENumber, JEStatus = entry?.Status
            };
        }).ToList(), null);
    }

    /// <summary>The budget lines of the projects, and the lines of their open sub-budgets, with what is left on each.</summary>
    public async Task<List<SalaryLineOption>> GetLinesAsync(IReadOnlyCollection<int> projectIds)
    {
        await using var db = await factory.CreateDbContextAsync();
        var lines = await db.BudgetLines.AsNoTracking().Where(b => projectIds.Contains(b.ProjectId)).OrderBy(b => b.BudgetCode).ToListAsync();
        var positions = await MasterBudget.PositionsAsync(db, lines);
        var options = lines.Select(b => new SalaryLineOption(b.ProjectId, b.BudgetLineId, null, string.IsNullOrWhiteSpace(b.Description) ? b.BudgetCode : $"{b.BudgetCode} - {b.Description}",
            b.Currency.Trim(), b.ExchangeRate, Math.Max(0m, Math.Min(positions[b.BudgetLineId].NotAllocated, b.ApprovedAmount - b.CommittedAmount - b.SpentAmount)))).ToList();
        var ids = lines.Select(b => b.BudgetLineId).ToList();
        var subs = await (from s in db.SubBudgetLines.AsNoTracking()
                          join h in db.SubBudgets.AsNoTracking() on s.SubBudgetId equals h.SubBudgetId
                          where h.Status == SubBudgetStatus.Open && ids.Contains(s.BudgetLineId)
                          select new { s, h.SubBudgetName }).ToListAsync();
        foreach (var x in subs)
        {
            var line = lines.First(b => b.BudgetLineId == x.s.BudgetLineId);
            options.Add(new SalaryLineOption(line.ProjectId, line.BudgetLineId, x.s.SubBudgetLineId, $"{line.BudgetCode} [{x.SubBudgetName}]", line.Currency.Trim(), line.ExchangeRate,
                                             Math.Max(0m, x.s.Amount - x.s.CommittedAmount - x.s.SpentAmount)));
        }
        return options.OrderBy(o => o.ProjectId).ThenBy(o => o.Label, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The offices that can have their own cash box.</summary>
    public async Task<List<OfficeOption>> GetBranchesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await Offices.BranchesAsync(db);
    }

    // ============================================================ Choosing lines and charging

    public async Task<Result> SetLineAsync(int allocationId, int? budgetLineId, int? subBudgetLineId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var (_, blocked) = await GateAsync(db, pages, userId, edit: true);
        if (blocked is { } b) return b;
        var part = await db.TsAllocations.FirstOrDefaultAsync(a => a.AllocationId == allocationId);
        if (part is null) return Result.Fail("This part no longer exists. Reload the page.");
        if (!await db.TsTimesheets.AnyAsync(t => t.TimesheetId == part.TimesheetId && (t.Status == "Approved" || t.Status == "Locked"))) return Result.Fail("The timesheet is not approved.");
        if (await db.HrSalaryCharges.AnyAsync(c => c.TimesheetId == part.TimesheetId && c.ProjectId == part.ProjectId && c.ReversedAt == null))
            return Result.Fail("This part is already charged. Reverse the charge first.");
        if (budgetLineId is int line)
        {
            if (!await db.BudgetLines.AnyAsync(x => x.BudgetLineId == line && x.ProjectId == part.ProjectId)) return Result.Fail("The budget line belongs to another project.");
            if (subBudgetLineId is int sub && !await db.SubBudgetLines.AnyAsync(s => s.SubBudgetLineId == sub && s.BudgetLineId == line)) return Result.Fail("The sub-budget line does not match the budget line.");
        }
        (part.BudgetLineId, part.SubBudgetLineId) = (budgetLineId, budgetLineId is null ? null : subBudgetLineId);
        return await db.TrySaveAsync();
    }

    /// <summary>An amount of salary in the budget line's currency: the same amount in the same currency, otherwise through the base currency.</summary>
    public static decimal ToLine(decimal amount, string salaryCurrency, decimal salaryRate, string lineCurrency, decimal lineRate) =>
        salaryCurrency.Trim() == lineCurrency.Trim() ? amount
            : Math.Round(Money.Line(amount, salaryRate) / lineRate, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Charges parts of approved timesheets to their budget lines: all of them, or none when one is refused. A charge above what is left
    /// on the budget line (or its sub-budget line) is refused, the same check as for every other new spending.
    /// </summary>
    public async Task<Result> ChargeAsync(IReadOnlyCollection<int> allocationIds, DateOnly paymentDate, int userId)
    {
        if (allocationIds.Count == 0) return Result.Fail("Choose the salaries to charge.");
        if (paymentDate == default || paymentDate > DateOnly.FromDateTime(DateTime.Today.AddDays(1))) return Result.Fail("Enter the payment date (not in the future).");
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var (_, blocked) = await GateAsync(db, pages, userId, edit: true);
        if (blocked is { } b) return b;

        var ids = allocationIds.Distinct().ToList();
        var rows = await (from a in db.TsAllocations.AsNoTracking()
                          join t in db.TsTimesheets on a.TimesheetId equals t.TimesheetId
                          join u in db.Users.AsNoTracking() on t.UserId equals u.UserId
                          where ids.Contains(a.AllocationId)
                          select new { a, t, u.FullName }).ToListAsync();
        if (rows.Count != ids.Count) return Result.Fail("A timesheet was changed in the meantime. Reload the page.");
        if (rows.FirstOrDefault(r => r.t.Status is not ("Approved" or "Locked")) is { } open) return Result.Fail($"The timesheet of {open.FullName} is not approved.");
        if (rows.FirstOrDefault(r => paymentDate < new DateOnly(r.t.Year, r.t.Month, 1)) is not null) return Result.Fail("The payment date cannot be before the month of the salary.");
        if (rows.FirstOrDefault(r => r.a.BudgetLineId is null) is { } noLine) return Result.Fail($"Choose the budget line for {noLine.FullName} first.");
        var sheets = rows.Select(r => r.t.TimesheetId).Distinct().ToList();
        var done = await db.HrSalaryCharges.AsNoTracking().Where(c => sheets.Contains(c.TimesheetId) && c.ReversedAt == null).Select(c => new { c.TimesheetId, c.ProjectId }).ToListAsync();
        if (rows.FirstOrDefault(r => done.Any(d => d.TimesheetId == r.t.TimesheetId && d.ProjectId == r.a.ProjectId)) is { } twice)
            return Result.Fail($"The salary of {twice.FullName} is already charged. Reload the page.");

        var lineIds = rows.Select(r => r.a.BudgetLineId!.Value).Distinct().ToList();
        var lines = await db.BudgetLines.Where(x => lineIds.Contains(x.BudgetLineId)).ToDictionaryAsync(x => x.BudgetLineId);
        var subIds = rows.Where(r => r.a.SubBudgetLineId != null).Select(r => r.a.SubBudgetLineId!.Value).Distinct().ToList();
        var subs = await db.SubBudgetLines.Where(s => subIds.Contains(s.SubBudgetLineId)).ToDictionaryAsync(s => s.SubBudgetLineId);

        // with a payroll for the month the full cost is charged; the payroll must be approved, and saving it moves its row version,
        // so it cannot be reopened at the same moment
        var parts = await PayrollLinks.PartsAsync(db, rows.Select(r => r.t).ToList());
        var payrollIds = parts.Where(p => ids.Contains(p.Key) && p.Value.MonthId is not null).Select(p => p.Value.MonthId!.Value).Distinct().ToList();
        if (rows.FirstOrDefault(r => parts[r.a.AllocationId] is { MonthId: not null, PayrollApproved: false }) is { } waits)
            return Result.Fail($"The payroll of the month is not approved yet, so the cost of {waits.FullName} cannot be charged.");
        foreach (var id in payrollIds)
            if (await db.PayrollMonths.Where(m => m.MonthId == id && m.Status == PayrollMonth.Approved).ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, PayrollMonth.Approved)) != 1)
                return Result.Fail("The payroll of the month was reopened in the meantime. Reload the page.");

        var add = new Dictionary<BudgetKey, decimal>();
        foreach (var r in rows)
        {
            var line = lines[r.a.BudgetLineId!.Value];
            var part = parts[r.a.AllocationId];
            var amount = ToLine(part.Amount, part.Currency, part.Rate, line.Currency, line.ExchangeRate);
            if (r.t.SalarySnapshot == 0 && part.MonthId is null)
                return Result.Fail($"The timesheet of {r.FullName} was approved without a salary. Enter the salary on the Employees page, reopen the timesheet, and submit and approve it again.");
            if (amount <= 0) return Result.Fail($"The salary of {r.FullName} rounds to zero in {line.Currency.Trim()}. Check the exchange rates.");
            var key = new BudgetKey(line.BudgetLineId, r.a.SubBudgetLineId);
            add[key] = add.GetValueOrDefault(key) + amount;
            var charge = new HrSalaryCharge
            {
                TimesheetId = r.t.TimesheetId, ProjectId = r.a.ProjectId, BudgetLineId = line.BudgetLineId, SubBudgetLineId = r.a.SubBudgetLineId, Amount = part.Amount,
                SalaryCurrency = part.Currency, SalaryExchangeRate = part.Rate, LineCurrency = line.Currency, LineExchangeRate = line.ExchangeRate,
                LineAmount = amount, PaymentDate = paymentDate, ChargedById = userId, ChargedAt = DateTime.Now
            };
            db.HrSalaryCharges.Add(charge);
            if (part.MonthId is int payroll) db.PayrollCharges.Add(new PayrollCharge { Charge = charge, MonthId = payroll, HeldBack = part.HeldBack });
            r.t.UpdatedAt = DateTime.Now;   // moves the timesheet's RowVersion, so it cannot be reopened at the same moment
        }
        if (await BudgetCommitments.ApplyAsync(db, add, new(), check: true, apply: false) is { } refused)
            return Result.Fail(refused.Replace("This document has no sub-budget. ", ""));
        foreach (var (key, amount) in add)
        {
            lines[key.BudgetLineId].SpentAmount += amount;
            if (key.SubBudgetLineId is int s) subs[s].SpentAmount += amount;
        }
        var saved = await db.TrySaveAsync();
        if (saved.Ok) await tx.CommitAsync();
        return saved;
    }

    /// <summary>Takes charges out of Spent again. A journal entry made from them must be reversed (or its draft deleted) first.</summary>
    public async Task<Result> ReverseAsync(IReadOnlyCollection<int> chargeIds, string? reason, int userId)
    {
        if (string.IsNullOrWhiteSpace(reason)) return Result.Fail("Write why the charge is reversed.");
        if (reason.Trim().Length > 500) return Result.Fail("The reason can have at most 500 characters.");
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var (_, blocked) = await GateAsync(db, pages, userId, edit: true);
        if (blocked is { } b) return b;
        var ids = chargeIds.Distinct().ToList();
        var charges = await db.HrSalaryCharges.Where(c => ids.Contains(c.ChargeId)).ToListAsync();
        if (charges.Count == 0 || charges.Count != ids.Count) return Result.Fail("The charge no longer exists. Reload the page.");
        if (charges.Any(c => c.ReversedAt is not null)) return Result.Fail("This charge is already reversed.");
        var entryIds = charges.Where(c => c.JEId != null).Select(c => c.JEId!.Value).Distinct().ToList();
        var entry = await db.JournalEntries.AsNoTracking().Where(j => entryIds.Contains(j.JEId) && j.Status != "Reversed").Select(j => new { j.JENumber, j.Status }).FirstOrDefaultAsync();
        if (entry is not null)
            return Result.Fail(entry.Status == "Draft" ? $"Delete the draft journal entry {entry.JENumber} first." : $"Reverse the journal entry {entry.JENumber} and post the reversal first.");

        foreach (var c in charges)
        {
            var line = await db.BudgetLines.FirstAsync(x => x.BudgetLineId == c.BudgetLineId);
            line.SpentAmount -= c.LineAmount;
            if (line.SpentAmount < 0) return Result.Fail($"Budget line {line.BudgetCode} has less spent than this charge. Nothing was changed.");
            if (c.SubBudgetLineId is int s)
            {
                var sub = await db.SubBudgetLines.FirstAsync(x => x.SubBudgetLineId == s);
                sub.SpentAmount -= c.LineAmount;
            }
            (c.ReversedById, c.ReversedAt, c.ReversalReason) = (userId, DateTime.Now, reason.Trim());
        }
        var saved = await db.TrySaveAsync();
        if (saved.Ok) await tx.CommitAsync();
        return saved;
    }

    // ============================================================ CSV

    public async Task<byte[]> SummaryCsvAsync(int year, int month, int? projectId, int userId)
    {
        static string N(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        var sb = new StringBuilder("Month,Project,Project name,Budget line,Employees,Allocated (base currency),Charged,Not charged\r\n");
        foreach (var r in await GetSummaryAsync(year, month, projectId, userId))
            sb.AppendLine(string.Join(",", $"{year}-{month:00}", HrRules.Csv(r.ProjectCode), HrRules.Csv(r.ProjectName), HrRules.Csv(r.BudgetLine), r.Employees,
                                      N(r.Allocated), N(r.Charged), N(r.NotCharged)));
        return HrRules.CsvBytes(sb.ToString());
    }
}
