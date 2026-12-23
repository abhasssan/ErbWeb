using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>
/// What one user may do in the HR module, read from the database for every action.
///   Everybody sees their own record, leave and timesheets, and those of the people they supervise.
///   A role with "Employees" sees the other employees too (only its own office's while the location rule limits the user).
///   Salaries are shown only with the tick "See salaries"; people always see their own.
/// </summary>
public sealed record HrScope(int UserId, LocationScope Location, PageRights Rights)
{
    public bool SeesEmployees => Rights.CanView(AppPages.HrEmployees);
    public bool EditsEmployees => Rights.CanEdit(AppPages.HrEmployees);
    public bool SeesSalaries => Rights.CanView(AppPages.HrSalaries);
    public bool EditsSalaries => Rights.CanEdit(AppPages.HrSalaries);

    public bool MaySee(HrEmployeeProfile p, int? office) => p.UserId == UserId || p.SupervisorUserId == UserId || (SeesEmployees && Location.Allows(office));

    /// <summary>The private details (national ID, phone, files): the person and the HR staff, not the supervisor.</summary>
    public bool MaySeePrivate(HrEmployeeProfile p, int? office) => p.UserId == UserId || (SeesEmployees && Location.Allows(office));

    /// <summary>HR staff who may change this employee's record, or enter leave and timesheets for them.</summary>
    public bool MayManage(int? office) => EditsEmployees && Location.Allows(office);

    public bool MaySeeSalary(int employeeId, int? office) => employeeId == UserId || (SeesSalaries && Location.Allows(office));
}

public static class HrRules
{
    public const string Refused = "You do not have access to this employee.";
    public const string NoLoginDomain = "@no-login.invalid";

    /// <summary>The address of an employee without an email: it can never receive mail and the account has no password.</summary>
    public static string PlaceholderEmail(string employeeCode) => $"emp-{employeeCode.Trim().ToLowerInvariant()}{NoLoginDomain}";
    public static bool IsNoLogin(string? email) => email?.Trim().EndsWith(NoLoginDomain, StringComparison.OrdinalIgnoreCase) ?? false;

    public static async Task<HrScope> ScopeAsync(ErbDbContext db, PageAccess pages, int userId)
    {
        var location = await LocationRules.ScopeAsync(db, userId);
        return new HrScope(userId, location, await pages.ForRoleAsync(location.RoleName));
    }

    /// <summary>
    /// Null when the user decides on the employee's leave and timesheets: the HR supervisor, or HR staff when there is no active
    /// supervisor. Nobody decides on their own.
    /// </summary>
    public static async Task<string?> DecideBlockedAsync(ErbDbContext db, HrScope scope, HrEmployeeProfile employee, int? office)
    {
        if (employee.UserId == scope.UserId) return "You cannot decide on your own request. Your supervisor does.";
        if (scope.Location.RoleName.Length == 0) return Refused;   // unknown or inactive user
        if (employee.SupervisorUserId == scope.UserId) return null;
        var hasSupervisor = employee.SupervisorUserId is int s && await db.Users.AnyAsync(u => u.UserId == s && u.IsActive && u.PasswordHash != null);
        if (!hasSupervisor && scope.MayManage(office)) return null;
        return hasSupervisor ? "Only the employee's supervisor can decide on this." : "This employee has no supervisor. A person with Edit on Employees decides.";
    }

    /// <summary>
    /// The monthly salary on a date. Promotions dated later than the date are left out, also when they were already applied to the
    /// profile; one that is due but not applied yet counts.
    /// </summary>
    public static decimal SalaryOn(HrEmployeeProfile profile, IEnumerable<HrPromotion> promotions, DateOnly date)
    {
        var mine = promotions.Where(p => p.UserId == profile.UserId).OrderBy(p => p.EffectiveDate).ToList();
        var due = mine.LastOrDefault(p => p.AppliedAt is null && p.EffectiveDate <= date);
        if (due is not null) return due.NewSalary;
        var later = mine.FirstOrDefault(p => p.AppliedAt is not null && p.EffectiveDate > date);
        return later?.OldSalary ?? profile.MonthlySalary;
    }

    /// <summary>Puts the promotions whose date has come into the profiles. Runs before the HR pages read them.</summary>
    public static async Task ApplyDuePromotionsAsync(ErbDbContext db)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var due = await db.HrPromotions.Where(p => p.AppliedAt == null && p.EffectiveDate <= today).OrderBy(p => p.EffectiveDate).ToListAsync();
        if (due.Count == 0) return;
        var ids = due.Select(p => p.UserId).Distinct().ToList();
        var profiles = await db.HrEmployeeProfiles.Where(p => ids.Contains(p.UserId)).ToDictionaryAsync(p => p.UserId);
        foreach (var p in due)
        {
            var profile = profiles[p.UserId];
            p.OldSalary = profile.MonthlySalary;
            p.OldJobTitle = profile.JobTitle;
            profile.MonthlySalary = p.NewSalary;
            profile.JobTitle = p.NewJobTitle ?? profile.JobTitle;
            profile.UpdatedAt = p.AppliedAt = DateTime.Now;
        }
        await db.TrySaveAsync();   // two people opening a page together: the second save is refused and the first one counts
        db.ChangeTracker.Clear();
    }

    // ------------------------------------------------------------ working days

    public static HashSet<DayOfWeek> Weekend(HrSetting settings) =>
        settings.WeekendDays.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(d => Enum.TryParse<DayOfWeek>(d, true, out var day) ? day : (DayOfWeek?)null).Where(d => d is not null).Select(d => d!.Value).ToHashSet();

    public static int WorkingDays(DateOnly from, DateOnly to, HashSet<DayOfWeek> weekend)
    {
        var days = 0;
        for (var d = from; d <= to; d = d.AddDays(1)) if (!weekend.Contains(d.DayOfWeek)) days++;
        return days;
    }

    public static async Task<HrSetting> SettingsAsync(ErbDbContext db) => await db.HrSettings.AsNoTracking().FirstOrDefaultAsync() ?? new HrSetting();

    /// <summary>A cell of a CSV file; a leading = + - @ is neutralised so Excel does not run it as a formula.</summary>
    public static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if ("=+-@\t\r".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static byte[] CsvBytes(string text) =>
        System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(text)).ToArray();   // the mark makes Excel read Arabic correctly
}