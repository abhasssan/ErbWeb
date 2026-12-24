using System.Globalization;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Payroll (alter_41). A payroll month has the exchange rate, nissab and basic needs of the month. Calculating it makes one pay sheet per
// employee, a copy of everything it was worked out from. Another person approves it; after that nothing in it changes until it is
// reopened with a reason. The approved cost is charged to the budgets on the Project salary costs page, by the split of the timesheets.

public sealed record PayrollMonthRow(PayrollMonth Month, int Employees, string Net, decimal CostBase, string? CalculatedBy, string? ApprovedBy);

public sealed class PayrollRun
{
    public PayrollMonth Month { get; init; } = null!;
    public List<PayrollSheet> Sheets { get; init; } = new();
    public Dictionary<int, string> Offices { get; init; } = new();
    public string BaseCurrency { get; init; } = "";
    public PayrollRule? Rule { get; init; }
    public string? CalculatedBy { get; init; }
    public string? ApprovedBy { get; init; }
    public string? ReopenedBy { get; init; }
    /// <summary>The month was already charged to a budget, so it cannot be reopened.</summary>
    public bool Charged { get; init; }
    /// <summary>These stop the approval.</summary>
    public List<string> Problems { get; init; } = new();
    /// <summary>To look at; they stop nothing.</summary>
    public List<string> Notes { get; init; } = new();
    /// <summary>Something was changed after the calculation.</summary>
    public bool Outdated { get; init; }
}

/// <summary>One employee on the page "Allowances and deductions", for one type and month.</summary>
public sealed class PayAmountRow
{
    public int UserId { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string Office { get; init; } = "";
    public string Currency { get; init; } = "";
    /// <summary>What counts in the month.</summary>
    public decimal InForce { get; init; }
    /// <summary>Default, "From ..." or "This month only".</summary>
    public string Source { get; init; } = "";
    public decimal? StandingHere { get; init; }
    public decimal? OneMonthHere { get; init; }
    public bool IsMe { get; init; }
}

public sealed record PayDetailRow(PayrollEmployee Details, string Code, string Name, string Office, bool IsMe);

/// <summary>A pay slip with the names of its items in both languages.</summary>
public sealed record Payslip(PayrollSheet Sheet, DateOnly Month, string Office, Dictionary<int, string?> ItemNamesAr, PayrollRule? Rule);

public sealed class PayrollService(IDbContextFactory<ErbDbContext> factory, PageAccess pages)
{
    public const string Refused = "Your role does not have access to the payroll. It needs the ticks \"Payroll\" and \"See salaries\" on the Roles page.";
    public static readonly string[] StaffGroups = ["Programme", "Service"];

    private static readonly CultureInfo En = CultureInfo.InvariantCulture;
    public static string MonthName(DateOnly m) => m.ToString("MMMM yyyy", En);
    private static DateOnly First(DateOnly d) => new(d.Year, d.Month, 1);

    // ============================================================ Who may do what

    /// <summary>Payroll is kept by the main office, by roles that see salaries.</summary>
    internal static async Task<Result?> BlockedAsync(ErbDbContext db, PageAccess pages, int userId, string page, bool edit)
    {
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        if (!scope.SeesSalaries || !scope.Rights.CanView(page)) return Result.Fail(Refused);
        if (!scope.Location.Unlimited) return Result.Fail(LocationRules.MainOfficeOnly);
        if (edit && !scope.Rights.CanEdit(page)) return await pages.EditBlockedAsync(userId, page);
        return null;
    }

    private Task<Result?> ViewBlockedAsync(ErbDbContext db, int userId) => BlockedAsync(db, pages, userId, AppPages.HrPayroll, edit: false);
    private Task<Result?> EditBlockedAsync(ErbDbContext db, int userId) => BlockedAsync(db, pages, userId, AppPages.HrPayroll, edit: true);
    private Task<Result?> SettingsBlockedAsync(ErbDbContext db, int userId) => BlockedAsync(db, pages, userId, AppPages.HrPayrollSettings, edit: true);

    private static async Task<string> BaseCurrencyAsync(ErbDbContext db) =>
        (await db.AccountingSettings.AsNoTracking().Select(s => s.BaseCurrency).FirstOrDefaultAsync())?.Trim() ?? "USD";

    // ============================================================ Months

    public async Task<List<PayrollMonthRow>> GetMonthsAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await ViewBlockedAsync(db, userId) is not null) return new();
        var months = await db.PayrollMonths.AsNoTracking().OrderByDescending(m => m.MonthStart).ToListAsync();
        var totals = (await db.PayrollSheets.AsNoTracking().Select(s => new { s.MonthId, s.Currency, s.Net, s.Cost, s.ExchangeRate }).ToListAsync()).ToLookup(s => s.MonthId);
        var names = await NamesAsync(db, months.SelectMany(m => new[] { m.CalculatedById, m.ApprovedById }));
        return months.Select(m => new PayrollMonthRow(m, totals[m.MonthId].Count(),
            string.Join(" + ", totals[m.MonthId].GroupBy(s => s.Currency.Trim()).OrderBy(g => g.Key).Select(g => $"{g.Sum(s => s.Net).ToString("N2", En)} {g.Key}")),
            totals[m.MonthId].Sum(s => Money.Line(s.Cost, s.ExchangeRate)), Name(names, m.CalculatedById), Name(names, m.ApprovedById))).ToList();
    }

    private static async Task<Dictionary<int, string>> NamesAsync(ErbDbContext db, IEnumerable<int?> ids)
    {
        var wanted = ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        return await db.Users.AsNoTracking().Where(u => wanted.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);
    }

    private static string? Name(Dictionary<int, string> names, int? id) => id is int i ? names.GetValueOrDefault(i) : null;

    /// <summary>The next month without a payroll, with the values of the latest one (or of the settings) to check.</summary>
    public async Task<PayrollMonth> ProposeMonthAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var last = await db.PayrollMonths.AsNoTracking().OrderByDescending(m => m.MonthStart).FirstOrDefaultAsync();
        var settings = await SettingsAsync(db);
        return new PayrollMonth
        {
            MonthStart = last?.MonthStart.AddMonths(1) ?? First(DateOnly.FromDateTime(DateTime.Today)), Currency = settings.Currency.Trim(),
            ExchangeRate = last?.ExchangeRate ?? settings.StartExchangeRate, Nissab = last?.Nissab ?? settings.StartNissab, BasicNeeds = last?.BasicNeeds ?? settings.StartBasicNeeds
        };
    }

    private static async Task<string?> CheckMonthAsync(ErbDbContext db, PayrollMonth m)
    {
        if (m.MonthStart.Year is < 2000 or > 2100) return "Choose the month.";
        if (m.ExchangeRate <= 0) return "Enter the exchange rate of the month.";
        if (m.Nissab < 0 || m.BasicNeeds < 0) return "Nissab and basic needs cannot be negative.";
        if (m.Currency.Trim() == await BaseCurrencyAsync(db) && m.ExchangeRate != 1) return $"The payroll currency is the base currency, so the rate is 1.";
        return null;
    }

    public async Task<(Result Result, int MonthId)> AddMonthAsync(PayrollMonth input, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await EditBlockedAsync(db, userId) is { } blocked) return (blocked, 0);
        var month = new PayrollMonth
        {
            MonthStart = First(input.MonthStart), Currency = (await SettingsAsync(db)).Currency, ExchangeRate = input.ExchangeRate, Nissab = input.Nissab,
            BasicNeeds = input.BasicNeeds, CreatedById = userId, CreatedAt = DateTime.Now
        };
        if (await CheckMonthAsync(db, month) is { } error) return (Result.Fail(error), 0);
        if (await db.PayrollMonths.AnyAsync(m => m.MonthStart == month.MonthStart)) return (Result.Fail($"{MonthName(month.MonthStart)} already has a payroll."), 0);
        db.PayrollMonths.Add(month);
        var saved = await db.TrySaveAsync();
        return (saved, month.MonthId);
    }

    /// <summary>Changes the rate, nissab and basic needs. The calculation has to run again.</summary>
    public async Task<Result> SaveMonthAsync(PayrollMonth input, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await EditBlockedAsync(db, userId) is { } blocked) return blocked;
        var month = await db.PayrollMonths.FirstOrDefaultAsync(m => m.MonthId == input.MonthId);
        if (month is null) return Result.Fail("This payroll no longer exists.");
        if (month.Status == PayrollMonth.Approved) return Result.Fail(Locked(month));
        db.Entry(month).Property(m => m.RowVersion).OriginalValue = input.RowVersion;
        (month.ExchangeRate, month.Nissab, month.BasicNeeds) = (input.ExchangeRate, input.Nissab, input.BasicNeeds);
        month.Currency = (await SettingsAsync(db)).Currency;
        if (await CheckMonthAsync(db, month) is { } error) return Result.Fail(error);
        return await db.TrySaveAsync();
    }

    public async Task<Result> DeleteMonthAsync(int monthId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await EditBlockedAsync(db, userId) is { } blocked) return blocked;
        var month = await db.PayrollMonths.FirstOrDefaultAsync(m => m.MonthId == monthId);
        if (month is null) return Result.Success();
        if (month.Status == PayrollMonth.Approved) return Result.Fail(Locked(month));
        if (await db.PayrollCharges.AnyAsync(c => c.MonthId == monthId)) return Result.Fail("This month was charged to a budget before, so it stays for the history. Correct it and calculate it again.");
        db.PayrollMonths.Remove(month);   // its sheets go with it
        return await db.TrySaveAsync();
    }

    private static string Locked(PayrollMonth month) => $"The payroll of {MonthName(month.MonthStart)} is approved. Reopen it first.";

    // ============================================================ The calculation

    /// <summary>Works out the sheets of a month from what is entered now. Saves nothing.</summary>
    private static async Task<(List<PayrollSheet> Sheets, PayrollRule? Rule, List<string> Problems, List<string> Notes)> ComputeAsync(ErbDbContext db, PayrollMonth month)
    {
        List<string> problems = new(), notes = new();
        var start = month.MonthStart;
        var end = start.AddMonths(1).AddDays(-1);
        var rule = await RuleOnAsync(db, start);
        if (rule is null) { problems.Add($"There are no pay rules for {MonthName(start)}. Add them on the Payroll settings page."); return (new(), null, problems, notes); }
        if (rule.CheckedAt is null) problems.Add("Finance has not checked the pay rules yet (tax, insurance, zakat). Confirm them on the Payroll settings page.");

        var baseCurrency = await BaseCurrencyAsync(db);
        var people = await (from p in db.HrEmployeeProfiles.AsNoTracking()
                            join u in db.Users.AsNoTracking() on p.UserId equals u.UserId
                            where (u.IsActive || (p.EndDate != null && p.EndDate >= start)) && (p.HireDate == null || p.HireDate <= end) && (p.EndDate == null || p.EndDate >= start)
                            orderby u.FullName
                            select new { p, u.FullName, u.LocationId }).ToListAsync();
        var details = await db.PayrollEmployees.AsNoTracking().ToDictionaryAsync(d => d.UserId);
        var promotions = await db.HrPromotions.AsNoTracking().ToListAsync();
        var items = await db.PayrollItems.AsNoTracking().Where(i => i.IsActive).OrderBy(i => i.SortOrder).ThenBy(i => i.Name).ToListAsync();
        var amounts = (await db.PayrollAmounts.AsNoTracking().Where(a => a.FromMonth <= start).ToListAsync()).ToLookup(a => (a.UserId, a.ItemId));
        var leave = await db.HrVacations.AsNoTracking().Where(v => v.LeaveType == "Unpaid" && (v.Status == "Approved" || v.Status == "Pending") && v.StartDate <= end && v.EndDate >= start).ToListAsync();

        List<string> noSalary = new(), noPay = new(), noBank = new(), waiting = new();
        var sheets = new List<PayrollSheet>();
        foreach (var x in people)
        {
            var d = details.GetValueOrDefault(x.p.UserId) ?? new PayrollEmployee { UserId = x.p.UserId };
            if (!d.OnPayroll) continue;
            var salary = HrRules.SalaryOn(x.p, promotions, x.p.EndDate is { } left && left < end ? left : end);
            if (salary <= 0) { noSalary.Add(x.FullName); continue; }
            if (leave.Any(v => v.UserId == x.p.UserId && v.Status == "Pending")) waiting.Add(x.FullName);
            var days = PayrollCalculator.PaidDays(start, x.p.HireDate, x.p.EndDate,
                leave.Where(v => v.UserId == x.p.UserId && v.Status == "Approved").Select(v => (v.StartDate, v.EndDate)));
            if (days == 0) { noPay.Add(x.FullName); continue; }

            var currency = x.p.SalaryCurrency.Trim();
            var rate = currency == baseCurrency ? 1m : currency == month.Currency.Trim() ? month.ExchangeRate : x.p.SalaryExchangeRate;
            var lines = items.Select(i => new PayLine(i, AmountOn(amounts[(x.p.UserId, i.ItemId)], start)?.Amount ?? DefaultFor(i, month, currency, rate))).ToList();
            var sheet = new PayrollSheet
            {
                MonthId = month.MonthId, UserId = x.p.UserId, EmployeeCode = x.p.EmployeeCode, EmployeeName = x.FullName, JobTitle = x.p.JobTitle, LocationId = x.LocationId,
                StaffGroup = d.StaffGroup, BankName = d.BankName, BankBranch = d.BankBranch, BankAccount = d.BankAccount, AccountHolder = d.AccountHolder, Currency = currency
            };
            PayrollCalculator.Fill(sheet, new PayInput(salary, days, rate, d.HasInsurance, d.PaysZakat, lines), rule, month.Nissab, month.BasicNeeds);
            if (sheet.Net < 0) problems.Add($"{x.FullName}: the deductions are higher than the pay by {(-sheet.Net).ToString("N2", En)} {currency}. Lower a deduction for this month.");
            if (sheet.Cost < 0) problems.Add($"{x.FullName}: the direct deductions are higher than the cost of the month.");
            if (string.IsNullOrWhiteSpace(sheet.BankAccount)) noBank.Add(x.FullName);
            sheets.Add(sheet);
        }
        if (sheets.Count == 0) problems.Add("There is nobody to pay in this month. Enter the employees with their salary on the Employees page.");
        void Note(List<string> names, string text) { if (names.Count > 0) notes.Add($"{text}: {string.Join(", ", names.Take(12))}{(names.Count > 12 ? $" and {names.Count - 12} more" : "")}."); }
        Note(noSalary, "Left out, no salary entered");
        Note(noPay, "Left out, on unpaid leave or not employed for the whole month");
        Note(waiting, "Unpaid leave still waiting for a decision, so it is not taken off");
        Note(noBank, "No bank account entered");
        return (sheets, rule, problems, notes);
    }

    private static Task<PayrollRule?> RuleOnAsync(ErbDbContext db, DateOnly month) =>
        db.PayrollRules.AsNoTracking().Where(r => r.EffectiveFrom <= month).OrderByDescending(r => r.EffectiveFrom).FirstOrDefaultAsync();

    /// <summary>The entered amount that counts in a month: the one for that month only, otherwise the latest standing amount.</summary>
    private static PayrollAmount? AmountOn(IEnumerable<PayrollAmount> amounts, DateOnly month) =>
        amounts.FirstOrDefault(a => a.OneMonth && a.FromMonth == month) ?? amounts.Where(a => !a.OneMonth && a.FromMonth <= month).MaxBy(a => a.FromMonth);

    /// <summary>The default amount in the salary currency of the employee.</summary>
    private static decimal DefaultFor(PayrollItem item, PayrollMonth month, string currency, decimal rate) =>
        !item.IsForAll ? 0m : currency == month.Currency.Trim() ? item.DefaultAmount
            : Math.Round(item.DefaultAmount * month.ExchangeRate / rate, 2, MidpointRounding.AwayFromZero);

    public async Task<PayrollRun?> GetRunAsync(int monthId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await ViewBlockedAsync(db, userId) is not null) return null;
        var month = await db.PayrollMonths.AsNoTracking().FirstOrDefaultAsync(m => m.MonthId == monthId);
        if (month is null) return null;
        var sheets = await db.PayrollSheets.AsNoTracking().Include(s => s.Items).Where(s => s.MonthId == monthId).OrderBy(s => s.EmployeeName).ToListAsync();
        var names = await NamesAsync(db, [month.CalculatedById, month.ApprovedById, month.ReopenedById]);
        PayrollRule? rule;
        List<string> problems = new(), notes = new();
        var outdated = false;
        if (month.Status == PayrollMonth.Approved) rule = await RuleOnAsync(db, month.MonthStart);
        else
        {
            (var now, rule, problems, notes) = await ComputeAsync(db, month);
            outdated = month.Status == PayrollMonth.Calculated && !Same(sheets, now);
        }
        return new PayrollRun
        {
            Month = month, Sheets = sheets, Rule = rule, Problems = problems, Notes = notes, Outdated = outdated, BaseCurrency = await BaseCurrencyAsync(db),
            Offices = await db.Locations.AsNoTracking().ToDictionaryAsync(l => l.LocationId, l => l.LocationName),
            CalculatedBy = Name(names, month.CalculatedById), ApprovedBy = Name(names, month.ApprovedById), ReopenedBy = Name(names, month.ReopenedById),
            Charged = await IsChargedAsync(db, monthId)
        };
    }

    private static Task<bool> IsChargedAsync(ErbDbContext db, int monthId) => db.PayrollCharges.AnyAsync(c => c.MonthId == monthId && c.Charge.ReversedAt == null);

    /// <summary>The two lists hold the same pay: every figure, name, bank detail and item.</summary>
    private static bool Same(List<PayrollSheet> a, List<PayrollSheet> b)
    {
        static string Key(PayrollSheet s) => string.Join("|", typeof(PayrollSheet).GetProperties()
                .Where(p => p.Name is not (nameof(PayrollSheet.SheetId) or nameof(PayrollSheet.MonthId) or nameof(PayrollSheet.Items)))
                .Select(p => p.GetValue(s) switch { decimal d => d.ToString("0.######", En), string t => t.Trim(), null => "", var v => v.ToString() }))
            + "|" + string.Join("|", s.Items.OrderBy(i => i.ItemId).Select(i => $"{i.ItemId}:{i.Name}:{i.Amount.ToString("0.##", En)}"));
        return a.Count == b.Count && a.Select(Key).ToHashSet().SetEquals(b.Select(Key));
    }

    /// <summary>Makes the pay sheets of the month again from what is entered now.</summary>
    public async Task<Result> CalculateAsync(int monthId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await EditBlockedAsync(db, userId) is { } blocked) return blocked;
        await HrRules.ApplyDuePromotionsAsync(db);
        await using var tx = await db.Database.BeginTransactionAsync();
        var month = await db.PayrollMonths.FirstOrDefaultAsync(m => m.MonthId == monthId);
        if (month is null) return Result.Fail("This payroll no longer exists.");
        if (month.Status == PayrollMonth.Approved) return Result.Fail(Locked(month));
        var (sheets, rule, problems, _) = await ComputeAsync(db, month);
        if (rule is null || sheets.Count == 0) return Result.Fail(problems.Last());
        (month.Status, month.CalculatedById, month.CalculatedAt) = (PayrollMonth.Calculated, userId, DateTime.Now);
        var claimed = await db.TrySaveAsync();   // the row version stops an approval or a second calculation at the same moment
        if (!claimed.Ok) return claimed;
        await db.PayrollSheets.Where(s => s.MonthId == monthId).ExecuteDeleteAsync();
        db.PayrollSheets.AddRange(sheets);
        var saved = await db.TrySaveAsync();
        if (saved.Ok) await tx.CommitAsync();
        return saved;
    }

    /// <summary>Approves and locks the month. Not by the person who calculated it, and only while nothing changed since the calculation.</summary>
    public async Task<Result> ApproveAsync(int monthId, byte[] rowVersion, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await ApproveBlockedAsync(db, userId) is { } blocked) return blocked;
        await using var tx = await db.Database.BeginTransactionAsync();
        var month = await db.PayrollMonths.FirstOrDefaultAsync(m => m.MonthId == monthId);
        if (month is null) return Result.Fail("This payroll no longer exists.");
        if (month.Status != PayrollMonth.Calculated) return Result.Fail(month.Status == PayrollMonth.Approved ? "This payroll is already approved." : "Calculate the payroll first.");
        if (month.CalculatedById == userId) return Result.Fail("You calculated this payroll, so another person approves it.");
        db.Entry(month).Property(m => m.RowVersion).OriginalValue = rowVersion;   // what the approver saw on the screen

        var sheets = await db.PayrollSheets.AsNoTracking().Include(s => s.Items).Where(s => s.MonthId == monthId).ToListAsync();
        var (now, _, problems, _) = await ComputeAsync(db, month);
        if (problems.Count > 0) return Result.Fail(problems[0]);
        if (!Same(sheets, now)) return Result.Fail("Something was changed after the calculation (a salary, leave, an amount or a rule). Calculate the payroll again.");
        var people = sheets.Select(s => s.UserId).ToList();
        var charged = await (from c in db.HrSalaryCharges
                             join t in db.TsTimesheets on c.TimesheetId equals t.TimesheetId
                             join u in db.Users on t.UserId equals u.UserId
                             where c.ReversedAt == null && t.Year == month.MonthStart.Year && t.Month == month.MonthStart.Month && people.Contains(t.UserId)
                             select u.FullName).Distinct().ToListAsync();
        if (charged.Count > 0)
            return Result.Fail($"The salary of this month was already charged to a budget without the payroll for {string.Join(", ", charged.Take(5))}. Reverse those charges on the Project salary costs page first.");
        (month.Status, month.ApprovedById, month.ApprovedAt) = (PayrollMonth.Approved, userId, DateTime.Now);
        var saved = await db.TrySaveAsync();
        if (saved.Ok) await tx.CommitAsync();
        return saved;
    }

    private async Task<Result?> ApproveBlockedAsync(ErbDbContext db, int userId) =>
        await ViewBlockedAsync(db, userId) ?? ((await HrRules.ScopeAsync(db, pages, userId)).Rights.CanView(AppPages.HrPayrollApprove)
            ? null : Result.Fail("Your role may not approve the payroll. An administrator can tick \"Payroll: approve\" on the Roles page."));

    /// <summary>Unlocks an approved month so that it can be corrected. Its budget charges must be reversed before.</summary>
    public async Task<Result> ReopenAsync(int monthId, string? reason, int userId)
    {
        if (string.IsNullOrWhiteSpace(reason)) return Result.Fail("Write why the payroll is reopened.");
        if (reason.Trim().Length > 500) return Result.Fail("The reason can have at most 500 characters.");
        await using var db = await factory.CreateDbContextAsync();
        if (await ApproveBlockedAsync(db, userId) is { } blocked) return blocked;
        await using var tx = await db.Database.BeginTransactionAsync();
        var month = await db.PayrollMonths.FirstOrDefaultAsync(m => m.MonthId == monthId);
        if (month?.Status != PayrollMonth.Approved) return Result.Fail("This payroll is not approved.");
        if (await IsChargedAsync(db, monthId)) return Result.Fail("This payroll is already charged to the budgets. Reverse its charges on the Project salary costs page first.");
        (month.Status, month.ApprovedById, month.ApprovedAt) = (PayrollMonth.Calculated, null, null);
        (month.ReopenedById, month.ReopenedAt, month.ReopenReason) = (userId, DateTime.Now, reason.Trim());
        var saved = await db.TrySaveAsync();
        if (saved.Ok) await tx.CommitAsync();
        return saved;
    }

    // ============================================================ Amounts per employee

    public async Task<List<PayAmountRow>> GetAmountsAsync(int itemId, DateOnly month, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await ViewBlockedAsync(db, userId) is not null) return new();
        month = First(month);
        var end = month.AddMonths(1).AddDays(-1);
        if (await db.PayrollItems.AsNoTracking().FirstOrDefaultAsync(i => i.ItemId == itemId) is not { } item) return new();
        var baseCurrency = await BaseCurrencyAsync(db);
        var settings = await SettingsAsync(db);
        var run = await db.PayrollMonths.AsNoTracking().Where(m => m.MonthStart <= month).OrderByDescending(m => m.MonthStart).FirstOrDefaultAsync()
                  ?? new PayrollMonth { Currency = settings.Currency, ExchangeRate = settings.StartExchangeRate };
        var amounts = (await db.PayrollAmounts.AsNoTracking().Where(a => a.ItemId == itemId && a.FromMonth <= month).ToListAsync()).ToLookup(a => a.UserId);
        return (await PeopleAsync(db, month, end)).Select(x =>
        {
            var mine = amounts[x.Profile.UserId].ToList();
            var now = AmountOn(mine, month);
            var currency = x.Profile.SalaryCurrency.Trim();
            var rate = currency == baseCurrency ? 1m : currency == run.Currency.Trim() ? run.ExchangeRate : x.Profile.SalaryExchangeRate;
            return new PayAmountRow
            {
                UserId = x.Profile.UserId, Code = x.Profile.EmployeeCode, Name = x.Name, Office = x.Office, Currency = currency, IsMe = x.Profile.UserId == userId,
                InForce = now?.Amount ?? DefaultFor(item, run, currency, rate),
                Source = now is null ? (item.IsForAll ? "Default" : "") : now.OneMonth ? "This month only" : $"Since {now.FromMonth.ToString("MMM yyyy", En)}",
                StandingHere = mine.FirstOrDefault(a => !a.OneMonth && a.FromMonth == month)?.Amount, OneMonthHere = mine.FirstOrDefault(a => a.OneMonth && a.FromMonth == month)?.Amount
            };
        }).ToList();
    }

    private static async Task<List<(HrEmployeeProfile Profile, string Name, string Office)>> PeopleAsync(ErbDbContext db, DateOnly first, DateOnly last)
    {
        var rows = await (from p in db.HrEmployeeProfiles.AsNoTracking()
                          join u in db.Users.AsNoTracking() on p.UserId equals u.UserId
                          join l in db.Locations.AsNoTracking() on u.LocationId equals (int?)l.LocationId into offices
                          from l in offices.DefaultIfEmpty()
                          where (u.IsActive || (p.EndDate != null && p.EndDate >= first)) && (p.HireDate == null || p.HireDate <= last) && (p.EndDate == null || p.EndDate >= first)
                          orderby u.FullName
                          select new { p, u.FullName, Office = l == null ? "" : l.LocationName }).ToListAsync();
        return rows.Select(r => (r.p, r.FullName, r.Office)).ToList();
    }

    /// <summary>
    /// Saves amounts of one type for several employees: from the month on, or for that month only. An empty amount takes back what was
    /// entered for exactly that month, so the earlier amount or the default counts again. 0 stops an amount.
    /// </summary>
    public async Task<Result> SaveAmountsAsync(int itemId, DateOnly month, bool oneMonth, IReadOnlyDictionary<int, decimal?> changes, int userId)
    {
        if (changes.Count == 0) return Result.Fail("Nothing was changed.");
        month = First(month);
        await using var db = await factory.CreateDbContextAsync();
        if (await EditBlockedAsync(db, userId) is { } blocked) return blocked;
        if (changes.ContainsKey(userId)) return Result.Fail("Nobody changes their own pay. Ask a colleague to enter your amounts.");
        if (changes.Values.Any(v => v < 0)) return Result.Fail("An amount cannot be negative.");
        if (!await db.PayrollItems.AnyAsync(i => i.ItemId == itemId && i.IsActive)) return Result.Fail("This type is switched off on the Payroll settings page.");
        var locked = await db.PayrollMonths.Where(m => m.Status == PayrollMonth.Approved && (oneMonth ? m.MonthStart == month : m.MonthStart >= month))
            .OrderByDescending(m => m.MonthStart).Select(m => (DateOnly?)m.MonthStart).FirstOrDefaultAsync();
        if (locked is { } l) return Result.Fail(oneMonth ? $"The payroll of {MonthName(l)} is approved. Reopen it, or choose a later month." : $"The payroll of {MonthName(l)} is approved. Choose a month after it.");
        var ids = changes.Keys.ToList();
        if (await db.HrEmployeeProfiles.CountAsync(p => ids.Contains(p.UserId)) != ids.Count) return Result.Fail("An employee no longer exists. Reload the page.");
        var existing = await db.PayrollAmounts.Where(a => a.ItemId == itemId && a.FromMonth == month && a.OneMonth == oneMonth && ids.Contains(a.UserId)).ToDictionaryAsync(a => a.UserId);
        foreach (var (id, amount) in changes)
        {
            var row = existing.GetValueOrDefault(id);
            if (amount is not decimal value) { if (row is not null) db.PayrollAmounts.Remove(row); continue; }
            if (row is null) db.PayrollAmounts.Add(row = new PayrollAmount { UserId = id, ItemId = itemId, FromMonth = month, OneMonth = oneMonth });
            (row.Amount, row.UpdatedById, row.UpdatedAt) = (Math.Round(value, 2, MidpointRounding.AwayFromZero), userId, DateTime.Now);
        }
        return await db.TrySaveAsync();
    }

    // ============================================================ Pay details

    public async Task<List<PayDetailRow>> GetDetailsAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await ViewBlockedAsync(db, userId) is not null) return new();
        var details = await db.PayrollEmployees.AsNoTracking().ToDictionaryAsync(d => d.UserId);
        var today = DateOnly.FromDateTime(DateTime.Today);
        return (await PeopleAsync(db, First(today).AddMonths(-1), DateOnly.MaxValue)).Select(x =>
            new PayDetailRow(details.GetValueOrDefault(x.Profile.UserId) ?? new PayrollEmployee { UserId = x.Profile.UserId }, x.Profile.EmployeeCode, x.Name, x.Office, x.Profile.UserId == userId)).ToList();
    }

    public async Task<Result> SaveDetailsAsync(PayrollEmployee input, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await EditBlockedAsync(db, userId) is { } blocked) return blocked;
        if (input.UserId == userId) return Result.Fail("Nobody changes their own pay details. Ask a colleague.");
        if (!StaffGroups.Contains(input.StaffGroup)) return Result.Fail("Choose the staff group.");
        if (!await db.HrEmployeeProfiles.AnyAsync(p => p.UserId == input.UserId)) return Result.Fail("This employee no longer exists.");
        var row = await db.PayrollEmployees.FirstOrDefaultAsync(d => d.UserId == input.UserId);
        if (row is null) db.PayrollEmployees.Add(row = new PayrollEmployee { UserId = input.UserId });
        else if (input.RowVersion is not null) db.Entry(row).Property(d => d.RowVersion).OriginalValue = input.RowVersion;
        else return Result.Fail("Someone else entered these details in the meantime. Reload the page.");
        (row.StaffGroup, row.OnPayroll, row.HasInsurance, row.PaysZakat) = (input.StaffGroup, input.OnPayroll, input.HasInsurance, input.PaysZakat);
        (row.BankName, row.BankBranch, row.BankAccount, row.AccountHolder) = (Text(input.BankName), Text(input.BankBranch), Text(input.BankAccount), Text(input.AccountHolder));
        (row.UpdatedById, row.UpdatedAt) = (userId, DateTime.Now);
        return await db.TrySaveAsync();
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // ============================================================ Pay slips

    /// <summary>The approved months that have a pay slip for the user, or every approved month for somebody who runs the payroll.</summary>
    public async Task<(List<DateOnly> Months, bool SeesAll)> GetPayslipMonthsAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var all = await ViewBlockedAsync(db, userId) is null;
        var months = await db.PayrollMonths.AsNoTracking().Where(m => m.Status == PayrollMonth.Approved && (all || db.PayrollSheets.Any(s => s.MonthId == m.MonthId && s.UserId == userId)))
            .OrderByDescending(m => m.MonthStart).Select(m => m.MonthStart).ToListAsync();
        return (months, all);
    }

    /// <summary>The pay slips of an approved month: the user's own, or everybody's for somebody who runs the payroll.</summary>
    public async Task<List<Payslip>> GetPayslipsAsync(DateOnly month, bool everybody, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (everybody && await ViewBlockedAsync(db, userId) is not null) return new();
        if (!everybody && !await db.Users.AnyAsync(u => u.UserId == userId && u.IsActive)) return new();
        var start = First(month);
        var sheets = await (from s in db.PayrollSheets.AsNoTracking().Include(s => s.Items)
                            join m in db.PayrollMonths.AsNoTracking() on s.MonthId equals m.MonthId
                            where m.MonthStart == start && m.Status == PayrollMonth.Approved && (everybody || s.UserId == userId)
                            orderby s.EmployeeName
                            select s).ToListAsync();
        if (sheets.Count == 0) return new();
        var offices = await db.Locations.AsNoTracking().ToDictionaryAsync(l => l.LocationId, l => l.LocationName);
        var names = await db.PayrollItems.AsNoTracking().ToDictionaryAsync(i => i.ItemId, i => i.NameAr);
        var rule = await RuleOnAsync(db, start);
        return sheets.Select(s => new Payslip(s, start, s.LocationId is int l ? offices.GetValueOrDefault(l, "") : "", names, rule)).ToList();
    }

    // ============================================================ Settings, rules and types

    private static async Task<PayrollSetting> SettingsAsync(ErbDbContext db) => await db.PayrollSettings.AsNoTracking().FirstOrDefaultAsync() ?? new PayrollSetting();

    public async Task<PayrollSetting> GetSettingsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var s = await SettingsAsync(db);
        s.Currency = s.Currency.Trim();
        return s;
    }

    /// <summary>Accounts that can hold what still has to be paid to the tax office and the insurance.</summary>
    public async Task<List<ChartOfAccount>> GetLiabilityAccountsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.ChartOfAccounts.AsNoTracking().Where(a => a.AccountType == "Liability" && a.IsPostable && a.IsActive).OrderBy(a => a.AccountCode).ToListAsync();
    }

    public async Task<Result> SaveSettingsAsync(PayrollSetting input, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await SettingsBlockedAsync(db, userId) is { } blocked) return blocked;
        var row = await db.PayrollSettings.FirstOrDefaultAsync();
        if (row is null) return Result.Fail("The payroll settings are missing. Run ngo_procurement_alter_41_payroll.sql again.");
        db.Entry(row).Property(s => s.RowVersion).OriginalValue = input.RowVersion;
        var currency = input.Currency.Trim().ToUpperInvariant();
        if (currency.Length != 3 || !currency.All(char.IsAsciiLetter)) return Result.Fail("Enter the currency as three letters, such as USD.");
        if (input.StartExchangeRate <= 0) return Result.Fail("Enter the exchange rate.");
        if (input.StartNissab < 0 || input.StartBasicNeeds < 0) return Result.Fail("Nissab and basic needs cannot be negative.");
        if (input.PayableAccountId is int a && !await db.ChartOfAccounts.AnyAsync(x => x.AccountId == a && x.AccountType == "Liability" && x.IsPostable && x.IsActive))
            return Result.Fail("Choose a liability account that takes entries.");
        if (currency != row.Currency.Trim() && await db.PayrollMonths.AnyAsync(m => m.Status != PayrollMonth.Approved))
            return Result.Fail("Approve or delete the open payroll month before you change the payroll currency.");
        (row.Currency, row.StartExchangeRate, row.StartNissab, row.StartBasicNeeds, row.PayableAccountId) = (currency, input.StartExchangeRate, input.StartNissab, input.StartBasicNeeds, input.PayableAccountId);
        (row.UpdatedById, row.UpdatedAt) = (userId, DateTime.Now);
        return await db.TrySaveAsync();
    }

    /// <summary>The pay rules, newest first, each with the last approved month that used it (then it can no longer be changed).</summary>
    public async Task<List<(PayrollRule Rule, bool Used, string? CheckedBy)>> GetRulesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var rules = await db.PayrollRules.AsNoTracking().OrderByDescending(r => r.EffectiveFrom).ToListAsync();
        var names = await NamesAsync(db, rules.Select(r => r.CheckedById));
        var used = new List<(PayrollRule, bool, string?)>();
        foreach (var r in rules) used.Add((r, await RuleUsedAsync(db, r.RuleId, r.EffectiveFrom), Name(names, r.CheckedById)));
        return used;
    }

    /// <summary>An approved month was worked out with this rule.</summary>
    private static async Task<bool> RuleUsedAsync(ErbDbContext db, int ruleId, DateOnly from)
    {
        var next = await db.PayrollRules.Where(r => r.EffectiveFrom > from && r.RuleId != ruleId).OrderBy(r => r.EffectiveFrom).Select(r => (DateOnly?)r.EffectiveFrom).FirstOrDefaultAsync();
        return await db.PayrollMonths.AnyAsync(m => m.Status == PayrollMonth.Approved && m.MonthStart >= from && (next == null || m.MonthStart < next));
    }

    public async Task<Result> SaveRuleAsync(PayrollRule input, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await SettingsBlockedAsync(db, userId) is { } blocked) return blocked;
        var from = First(input.EffectiveFrom);
        if (from.Year is < 2000 or > 2100) return Result.Fail("Choose the month from which the rules count.");
        decimal[] percents = [input.CostOfLivingPercent, input.TransportPercent, input.EmployeeNsiPercent, input.EmployerNsiPercent, input.TaxPercent, input.AllowanceTaxPercent, input.ZakatPercent];
        if (percents.Any(p => p < 0 || p > 100) || input.CostOfLivingPercent + input.TransportPercent > 100) return Result.Fail("A percent is between 0 and 100.");
        if (input.TaxExemptAmount < 0 || input.TaxFixedAmount < 0) return Result.Fail("The tax amounts cannot be negative.");
        var row = input.RuleId == 0 ? new PayrollRule() : await db.PayrollRules.FirstOrDefaultAsync(r => r.RuleId == input.RuleId);
        if (row is null) return Result.Fail("These rules no longer exist.");
        if (input.RuleId != 0)
        {
            db.Entry(row).Property(r => r.RowVersion).OriginalValue = input.RowVersion;
            if (await RuleUsedAsync(db, row.RuleId, row.EffectiveFrom)) return Result.Fail("An approved payroll used these rules. Add new rules from a later month instead.");
        }
        if (await db.PayrollMonths.Where(m => m.Status == PayrollMonth.Approved && m.MonthStart >= from).AnyAsync()) return Result.Fail($"There is an approved payroll in or after {MonthName(from)}. Choose a later month.");
        if (await db.PayrollRules.AnyAsync(r => r.EffectiveFrom == from && r.RuleId != row.RuleId)) return Result.Fail($"There are already rules from {MonthName(from)}. Edit those.");
        if (input.RuleId == 0) db.PayrollRules.Add(row);
        row.EffectiveFrom = from;
        (row.CostOfLivingPercent, row.TransportPercent, row.EmployeeNsiPercent, row.EmployerNsiPercent) = (input.CostOfLivingPercent, input.TransportPercent, input.EmployeeNsiPercent, input.EmployerNsiPercent);
        (row.TaxPercent, row.TaxExemptAmount, row.TaxFixedAmount, row.AllowanceTaxPercent, row.ZakatPercent) = (input.TaxPercent, input.TaxExemptAmount, input.TaxFixedAmount, input.AllowanceTaxPercent, input.ZakatPercent);
        (row.CheckedById, row.CheckedAt) = (null, null);   // changed values are checked again
        (row.UpdatedById, row.UpdatedAt) = (userId, DateTime.Now);
        return await db.TrySaveAsync();
    }

    /// <summary>Finance confirms that the values are right. Until then no month that uses them can be approved.</summary>
    public async Task<Result> ConfirmRuleAsync(int ruleId, byte[] rowVersion, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await SettingsBlockedAsync(db, userId) is { } blocked) return blocked;
        var row = await db.PayrollRules.FirstOrDefaultAsync(r => r.RuleId == ruleId);
        if (row is null) return Result.Fail("These rules no longer exist.");
        db.Entry(row).Property(r => r.RowVersion).OriginalValue = rowVersion;
        (row.CheckedById, row.CheckedAt) = (userId, DateTime.Now);
        return await db.TrySaveAsync();
    }

    public async Task<List<PayrollItem>> GetItemsAsync(bool activeOnly = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.PayrollItems.AsNoTracking().Where(i => !activeOnly || i.IsActive).OrderBy(i => i.Kind).ThenBy(i => i.SortOrder).ThenBy(i => i.Name).ToListAsync();
    }

    public async Task<Result> SaveItemAsync(PayrollItem input, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await SettingsBlockedAsync(db, userId) is { } blocked) return blocked;
        if (string.IsNullOrWhiteSpace(input.Name)) return Result.Fail("Enter the name.");
        if (input.Name.Trim().Length > 100 || input.NameAr?.Trim().Length > 100) return Result.Fail("A name can have at most 100 characters.");
        if (input.Kind is not (PayrollItem.Allowance or PayrollItem.Deduction)) return Result.Fail("Choose allowance or deduction.");
        if (input.DefaultAmount < 0) return Result.Fail("The amount cannot be negative.");
        var row = input.ItemId == 0 ? new PayrollItem { Kind = input.Kind } : await db.PayrollItems.FirstOrDefaultAsync(i => i.ItemId == input.ItemId);
        if (row is null) return Result.Fail("This type no longer exists.");
        if (input.ItemId == 0) db.PayrollItems.Add(row); else db.Entry(row).Property(i => i.RowVersion).OriginalValue = input.RowVersion;
        var allowance = row.Kind == PayrollItem.Allowance;
        (row.Name, row.NameAr, row.DefaultAmount, row.IsForAll, row.IsActive, row.SortOrder) = (input.Name.Trim(), Text(input.NameAr), input.DefaultAmount, input.IsForAll, input.IsActive, input.SortOrder);
        (row.IsProrated, row.IsTaxed, row.IsTax, row.ReducesCost) = (input.IsProrated, allowance && input.IsTaxed, !allowance && input.IsTax, !allowance && input.ReducesCost);
        (row.UpdatedById, row.UpdatedAt) = (userId, DateTime.Now);
        return await db.TrySaveAsync();
    }
}
