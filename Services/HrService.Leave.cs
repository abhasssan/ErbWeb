using System.Data;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Leave requests. The employee asks (or HR staff for them), the HR supervisor decides. Days are working days without the weekend
// of the HR settings. Requests that wait count in the balance, so it cannot be used twice.

public sealed record LeaveBalance(int Year, decimal Entitled, decimal Approved, decimal Pending)
{
    public decimal Left => Entitled - Approved - Pending;
}

public sealed record LeaveRow(HrVacation Leave, string Name, string Office, string? DecidedBy, bool MayDecide, bool MayCancel);

public sealed partial class HrService
{
    public static readonly string[] LeaveTypes = ["Annual", "Sick", "Unpaid", "Emergency", "Maternity", "Other"];

    private static async Task<LeaveBalance> BalanceAsync(ErbDbContext db, int employeeId, int year)
    {
        var settings = await HrRules.SettingsAsync(db);
        var used = await db.HrVacations.AsNoTracking()
            .Where(v => v.UserId == employeeId && v.LeaveType == "Annual" && v.StartDate.Year == year && (v.Status == "Approved" || v.Status == "Pending"))
            .Select(v => new { v.Status, v.Days }).ToListAsync();
        return new LeaveBalance(year, settings.AnnualLeaveDays, used.Where(v => v.Status == "Approved").Sum(v => v.Days),
                                used.Where(v => v.Status == "Pending").Sum(v => v.Days));
    }

    public async Task<LeaveBalance?> GetBalanceAsync(int employeeId, int year, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        return await OneAsync(db, scope, employeeId) is null ? null : await BalanceAsync(db, employeeId, year);
    }

    private static async Task<List<LeaveRow>> LeaveRowsAsync(ErbDbContext db, HrScope scope, IQueryable<HrVacation> query)
    {
        var rows = await (from v in query
                          join p in db.HrEmployeeProfiles.AsNoTracking() on v.UserId equals p.UserId
                          join u in db.Users.AsNoTracking() on v.UserId equals u.UserId
                          orderby v.StartDate descending, v.VacationId descending
                          select new { v, p, u.FullName, u.LocationId }).ToListAsync();
        rows = rows.Where(r => scope.MaySee(r.p, r.LocationId)).ToList();
        var offices = await Offices.NamesAsync(db);
        var deciders = rows.Where(r => r.v.DecidedById != null).Select(r => r.v.DecidedById!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => deciders.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var may = new Dictionary<int, bool>();
        foreach (var r in rows.DistinctBy(r => r.p.UserId)) may[r.p.UserId] = await HrRules.DecideBlockedAsync(db, scope, r.p, r.LocationId) is null;
        return rows.Select(r => new LeaveRow(r.v, r.FullName, r.LocationId is int l ? offices.GetValueOrDefault(l, "") : "",
            r.v.DecidedById is int d ? names.GetValueOrDefault(d) : null, r.v.Status == "Pending" && may[r.p.UserId],
            CancelBlocked(r.v, scope, r.LocationId, may[r.p.UserId]) is null)).ToList();
    }

    /// <summary>The leave requests the user sees in a year: their own, their people's, and for HR staff everybody's.</summary>
    public async Task<List<LeaveRow>> GetLeaveAsync(int year, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        return await LeaveRowsAsync(db, scope, db.HrVacations.AsNoTracking().Where(v => v.StartDate.Year == year));
    }

    /// <summary>All requests waiting for this user, whatever their year.</summary>
    public async Task<List<LeaveRow>> GetLeaveWaitingAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        return (await LeaveRowsAsync(db, scope, db.HrVacations.AsNoTracking().Where(v => v.Status == "Pending"))).Where(r => r.MayDecide).ToList();
    }

    /// <summary>Working days of a period without the weekend, for the form.</summary>
    public async Task<int> CountDaysAsync(DateOnly from, DateOnly to)
    {
        if (to < from || to.DayNumber - from.DayNumber > 366) return 0;
        await using var db = await factory.CreateDbContextAsync();
        return HrRules.WorkingDays(from, to, HrRules.Weekend(await HrRules.SettingsAsync(db)));
    }

    public async Task<Result> RequestLeaveAsync(int employeeId, string type, DateOnly from, DateOnly to, string? reason, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrLeave) is { } denied) return denied;
        if (!LeaveTypes.Contains(type)) return Result.Fail("Choose the kind of leave.");
        if (from == default || to == default || to < from) return Result.Fail("Enter the first and last day of the leave.");
        if (from.Year != to.Year) return Result.Fail("A request stays in one calendar year. Make one request until 31 December and another from 1 January.");
        if (reason?.Trim().Length > 500) return Result.Fail("The reason can have at most 500 characters.");

        await using var db = await factory.CreateDbContextAsync();
        // one request at a time for a person, so two sent together cannot both use the last days
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await db.Database.ExecuteSqlAsync($"EXEC sp_getapplock @Resource = {"ErbLeave" + employeeId}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000");
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        if (await OneAsync(db, scope, employeeId) is not { } x)
            return Result.Fail(employeeId == userId ? "You have no HR profile yet. Ask HR to add you to the employees." : HrRules.Refused);
        if (employeeId != userId && !scope.MayManage(x.User.LocationId)) return Result.Fail("Only HR staff can enter leave for someone else.");
        if (!x.User.IsActive) return Result.Fail("This employee is inactive.");
        if (x.Profile.HireDate is DateOnly hired && from < hired) return Result.Fail("The leave starts before the hire date.");
        if (x.Profile.EndDate is DateOnly last && to > last) return Result.Fail("The leave ends after the last working day.");

        var days = HrRules.WorkingDays(from, to, HrRules.Weekend(await HrRules.SettingsAsync(db)));
        if (days == 0) return Result.Fail("There is no working day in this period.");
        if (await db.HrVacations.AnyAsync(v => v.UserId == employeeId && (v.Status == "Pending" || v.Status == "Approved") && v.StartDate <= to && v.EndDate >= from))
            return Result.Fail("There is already a leave request on some of these days.");
        if (type == "Annual")
        {
            var balance = await BalanceAsync(db, employeeId, from.Year);
            if (days > balance.Left)
                return Result.Fail($"Only {balance.Left:0.#} day(s) of annual leave are left in {from.Year} (requests waiting for approval count too), but this is {days}.");
        }

        db.HrVacations.Add(new HrVacation
        {
            UserId = employeeId, LeaveType = type, StartDate = from, EndDate = to, Days = days, Reason = Clean(reason), Status = "Pending",
            CreatedById = userId, CreatedAt = DateTime.Now
        });
        var saved = await db.TrySaveAsync();
        if (saved.Ok) await tx.CommitAsync();
        return saved;
    }

    public async Task<Result> DecideLeaveAsync(int vacationId, bool approve, string? comment, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrLeave) is { } denied) return denied;
        if (!approve && string.IsNullOrWhiteSpace(comment)) return Result.Fail("Write why the request is rejected.");
        if (comment?.Trim().Length > 500) return Result.Fail("The comment can have at most 500 characters.");
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        var leave = await db.HrVacations.FirstOrDefaultAsync(v => v.VacationId == vacationId);
        if (leave is null || await OneAsync(db, scope, leave.UserId) is not { } x) return Result.Fail("This request no longer exists.");
        if (await HrRules.DecideBlockedAsync(db, scope, x.Profile, x.User.LocationId) is { } blocked) return Result.Fail(blocked);
        if (leave.Status != "Pending") return Result.Fail("This request is no longer waiting.");
        (leave.Status, leave.DecidedById, leave.DecidedAt, leave.DecisionComment) = (approve ? "Approved" : "Rejected", userId, DateTime.Now, Clean(comment));
        return await db.TrySaveAsync();
    }

    private static string? CancelBlocked(HrVacation leave, HrScope scope, int? office, bool mayDecide)
    {
        if (leave.Status is not ("Pending" or "Approved")) return "This request is already closed.";
        if (mayDecide || (scope.MayManage(office) && leave.UserId != scope.UserId)) return null;
        if (leave.UserId != scope.UserId) return HrRules.Refused;
        return leave.Status == "Pending" || leave.StartDate > Today ? null : "This leave has started. Your supervisor can cancel it.";
    }

    public async Task<Result> CancelLeaveAsync(int vacationId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrLeave) is { } denied) return denied;
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        var leave = await db.HrVacations.FirstOrDefaultAsync(v => v.VacationId == vacationId);
        if (leave is null || await OneAsync(db, scope, leave.UserId) is not { } x) return Result.Fail("This request no longer exists.");
        var mayDecide = await HrRules.DecideBlockedAsync(db, scope, x.Profile, x.User.LocationId) is null;
        if (CancelBlocked(leave, scope, x.User.LocationId, mayDecide) is { } blocked) return Result.Fail(blocked);
        leave.Status = "Cancelled";
        return await db.TrySaveAsync();
    }
}
