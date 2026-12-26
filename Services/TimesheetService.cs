using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Monthly timesheets (alter_37). One per employee and month: the split of the month's salary between projects, and the hours of each day.
//   - What no project pays goes to the company budget, so the split always adds up to the salary.
//   - Draft and Rejected can be edited. Submitted waits for the HR supervisor. Approved can be charged to the budgets (SalaryChargeService).
//   - The scan of the signed sheet locks it.
// Nothing here changes a budget.

/// <summary>A project's part of the month as edited: a percent of the salary.</summary>
public sealed class SplitEdit
{
    public int ProjectId { get; set; }
    public decimal Percentage { get; set; }
    /// <summary>The exact amount when it was typed as an amount; otherwise it is worked out from the percent.</summary>
    public decimal? Amount { get; set; }
    public int? BudgetLineId { get; set; }
    public int? SubBudgetLineId { get; set; }
}

public sealed record TimesheetRow(int UserId, string Code, string Name, string Office, int? TimesheetId, string Status, decimal Hours, bool MayDecide, bool MayEdit,
                                  bool HasSigned);

public sealed record SplitView(int ProjectId, string Code, string Name, bool IsCompany, decimal Percentage, decimal? Amount,
                               int? BudgetLineId, int? SubBudgetLineId, string? LineLabel);

public sealed class TimesheetDetail
{
    public TsTimesheet Sheet { get; init; } = null!;
    public string EmployeeName { get; init; } = "";
    public string EmployeeCode { get; init; } = "";
    public string? JobTitle { get; init; }
    public string Office { get; init; } = "";
    public string? SupervisorName { get; init; }
    public string? DecidedBy { get; init; }
    public List<SplitView> Split { get; init; } = new();
    public List<SalaryLineOption> LineOptions { get; init; } = new();
    public Dictionary<(int ProjectId, DateOnly Day), decimal> Hours { get; init; } = new();
    public HashSet<DateOnly> LeaveDays { get; init; } = new();
    public HashSet<DayOfWeek> Weekend { get; init; } = new();
    public HrSetting Settings { get; init; } = null!;
    public int CompanyProjectId { get; init; }
    public bool MaySeeSalary { get; init; }
    public bool MayEdit { get; init; }
    public bool MayDecide { get; init; }
    public bool MayReopen { get; init; }
    public bool MayUploadSigned { get; init; }
    public bool HasCharges { get; init; }
    public List<string> Warnings { get; init; } = new();

    public DateOnly First => new(Sheet.Year, Sheet.Month, 1);
    public int Days => DateTime.DaysInMonth(Sheet.Year, Sheet.Month);
}

public sealed partial class TimesheetService(IDbContextFactory<ErbDbContext> factory, PageAccess pages, FileStore files, SalaryChargeService salaries)
{
    private const string Gone = "This timesheet no longer exists.";
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record Person(HrEmployeeProfile Profile, User User);

    private static async Task<Person?> PersonAsync(ErbDbContext db, HrScope scope, int employeeId)
    {
        var row = await (from p in db.HrEmployeeProfiles.AsNoTracking()
                         join u in db.Users.AsNoTracking() on p.UserId equals u.UserId
                         where p.UserId == employeeId
                         select new { p, u }).FirstOrDefaultAsync();
        return row is not null && scope.MaySee(row.p, row.u.LocationId) ? new Person(row.p, row.u) : null;
    }

    private static bool MayFill(HrScope scope, Person x) => x.User.UserId == scope.UserId || scope.MayManage(x.User.LocationId);

    private static bool Employed(HrEmployeeProfile p, int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        return (p.HireDate is not DateOnly h || h <= first.AddMonths(1).AddDays(-1)) && (p.EndDate is not DateOnly e || e >= first);
    }

    private static bool Open(string status) => status is "Draft" or "Rejected";

    // ============================================================ Reading

    /// <summary>The employees the user sees with their timesheet of the month ("Not started" when there is none).</summary>
    public async Task<List<TimesheetRow>> GetMonthAsync(int year, int month, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        var people = await (from p in db.HrEmployeeProfiles.AsNoTracking()
                            join u in db.Users.AsNoTracking() on p.UserId equals u.UserId
                            orderby u.FullName
                            select new { p, u }).ToListAsync();
        var sheets = await db.TsTimesheets.AsNoTracking().Where(t => t.Year == year && t.Month == month)
            .Select(t => new { t.TimesheetId, t.UserId, t.Status, t.SignedFilePath, Hours = t.DailyEntries.Sum(d => (decimal?)d.Hours) ?? 0m }).ToDictionaryAsync(t => t.UserId);
        var offices = await Offices.NamesAsync(db);
        var rows = new List<TimesheetRow>();
        foreach (var x in people.Where(x => scope.MaySee(x.p, x.u.LocationId)))
        {
            var sheet = sheets.GetValueOrDefault(x.u.UserId);
            if (sheet is null && (!x.u.IsActive || !Employed(x.p, year, month))) continue;
            rows.Add(new TimesheetRow(x.u.UserId, x.p.EmployeeCode, x.u.FullName, x.u.LocationId is int l ? offices.GetValueOrDefault(l, "") : "",
                sheet?.TimesheetId, sheet?.Status ?? "NotStarted", sheet?.Hours ?? 0m,
                sheet?.Status == "Submitted" && await HrRules.DecideBlockedAsync(db, scope, x.p, x.u.LocationId) is null,
                (sheet is null || Open(sheet.Status)) && MayFill(scope, new Person(x.p, x.u)), sheet?.SignedFilePath is not null));
        }
        return rows;
    }

    /// <summary>Submitted timesheets of any month that wait for the user.</summary>
    public async Task<List<(int UserId, string Name, int Year, int Month)>> GetWaitingAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        var rows = await (from t in db.TsTimesheets.AsNoTracking()
                          join p in db.HrEmployeeProfiles.AsNoTracking() on t.UserId equals p.UserId
                          join u in db.Users.AsNoTracking() on t.UserId equals u.UserId
                          where t.Status == "Submitted"
                          orderby t.Year, t.Month, u.FullName
                          select new { t.UserId, u.FullName, t.Year, t.Month, p, u.LocationId }).ToListAsync();
        var result = new List<(int, string, int, int)>();
        foreach (var r in rows)
            if (await HrRules.DecideBlockedAsync(db, scope, r.p, r.LocationId) is null) result.Add((r.UserId, r.FullName, r.Year, r.Month));
        return result;
    }

    /// <summary>
    /// The projects a month can be split between: running in that month, without the company budget (it takes the rest by itself).
    /// </summary>
    public async Task<List<Project>> GetProjectsAsync(int year, int month)
    {
        await using var db = await factory.CreateDbContextAsync();
        var company = await CompanyBudgets.GetAsync(db);
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        return await db.Projects.AsNoTracking()
            .Where(p => (company == null || p.ProjectId != company.ProjectId) && (p.StartDate == null || p.StartDate <= last) && (p.EndDate == null || p.EndDate >= first))
            .OrderBy(p => p.ProjectCode).ToListAsync();
    }

    /// <summary>
    /// The timesheet of an employee and month. When there is none yet a blank one is shown, with last month's split; it is saved only
    /// by the first Save. Null when the user may not see the employee.
    /// </summary>
    public async Task<(TimesheetDetail? Detail, string? Error)> GetAsync(int employeeId, int year, int month, int userId)
    {
        if (year is < 2000 or > 2100 || month is < 1 or > 12) return (null, "Choose a month.");
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        await HrRules.ApplyDuePromotionsAsync(db);
        if (await PersonAsync(db, scope, employeeId) is not { } x)
            return (null, employeeId == userId ? "You have no HR record yet. Open Timesheets and press My timesheet." : HrRules.Refused);
        if (await CompanyBudgets.GetAsync(db) is not { } company) return (null, "Run ngo_procurement_alter_36_company_budget.sql on the database first.");
        var settings = await HrRules.SettingsAsync(db);

        var sheet = await db.TsTimesheets.AsNoTracking().Include(t => t.Allocations).Include(t => t.DailyEntries)
            .FirstOrDefaultAsync(t => t.UserId == employeeId && t.Year == year && t.Month == month);
        var blocked = sheet is null ? NewBlocked(x, year, month) : null;
        if (sheet is null)
        {
            var salary = await SalaryAsync(db, x.Profile, year, month);
            sheet = new TsTimesheet { UserId = employeeId, Year = year, Month = month, Status = "Draft", SalarySnapshot = salary, SalaryCurrency = x.Profile.SalaryCurrency.Trim(),
                                      SalaryExchangeRate = x.Profile.SalaryExchangeRate };
            var running = (await GetProjectsAsync(year, month)).Select(p => p.ProjectId).ToHashSet();
            var defaults = await DefaultRowsAsync(db, employeeId);
            List<SplitEdit> start;
            if (defaults.Count > 0)
            {
                start = defaults.Where(d => running.Contains(d.ProjectId)).ToList();
            }
            else
            {
                var previous = await db.TsTimesheets.AsNoTracking().Include(t => t.Allocations)
                    .Where(t => t.UserId == employeeId && (t.Year < year || (t.Year == year && t.Month < month))).OrderByDescending(t => t.Year).ThenByDescending(t => t.Month).FirstOrDefaultAsync();
                start = previous?.Allocations.Where(a => running.Contains(a.ProjectId)).Select(a => new SplitEdit { ProjectId = a.ProjectId, Percentage = a.Percentage }).ToList() ?? new();
            }
            sheet.Allocations = Build(start, salary, company.ProjectId).Rows!;
        }

        var projectIds = sheet.Allocations.Select(a => a.ProjectId).Concat(sheet.DailyEntries.Select(d => d.ProjectId)).Distinct().ToList();
        var projects = await db.Projects.AsNoTracking().Where(p => projectIds.Contains(p.ProjectId)).ToDictionaryAsync(p => p.ProjectId);
        var office = x.User.LocationId;
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var leave = await db.HrVacations.AsNoTracking().Where(v => v.UserId == employeeId && v.Status == "Approved" && v.StartDate <= last && v.EndDate >= first).ToListAsync();
        var weekend = HrRules.Weekend(settings);
        var leaveDays = leave.SelectMany(v => Enumerable.Range(0, v.EndDate.DayNumber - v.StartDate.DayNumber + 1).Select(i => v.StartDate.AddDays(i)))
            .Where(d => d >= first && d <= last && !weekend.Contains(d.DayOfWeek)).ToHashSet();
        var people = await db.Users.AsNoTracking().Where(u => u.UserId == x.Profile.SupervisorUserId || u.UserId == sheet.DecidedById).ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var seesSalary = scope.MaySeeSalary(employeeId, office);
        var optionProjectIds = (await GetProjectsAsync(year, month)).Select(p => p.ProjectId)
            .Concat(sheet.Allocations.Select(a => a.ProjectId)).Where(id => id != company.ProjectId).Distinct().ToList();
        var lineOptions = await salaries.GetLinesAsync(optionProjectIds);
        var lineLabels = lineOptions.ToDictionary(o => (o.BudgetLineId, o.SubBudgetLineId), o => o.Label);
        var charged = sheet.TimesheetId != 0 && await db.HrSalaryCharges.AnyAsync(c => c.TimesheetId == sheet.TimesheetId && c.ReversedAt == null);
        var mayDecide = await HrRules.DecideBlockedAsync(db, scope, x.Profile, office) is null;
        var edits = scope.Rights.CanEdit(AppPages.HrTimesheets);

        var detail = new TimesheetDetail
        {
            Sheet = sheet, EmployeeName = x.User.FullName, EmployeeCode = x.Profile.EmployeeCode, JobTitle = x.Profile.JobTitle,
            Office = office is int l ? (await Offices.NamesAsync(db)).GetValueOrDefault(l, "") : "",
            SupervisorName = x.Profile.SupervisorUserId is int s ? people.GetValueOrDefault(s) : null,
            DecidedBy = sheet.DecidedById is int d ? people.GetValueOrDefault(d) : null,
            Split = sheet.Allocations.OrderBy(a => a.ProjectId == company.ProjectId).ThenBy(a => projects[a.ProjectId].ProjectCode)
                .Select(a => new SplitView(a.ProjectId, projects[a.ProjectId].ProjectCode, projects[a.ProjectId].ProjectName, a.ProjectId == company.ProjectId, a.Percentage,
                                           seesSalary ? a.Amount : null, a.BudgetLineId, a.SubBudgetLineId,
                                           a.BudgetLineId is int bl ? lineLabels.GetValueOrDefault((bl, a.SubBudgetLineId)) : null)).ToList(),
            LineOptions = lineOptions,
            Hours = sheet.DailyEntries.ToDictionary(e => (e.ProjectId, e.EntryDate), e => e.Hours),
            LeaveDays = leaveDays, Weekend = weekend, Settings = settings, CompanyProjectId = company.ProjectId, MaySeeSalary = seesSalary,
            MayEdit = edits && blocked is null && Open(sheet.Status) && MayFill(scope, x),
            MayDecide = edits && sheet.Status == "Submitted" && mayDecide,
            MayReopen = edits && sheet.Status is "Approved" or "Locked" && edits && mayDecide && !charged,
            MayUploadSigned = edits && sheet.Status == "Approved" && MayFill(scope, x),
            HasCharges = charged,
            Warnings = WeeklyProblems(sheet, settings, projects.ToDictionary(p => p.Key, p => p.Value.ProjectCode))
        };
        if (!seesSalary) sheet.SalarySnapshot = 0;
        return (detail, blocked);
    }

    private static string? NewBlocked(Person x, int year, int month)
    {
        if (!x.User.IsActive) return "This employee is inactive.";
        if (!Employed(x.Profile, year, month)) return "The employee did not work here in this month.";
        var now = DateTime.Today;
        return new DateOnly(year, month, 1) > new DateOnly(now.Year, now.Month, 1) ? "This month has not started yet." : null;
    }

    /// <summary>The salary of a month is the one valid on its last day.</summary>
    private static async Task<decimal> SalaryAsync(ErbDbContext db, HrEmployeeProfile profile, int year, int month)
    {
        var promotions = await db.HrPromotions.AsNoTracking().Where(p => p.UserId == profile.UserId).ToListAsync();
        return HrRules.SalaryOn(profile, promotions, new DateOnly(year, month, 1).AddMonths(1).AddDays(-1));
    }

    // ============================================================ The split

    /// <summary>Turns the edited split into rows that add up exactly to the salary; the company budget takes what is left.</summary>
    private static (List<TsAllocation>? Rows, string? Error) Build(List<SplitEdit> split, decimal salary, int companyProjectId)
    {
        var rows = new List<TsAllocation>();
        foreach (var s in split)
        {
            if (s.ProjectId <= 0) return (null, "Choose the project of each part.");
            if (s.ProjectId == companyProjectId) continue;   // it takes the rest by itself
            if (rows.Any(r => r.ProjectId == s.ProjectId)) return (null, "A project is in the split twice.");
            var percent = Math.Round(s.Percentage, 2);
            var amount = Money.Line(salary, percent / 100m);
            if (s.Amount is decimal typed && salary > 0)
            {
                amount = Math.Round(typed, 2);
                if (amount < 0 || amount > salary) return (null, "A part cannot be negative or more than the salary.");
                percent = Math.Round(100m * amount / salary, 2, MidpointRounding.AwayFromZero);
            }
            if (percent is < 0 or > 100) return (null, "Each percent must be between 0 and 100.");
            if (percent == 0 && amount == 0) return (null, "Enter a percent for each project, or remove the project.");
            rows.Add(new TsAllocation { ProjectId = s.ProjectId, Percentage = percent, Amount = amount,
                                        BudgetLineId = s.BudgetLineId, SubBudgetLineId = s.SubBudgetLineId });
        }
        var total = rows.Sum(r => r.Percentage);
        var typedAmounts = split.Any(s => s.Amount is not null) && salary > 0;
        if (total > 100 && !(typedAmounts && rows.Sum(r => r.Amount) <= salary)) return (null, $"The split adds up to {total:0.##}%, which is more than 100%.");
        var rest = salary - rows.Sum(r => r.Amount);
        var restPercent = Math.Max(0m, 100m - total);
        if (rows.Count > 0 && (rest < 0 || (restPercent == 0 && rest != 0)))
        {
            if (Math.Abs(rest) > 0.01m * rows.Count) return (null, "The parts add up to more than the salary.");
            rows.MaxBy(r => r.Amount)!.Amount += rest;   // the last cents of rounding go to the biggest part
            rest = 0;
        }
        if (rest > 0 || restPercent > 0 || rows.Count == 0) rows.Add(new TsAllocation { ProjectId = companyProjectId, Percentage = restPercent, Amount = rest });
        return (rows, null);
    }

    /// <summary>For each week, the hours of each project against its share of the salary. Outside the tolerance the sheet cannot be submitted.</summary>
    private static List<string> WeeklyProblems(TsTimesheet sheet, HrSetting settings, Dictionary<int, string> codes)
    {
        var problems = new List<string>();
        foreach (var week in sheet.DailyEntries.GroupBy(e => ActivityStatuses.WeekOf(e.EntryDate)).OrderBy(g => g.Key))
        {
            var total = week.Sum(e => e.Hours);
            foreach (var part in sheet.Allocations)
            {
                var expected = total * part.Percentage / 100m;
                var actual = week.Where(e => e.ProjectId == part.ProjectId).Sum(e => e.Hours);
                if (Math.Abs(actual - expected) > total * settings.WeeklyTolerancePercent / 100m)
                    problems.Add($"Week of {week.Key:yyyy-MM-dd}: {codes.GetValueOrDefault(part.ProjectId)} has {actual:0.##} h, about {expected:0.##} h expected from the split.");
            }
        }
        return problems;
    }

    // ============================================================ Saving and submitting

    /// <summary>Saves the split and the hours. The first save creates the timesheet.</summary>
    public async Task<Result> SaveAsync(int employeeId, int year, int month, List<SplitEdit> split, Dictionary<(int ProjectId, DateOnly Day), decimal> hours,
                                        byte[]? rowVersion, bool submit, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrTimesheets) is { } denied) return denied;
        if (year is < 2000 or > 2100 || month is < 1 or > 12) return Result.Fail("Choose a month.");
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        await HrRules.ApplyDuePromotionsAsync(db);
        if (await PersonAsync(db, scope, employeeId) is not { } x || !MayFill(scope, x)) return Result.Fail(HrRules.Refused);
        if (await CompanyBudgets.GetAsync(db) is not { } company) return Result.Fail("Run ngo_procurement_alter_36_company_budget.sql on the database first.");
        var settings = await HrRules.SettingsAsync(db);

        var sheet = await db.TsTimesheets.Include(t => t.Allocations).Include(t => t.DailyEntries)
            .FirstOrDefaultAsync(t => t.UserId == employeeId && t.Year == year && t.Month == month);
        if (sheet is null)
        {
            if (NewBlocked(x, year, month) is { } blocked) return Result.Fail(blocked);
            sheet = new TsTimesheet { UserId = employeeId, Year = year, Month = month, CreatedAt = DateTime.Now };
            db.TsTimesheets.Add(sheet);
        }
        else
        {
            if (!Open(sheet.Status)) return Result.Fail("Only a draft or a rejected timesheet can be changed.");
            if (rowVersion is null) return Result.Fail("This timesheet was started by someone else. Reload the page.");
            db.Entry(sheet).Property(t => t.RowVersion).OriginalValue = rowVersion;
        }

        // ---- the split, on the salary of the month
        sheet.SalarySnapshot = await SalaryAsync(db, x.Profile, year, month);
        sheet.SalaryCurrency = x.Profile.SalaryCurrency.Trim();
        sheet.SalaryExchangeRate = x.Profile.SalaryExchangeRate;
        if (split.Any(s => s.Amount is not null) && !scope.MaySeeSalary(employeeId, x.User.LocationId)) return Result.Fail("Enter the split in percent.");
        var (parts, error) = Build(split, sheet.SalarySnapshot, company.ProjectId);
        if (error is not null) return Result.Fail(error);
        var running = (await GetProjectsAsync(year, month)).Select(p => p.ProjectId).ToHashSet();
        var had = sheet.Allocations.Select(a => a.ProjectId).ToHashSet();
        if (parts!.Any(p => p.ProjectId != company.ProjectId && !running.Contains(p.ProjectId) && !had.Contains(p.ProjectId)))
            return Result.Fail("A project of the split is not running in this month.");
        foreach (var p in parts!.Where(p => p.ProjectId != company.ProjectId && p.BudgetLineId is not null))
        {
            if (!await db.BudgetLines.AnyAsync(b => b.BudgetLineId == p.BudgetLineId && b.ProjectId == p.ProjectId))
                return Result.Fail("A budget line of the split belongs to another project.");
            if (p.SubBudgetLineId is int sub && !await db.SubBudgetLines.AnyAsync(s => s.SubBudgetLineId == sub && s.BudgetLineId == p.BudgetLineId))
                return Result.Fail("A sub-budget line of the split does not match its budget line.");
        }

        // ---- the hours
        var allowed = parts!.Select(p => p.ProjectId).ToHashSet();
        var entries = new List<TsDailyEntry>();
        foreach (var ((projectId, day), value) in hours)
        {
            var h = Math.Round(value, 2);
            if (h == 0) continue;
            if (day.Year != year || day.Month != month) return Result.Fail("The hours must be inside the month.");
            if (h is < 0 or > 24) return Result.Fail($"{day:yyyy-MM-dd}: the hours must be between 0 and 24.");
            if (!allowed.Contains(projectId)) return Result.Fail("There are hours on a project that has no part of the salary.");
            entries.Add(new TsDailyEntry { ProjectId = projectId, EntryDate = day, Hours = h });
        }
        if (entries.GroupBy(e => e.EntryDate).FirstOrDefault(g => g.Sum(e => e.Hours) > 24) is { } full) return Result.Fail($"{full.Key:yyyy-MM-dd} has more than 24 hours.");

        // the old rows leave first, so their unique keys are free for the new ones. A part keeps the budget line chosen before.
        var chosen = sheet.Allocations.Where(a => a.BudgetLineId != null).GroupBy(a => a.ProjectId).ToDictionary(g => g.Key, g => (g.First().BudgetLineId, g.First().SubBudgetLineId));
        db.TsAllocations.RemoveRange(sheet.Allocations.ToList());
        db.TsDailyEntries.RemoveRange(sheet.DailyEntries.ToList());
        sheet.UpdatedAt = DateTime.Now;
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        if (chosen.Count == 0) chosen = await LastLinesAsync(db, employeeId, sheet.TimesheetId);
        foreach (var part in parts!)
        {
            if (part.ProjectId == company.ProjectId) { part.BudgetLineId = company.SalaryBudgetLineId; part.SubBudgetLineId = null; }
            else if (part.BudgetLineId is null && chosen.TryGetValue(part.ProjectId, out var line)) (part.BudgetLineId, part.SubBudgetLineId) = line;
            part.TimesheetId = sheet.TimesheetId;
        }
        foreach (var e in entries) e.TimesheetId = sheet.TimesheetId;
        db.TsAllocations.AddRange(parts);
        db.TsDailyEntries.AddRange(entries);

        if (submit)
        {
            if (entries.Count == 0) return Result.Fail("Enter the hours before you submit.");
            var codes = await db.Projects.AsNoTracking().Where(p => allowed.Contains(p.ProjectId)).ToDictionaryAsync(p => p.ProjectId, p => p.ProjectCode);
            var problems = WeeklyProblems(new TsTimesheet { Allocations = parts, DailyEntries = entries }, settings, codes);
            if (problems.Count > 0) return Result.Fail($"{problems[0]} Adjust the hours or the split before submitting{(problems.Count > 1 ? $" ({problems.Count} such differences)" : "")}.");
            (sheet.Status, sheet.SubmittedAt, sheet.DecidedById, sheet.DecidedAt, sheet.RejectionComment) = ("Submitted", DateTime.Now, null, null, null);
        }
        saved = await db.TrySaveAsync();
        if (saved.Ok) await tx.CommitAsync();
        return saved;
    }

    /// <summary>The budget lines finance chose for this employee's projects last time: a start for the new month.</summary>
    private static async Task<Dictionary<int, (int? BudgetLineId, int? SubBudgetLineId)>> LastLinesAsync(ErbDbContext db, int employeeId, int exceptId)
    {
        var rows = await (from a in db.TsAllocations.AsNoTracking()
                          join t in db.TsTimesheets.AsNoTracking() on a.TimesheetId equals t.TimesheetId
                          where t.UserId == employeeId && t.TimesheetId != exceptId && a.BudgetLineId != null
                          orderby t.Year descending, t.Month descending
                          select new { a.ProjectId, a.BudgetLineId, a.SubBudgetLineId }).ToListAsync();
        var open = await (from s in db.SubBudgetLines.AsNoTracking()
                          join h in db.SubBudgets.AsNoTracking() on s.SubBudgetId equals h.SubBudgetId
                          where h.Status == SubBudgetStatus.Open
                          select s.SubBudgetLineId).ToListAsync();
        return rows.Where(r => r.SubBudgetLineId is not int s || open.Contains(s)).GroupBy(r => r.ProjectId)
            .ToDictionary(g => g.Key, g => (g.First().BudgetLineId, g.First().SubBudgetLineId));
    }

    // ============================================================ Deciding

    private async Task<(TsTimesheet? Sheet, Person? Person, HrScope Scope)> OpenAsync(ErbDbContext db, int timesheetId, int userId)
    {
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        var sheet = await db.TsTimesheets.FirstOrDefaultAsync(t => t.TimesheetId == timesheetId);
        return sheet is null ? (null, null, scope) : (sheet, await PersonAsync(db, scope, sheet.UserId), scope);
    }

    public async Task<Result> DecideAsync(int timesheetId, bool approve, string? comment, byte[] rowVersion, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrTimesheets) is { } denied) return denied;
        if (!approve && string.IsNullOrWhiteSpace(comment)) return Result.Fail("Write why the timesheet is rejected.");
        if (comment?.Trim().Length > 500) return Result.Fail("The comment can have at most 500 characters.");
        await using var db = await factory.CreateDbContextAsync();
        var (sheet, x, scope) = await OpenAsync(db, timesheetId, userId);
        if (sheet is null || x is null) return Result.Fail(Gone);
        if (await HrRules.DecideBlockedAsync(db, scope, x.Profile, x.User.LocationId) is { } blocked) return Result.Fail(blocked);
        if (sheet.Status != "Submitted") return Result.Fail("This timesheet is not waiting for approval.");
        db.Entry(sheet).Property(t => t.RowVersion).OriginalValue = rowVersion;   // approve what was on the screen
        if (approve && sheet.SalarySnapshot == 0 && await FillSalaryAsync(db, sheet, x.Profile) is { } error) return Result.Fail(error);
        (sheet.Status, sheet.DecidedById, sheet.DecidedAt, sheet.RejectionComment) = (approve ? "Approved" : "Rejected", userId, DateTime.Now, approve ? null : Clean(comment));
        sheet.UpdatedAt = DateTime.Now;
        return await db.TrySaveAsync();
    }

    /// <summary>
    /// The employee may have submitted before HR entered the salary: the sheet then has only percents. Approving puts the salary of the
    /// month in, split by the same percents.
    /// </summary>
    private static async Task<string?> FillSalaryAsync(ErbDbContext db, TsTimesheet sheet, HrEmployeeProfile profile)
    {
        var salary = await SalaryAsync(db, profile, sheet.Year, sheet.Month);
        if (salary == 0) return null;
        if (await CompanyBudgets.GetAsync(db) is not { } company) return "Run ngo_procurement_alter_36_company_budget.sql on the database first.";
        var parts = await db.TsAllocations.Where(a => a.TimesheetId == sheet.TimesheetId).ToListAsync();
        var (rows, error) = Build(parts.Where(p => p.ProjectId != company.ProjectId).Select(p => new SplitEdit { ProjectId = p.ProjectId, Percentage = p.Percentage }).ToList(), salary, company.ProjectId);
        if (error is not null) return error;
        foreach (var row in rows!)
            if (parts.FirstOrDefault(p => p.ProjectId == row.ProjectId) is { } part) part.Amount = row.Amount;
            else return "The split has no part for the company budget. Send the timesheet back, so that it is saved again.";
        (sheet.SalarySnapshot, sheet.SalaryCurrency, sheet.SalaryExchangeRate) = (salary, profile.SalaryCurrency.Trim(), profile.SalaryExchangeRate);
        return null;
    }

    /// <summary>Gives an approved or locked timesheet back for correction. Not while its salary is charged to a budget.</summary>
    public async Task<Result> ReopenAsync(int timesheetId, string? reason, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrTimesheets) is { } denied) return denied;
        if (string.IsNullOrWhiteSpace(reason)) return Result.Fail("Write why the timesheet is reopened.");
        if (reason.Trim().Length > 480) return Result.Fail("The reason is too long.");
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var (sheet, x, scope) = await OpenAsync(db, timesheetId, userId);
        if (sheet is null || x is null) return Result.Fail(Gone);
        if (await HrRules.DecideBlockedAsync(db, scope, x.Profile, x.User.LocationId) is { } blocked) return Result.Fail(blocked);
        if (sheet.Status is not ("Approved" or "Locked")) return Result.Fail("Only an approved timesheet can be reopened.");
        if (await db.HrSalaryCharges.AnyAsync(c => c.TimesheetId == timesheetId && c.ReversedAt == null))
            return Result.Fail("This salary is charged to a budget. Reverse the charge first (Project salary costs).");
        var file = sheet.SignedFilePath;
        (sheet.Status, sheet.DecidedById, sheet.DecidedAt, sheet.RejectionComment, sheet.SignedFilePath) = ("Rejected", userId, DateTime.Now, "Reopened: " + reason.Trim(), null);
        sheet.UpdatedAt = DateTime.Now;
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        await tx.CommitAsync();
        if (file is not null) await files.DeleteAsync(file);
        return saved;
    }

    // ============================================================ The signed copy

    public async Task<Result> UploadSignedAsync(int timesheetId, IBrowserFile file, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrTimesheets) is { } denied) return denied;
        await using var db = await factory.CreateDbContextAsync();
        var (sheet, x, scope) = await OpenAsync(db, timesheetId, userId);
        if (sheet is null || x is null) return Result.Fail(Gone);
        if (!MayFill(scope, x)) return Result.Fail(HrRules.Refused);
        if (sheet.Status != "Approved") return Result.Fail("The signed copy is added to an approved timesheet.");
        var (result, path) = await files.SaveAsync($"hr/{sheet.UserId}/timesheets", file);
        if (!result.Ok) return result;
        (sheet.SignedFilePath, sheet.Status, sheet.UpdatedAt) = (path, "Locked", DateTime.Now);
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) await files.DeleteAsync(path!);
        return saved;
    }

    /// <summary>The path of the signed copy when the user may see the timesheet, or null. The scan can show the salary, so that tick counts too.</summary>
    public async Task<string?> SignedPathAsync(int timesheetId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var (sheet, x, scope) = await OpenAsync(db, timesheetId, userId);
        return x is not null && scope.MaySeeSalary(x.User.UserId, x.User.LocationId) ? sheet!.SignedFilePath : null;
    }

    // ============================================================ HR payroll defaults (alter_41)

    public sealed record DefaultEmployee(int UserId, string Code, string Name, string Office);

    private static bool IsMissingTable(Microsoft.Data.SqlClient.SqlException ex) => ex.Number == 208;
    private const string RunDefaults = "Run ngo_procurement_alter_41_hr_salary_defaults.sql on the database first.";

    private static async Task<List<SplitEdit>> DefaultRowsAsync(ErbDbContext db, int employeeId)
    {
        try
        {
            return await db.HrSalaryDefaults.AsNoTracking().Where(d => d.UserId == employeeId)
                .OrderBy(d => d.ProjectId)
                .Select(d => new SplitEdit { ProjectId = d.ProjectId, Percentage = d.Percentage, Amount = d.Amount,
                                             BudgetLineId = d.BudgetLineId, SubBudgetLineId = d.SubBudgetLineId })
                .ToListAsync();
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (IsMissingTable(ex)) { return new(); }
    }

    /// <summary>The employees whose defaults this HR user may edit.</summary>
    public async Task<List<DefaultEmployee>> GetDefaultEmployeesAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        if (!scope.EditsEmployees || !scope.SeesSalaries) return new();
        var offices = await Offices.NamesAsync(db);
        var rows = await (from p in db.HrEmployeeProfiles.AsNoTracking()
                          join u in db.Users.AsNoTracking() on p.UserId equals u.UserId
                          orderby u.FullName
                          select new { p, u }).ToListAsync();
        return rows.Where(x => scope.MayManage(x.u.LocationId))
                   .Select(x => new DefaultEmployee(x.u.UserId, x.p.EmployeeCode, x.u.FullName,
                       x.u.LocationId is int l ? offices.GetValueOrDefault(l, "") : "")).ToList();
    }

    public async Task<List<Project>> GetDefaultProjectsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var company = await CompanyBudgets.GetAsync(db);
        return await db.Projects.AsNoTracking()
            .Where(p => company == null || p.ProjectId != company.ProjectId)
            .OrderBy(p => p.ProjectCode).ToListAsync();
    }

    /// <summary>The saved defaults of one employee, with the budget-line options and projects for the page.</summary>
    public async Task<(List<SplitEdit> Rows, List<SalaryLineOption> Lines, List<Project> Projects, string? Error)> GetDefaultsAsync(int employeeId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        if (!scope.EditsEmployees) return (new(), new(), new(), "Your role may only view employees. An administrator can give it Edit on Employees.");
        if (!scope.SeesSalaries) return (new(), new(), new(), "This needs the tick \"See salaries\" on the Roles page.");
        if (await PersonAsync(db, scope, employeeId) is not { } x || !scope.MayManage(x.User.LocationId)) return (new(), new(), new(), HrRules.Refused);
        var projects = await GetDefaultProjectsAsync();
        var lines = await salaries.GetLinesAsync(projects.Select(p => p.ProjectId).ToList());
        try
        {
            var rows = await db.HrSalaryDefaults.AsNoTracking().Where(d => d.UserId == employeeId).OrderBy(d => d.ProjectId)
                .Select(d => new SplitEdit { ProjectId = d.ProjectId, Percentage = d.Percentage, Amount = d.Amount,
                                             BudgetLineId = d.BudgetLineId, SubBudgetLineId = d.SubBudgetLineId }).ToListAsync();
            return (rows, lines, projects, null);
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (IsMissingTable(ex)) { return (new(), lines, projects, RunDefaults); }
    }

    /// <summary>Saves the default split of one employee: one part per project, the company budget takes the rest.</summary>
    public async Task<Result> SaveDefaultsAsync(int employeeId, List<SplitEdit> rows, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrEmployees) is { } denied) return denied;
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        if (!scope.EditsEmployees) return Result.Fail("Your role may only view employees.");
        if (!scope.SeesSalaries) return Result.Fail("This needs the tick \"See salaries\" on the Roles page.");
        if (await PersonAsync(db, scope, employeeId) is not { } x || !scope.MayManage(x.User.LocationId)) return Result.Fail(HrRules.Refused);
        var company = await CompanyBudgets.GetAsync(db);

        var seen = new HashSet<int>();
        foreach (var s in rows)
        {
            if (s.ProjectId <= 0) return Result.Fail("Choose the project of each part.");
            if (company is not null && s.ProjectId == company.ProjectId) continue;
            if (!seen.Add(s.ProjectId)) return Result.Fail("A project is in the defaults twice.");
            var percent = Math.Round(s.Percentage, 2);
            if (percent is < 0 or > 100) return Result.Fail("Each percent must be between 0 and 100.");
            if (s.Amount is decimal a && a < 0) return Result.Fail("An amount cannot be negative.");
            if (percent == 0 && (s.Amount ?? 0) == 0) return Result.Fail("Enter a percent or an amount for each project, or remove the project.");
            if (s.BudgetLineId is int line)
            {
                if (!await db.BudgetLines.AnyAsync(b => b.BudgetLineId == line && b.ProjectId == s.ProjectId))
                    return Result.Fail("A budget line belongs to another project.");
                if (s.SubBudgetLineId is int sub && !await db.SubBudgetLines.AnyAsync(sb => sb.SubBudgetLineId == sub && sb.BudgetLineId == line))
                    return Result.Fail("A sub-budget line does not match its budget line.");
            }
        }
        if (seen.Count > 0 && rows.Where(r => company == null || r.ProjectId != company.ProjectId).Sum(r => Math.Round(r.Percentage, 2)) > 100)
            return Result.Fail("The defaults add up to more than 100%.");

        try
        {
            var old = await db.HrSalaryDefaults.Where(d => d.UserId == employeeId).ToListAsync();
            db.HrSalaryDefaults.RemoveRange(old);
            foreach (var s in rows.Where(r => r.ProjectId > 0 && (company == null || r.ProjectId != company.ProjectId)))
                db.HrSalaryDefaults.Add(new HrSalaryDefault
                {
                    UserId = employeeId, ProjectId = s.ProjectId, BudgetLineId = s.BudgetLineId, SubBudgetLineId = s.SubBudgetLineId,
                    Percentage = Math.Round(s.Percentage, 2), Amount = s.Amount is decimal a ? Math.Round(a, 2) : null,
                    UpdatedById = userId, UpdatedAt = DateTime.Now
                });
            var saved = await db.TrySaveAsync();
            if (saved.Ok) await tx.CommitAsync();
            return saved;
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (IsMissingTable(ex)) { return Result.Fail(RunDefaults); }
    }

}
