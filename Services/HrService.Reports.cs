using System.Globalization;
using System.Text;
using ErbWeb.Data;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// The HR reports and the counts of the menu. A report covers every employee of the user's offices: its own tick is enough,
// the Employees page is not needed. Salaries appear only with the tick "See salaries".

public sealed record LeaveSummaryRow(string Code, string Name, string Office, decimal Entitled, decimal Annual, decimal Sick, decimal Unpaid, decimal Other,
                                     decimal PendingAnnual)
{
    public decimal Left => Entitled - Annual - PendingAnnual;
}

public sealed record HeadcountRow(string Office, int Active, int Male, int Female, int NoLogin, decimal? SalaryBase);

public sealed partial class HrService
{
    private static async Task<List<Loaded>> ReportPeopleAsync(ErbDbContext db, HrScope scope, int? office)
    {
        await HrRules.ApplyDuePromotionsAsync(db);
        var rows = await (from p in db.HrEmployeeProfiles.AsNoTracking()
                          join u in db.Users.AsNoTracking() on p.UserId equals u.UserId
                          orderby u.FullName
                          select new { p, u }).ToListAsync();
        return rows.Where(x => scope.Location.Allows(x.u.LocationId) && (office is null || x.u.LocationId == office)).Select(x => new Loaded(x.p, x.u)).ToList();
    }

    public async Task<List<LeaveSummaryRow>> GetLeaveSummaryAsync(int year, int? office, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        if (!scope.Rights.CanView(AppPages.HrReports)) return new();
        var settings = await HrRules.SettingsAsync(db);
        var offices = await Offices.NamesAsync(db);
        var leave = (await db.HrVacations.AsNoTracking().Where(v => v.StartDate.Year == year && (v.Status == "Approved" || v.Status == "Pending")).ToListAsync())
            .ToLookup(v => v.UserId);
        return (await ReportPeopleAsync(db, scope, office)).Where(x => x.User.IsActive || leave[x.User.UserId].Any()).Select(x =>
        {
            var approved = leave[x.User.UserId].Where(v => v.Status == "Approved").ToList();
            decimal Used(string type) => approved.Where(v => v.LeaveType == type).Sum(v => v.Days);
            return new LeaveSummaryRow(x.Profile.EmployeeCode, x.User.FullName, x.User.LocationId is int l ? offices.GetValueOrDefault(l, "") : "",
                settings.AnnualLeaveDays, Used("Annual"), Used("Sick"), Used("Unpaid"),
                approved.Where(v => v.LeaveType is not ("Annual" or "Sick" or "Unpaid")).Sum(v => v.Days),
                leave[x.User.UserId].Where(v => v.Status == "Pending" && v.LeaveType == "Annual").Sum(v => v.Days));
        }).ToList();
    }

    /// <summary>Active employees by office, with the monthly salaries in the base currency for users who may see salaries.</summary>
    public async Task<List<HeadcountRow>> GetHeadcountAsync(int? office, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        if (!scope.Rights.CanView(AppPages.HrReports)) return new();
        var offices = await Offices.NamesAsync(db);
        return (await ReportPeopleAsync(db, scope, office)).Where(x => x.User.IsActive)
            .GroupBy(x => x.User.LocationId is int l ? offices.GetValueOrDefault(l, "") : "(no office)")
            .Select(g => new HeadcountRow(g.Key, g.Count(), g.Count(x => x.Profile.Gender == "Male"), g.Count(x => x.Profile.Gender == "Female"),
                g.Count(x => string.IsNullOrEmpty(x.User.PasswordHash)),
                scope.SeesSalaries ? g.Sum(x => Money.Line(x.Profile.MonthlySalary, x.Profile.SalaryExchangeRate)) : null))
            .OrderBy(r => r.Office).ToList();
    }

    public async Task<byte[]> LeaveCsvAsync(int year, int? office, int userId)
    {
        static string N(decimal v) => v.ToString("0.#", CultureInfo.InvariantCulture);
        var sb = new StringBuilder("Code,Employee,Office,Yearly leave,Annual taken,Annual waiting,Annual left,Sick,Unpaid,Other\r\n");
        foreach (var r in await GetLeaveSummaryAsync(year, office, userId))
            sb.AppendLine(string.Join(",", HrRules.Csv(r.Code), HrRules.Csv(r.Name), HrRules.Csv(r.Office), N(r.Entitled), N(r.Annual), N(r.PendingAnnual), N(r.Left),
                                      N(r.Sick), N(r.Unpaid), N(r.Other)));
        return HrRules.CsvBytes(sb.ToString());
    }

    public async Task<byte[]> HeadcountCsvAsync(int? office, int userId)
    {
        var rows = await GetHeadcountAsync(office, userId);
        var salaries = rows.Any(r => r.SalaryBase is not null);
        var sb = new StringBuilder("Office,Active employees,Male,Female,Cannot sign in" + (salaries ? ",Monthly salaries (base currency)" : "") + "\r\n");
        foreach (var r in rows)
            sb.AppendLine($"{HrRules.Csv(r.Office)},{r.Active},{r.Male},{r.Female},{r.NoLogin}"
                          + (salaries ? "," + r.SalaryBase?.ToString("0.00", CultureInfo.InvariantCulture) : ""));
        return HrRules.CsvBytes(sb.ToString());
    }

    /// <summary>Leave requests and timesheets waiting for the user, for the menu.</summary>
    public async Task<(int Leave, int Timesheets)> GetWaitingCountsAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        async Task<int> CountAsync(IQueryable<int> employees)
        {
            var people = await (from id in employees
                                join p in db.HrEmployeeProfiles.AsNoTracking() on id equals p.UserId
                                join u in db.Users.AsNoTracking() on id equals u.UserId
                                where p.SupervisorUserId == userId || scope.EditsEmployees
                                select new { p, u.LocationId }).ToListAsync();
            var count = 0;
            foreach (var g in people.GroupBy(x => x.p.UserId))
                if (await HrRules.DecideBlockedAsync(db, scope, g.First().p, g.First().LocationId) is null) count += g.Count();
            return count;
        }
        return (await CountAsync(db.HrVacations.Where(v => v.Status == "Pending").Select(v => v.UserId)),
                await CountAsync(db.TsTimesheets.Where(t => t.Status == "Submitted").Select(t => t.UserId)));
    }
}
