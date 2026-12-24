using System.Text.RegularExpressions;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Human resources (alter_37): employees and their files, promotions and settings.
// Leave is in HrService.Leave.cs and the reports in HrService.Reports.cs. Timesheets and salary charges have their own services.
// Name, email, role, office and active are in Users; the rest of the employee is in HrEmployeeProfiles.
// The rules about who sees what are in HrAccess.cs.

/// <summary>An employee in a list. Salary is null when the user may not see it.</summary>
public sealed record EmployeeRow(int UserId, string Code, string Name, string Email, string? JobTitle, string? Department, int? OfficeId, string Office,
                                 string? Supervisor, DateOnly? HireDate, DateOnly? EndDate, bool IsActive, bool CanSignIn, decimal? Salary, string Currency,
                                 decimal? SalaryBase);

public sealed record HrPerson(int UserId, string Name, string? Code);

/// <summary>The values of the employee form.</summary>
public sealed class EmployeeEdit
{
    /// <summary>0 = a new person; the id of a user without an HR profile adds the profile to that user.</summary>
    public int UserId { get; set; }
    public bool HasProfile { get; set; }
    public string Code { get; set; } = "";
    public string FullName { get; set; } = "";
    /// <summary>Blank = an employee without an email, who cannot sign in.</summary>
    public string Email { get; set; } = "";
    public int? LocationId { get; set; }
    public bool IsActive { get; set; } = true;
    public int? SupervisorUserId { get; set; }
    public string? JobTitle { get; set; }
    public string? Department { get; set; }
    public string? Phone { get; set; }
    public string? NationalId { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public string? Gender { get; set; }
    public DateOnly? HireDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public decimal MonthlySalary { get; set; }
    public string SalaryCurrency { get; set; } = "";
    public decimal SalaryExchangeRate { get; set; } = 1m;
    public byte[]? RowVersion { get; set; }
    /// <summary>Name, email, office and active are changed on the Users page: the person can sign in, and HR staff are not administrators.</summary>
    public bool AccountLocked { get; set; }
}

public sealed class EmployeeDetail
{
    public EmployeeRow Row { get; init; } = null!;
    public HrEmployeeProfile Profile { get; init; } = null!;
    public bool MaySeePrivate { get; init; }
    public bool MayManage { get; init; }
    public bool MaySeeSalary { get; init; }
    public List<HrEmployeeFile> Files { get; init; } = new();
    public List<LeaveRow> Leave { get; init; } = new();
    public List<PromotionRow> Promotions { get; init; } = new();
    public LeaveBalance Balance { get; init; } = new(0, 0, 0, 0);
}

public sealed record PromotionRow(HrPromotion Promotion, string Name, string Currency, string CreatedBy, bool ShowSalary);

public sealed partial class HrService(IDbContextFactory<ErbDbContext> factory, PageAccess pages, FileStore files)
{
    public static readonly string[] FileCategories = ["Contract", "ID", "Certificate", "CV", "Medical", "Other"];
    public const int MaxFiles = 30;

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,19}$")]
    private static partial Regex CodePattern();
    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex CurrencyPattern();
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    public async Task<HrScope> ScopeAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await HrRules.ScopeAsync(db, pages, userId);
    }

    // ============================================================ Employees

    private sealed record Loaded(HrEmployeeProfile Profile, User User);

    private static async Task<List<Loaded>> LoadAsync(ErbDbContext db, HrScope scope)
    {
        await HrRules.ApplyDuePromotionsAsync(db);
        var rows = await (from p in db.HrEmployeeProfiles.AsNoTracking()
                          join u in db.Users.AsNoTracking() on p.UserId equals u.UserId
                          select new { p, u }).ToListAsync();
        return rows.Where(x => scope.MaySee(x.p, x.u.LocationId)).Select(x => new Loaded(x.p, x.u)).OrderBy(x => x.User.FullName).ToList();
    }

    private static async Task<Loaded?> OneAsync(ErbDbContext db, HrScope scope, int employeeId)
    {
        var row = await (from p in db.HrEmployeeProfiles.AsNoTracking()
                         join u in db.Users.AsNoTracking() on p.UserId equals u.UserId
                         where p.UserId == employeeId
                         select new { p, u }).FirstOrDefaultAsync();
        return row is not null && scope.MaySee(row.p, row.u.LocationId) ? new Loaded(row.p, row.u) : null;
    }

    private static EmployeeRow RowOf(Loaded x, HrScope scope, Dictionary<int, string> offices, Dictionary<int, string> names)
    {
        var (p, u) = x;
        var salary = scope.MaySeeSalary(p.UserId, u.LocationId);
        return new EmployeeRow(p.UserId, p.EmployeeCode, u.FullName, HrRules.IsNoLogin(u.Email) ? "" : u.Email, p.JobTitle, p.Department, u.LocationId,
            u.LocationId is int l ? offices.GetValueOrDefault(l, "") : "", p.SupervisorUserId is int s ? names.GetValueOrDefault(s) : null,
            p.HireDate, p.EndDate, u.IsActive, !string.IsNullOrEmpty(u.PasswordHash), salary ? p.MonthlySalary : null, p.SalaryCurrency.Trim(),
            salary ? Money.Line(p.MonthlySalary, p.SalaryExchangeRate) : null);
    }

    public async Task<List<EmployeeRow>> GetEmployeesAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        var offices = await Offices.NamesAsync(db);
        var names = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        return (await LoadAsync(db, scope)).Select(x => RowOf(x, scope, offices, names)).ToList();
    }

    /// <summary>Active users that have no HR profile yet, for "Add".</summary>
    public async Task<List<HrPerson>> GetUsersWithoutProfileAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        if (!scope.EditsEmployees) return new();
        var users = await db.Users.AsNoTracking().Where(u => u.IsActive && !db.HrEmployeeProfiles.Any(p => p.UserId == u.UserId))
            .OrderBy(u => u.FullName).Select(u => new { u.UserId, u.FullName, u.LocationId }).ToListAsync();
        return users.Where(u => scope.Location.Allows(u.LocationId)).Select(u => new HrPerson(u.UserId, u.FullName, null)).ToList();
    }

    /// <summary>Who can be an HR supervisor: active users who can sign in.</summary>
    public async Task<List<HrPerson>> GetSupervisorsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.AsNoTracking().Where(u => u.IsActive && u.PasswordHash != null).OrderBy(u => u.FullName)
            .Select(u => new HrPerson(u.UserId, u.FullName, null)).ToListAsync();
    }

    /// <summary>The active employees the user may enter leave and timesheets for: themselves, and for HR staff those of their offices.</summary>
    public async Task<List<HrPerson>> GetManagedAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        return (await LoadAsync(db, scope)).Where(x => x.User.IsActive && (x.User.UserId == userId || scope.MayManage(x.User.LocationId)))
            .Select(x => new HrPerson(x.User.UserId, x.User.FullName, x.Profile.EmployeeCode)).ToList();
    }

    public async Task<EmployeeDetail?> GetEmployeeAsync(int employeeId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        await HrRules.ApplyDuePromotionsAsync(db);
        if (await OneAsync(db, scope, employeeId) is not { } x) return null;
        var offices = await Offices.NamesAsync(db);
        var names = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var office = x.User.LocationId;
        var seesPrivate = scope.MaySeePrivate(x.Profile, office);
        if (!seesPrivate)
        {
            x.Profile.NationalId = x.Profile.Phone = null;
            x.Profile.DateOfBirth = null;
        }
        var row = RowOf(x, scope, offices, names);
        if (!scope.MaySeeSalary(employeeId, office)) x.Profile.MonthlySalary = 0;
        return new EmployeeDetail
        {
            Row = row,
            Profile = x.Profile,
            MaySeePrivate = seesPrivate,
            MayManage = scope.MayManage(office),
            MaySeeSalary = scope.MaySeeSalary(employeeId, office),
            Files = seesPrivate ? await db.HrEmployeeFiles.AsNoTracking().Where(f => f.UserId == employeeId).OrderBy(f => f.Category).ThenBy(f => f.FileId).ToListAsync() : new(),
            Leave = await LeaveRowsAsync(db, scope, db.HrVacations.AsNoTracking().Where(v => v.UserId == employeeId)),
            Promotions = await PromotionRowsAsync(db, scope, db.HrPromotions.AsNoTracking().Where(p => p.UserId == employeeId)),
            Balance = await BalanceAsync(db, employeeId, DateTime.Today.Year)
        };
    }

    /// <summary>The form of an employee, of a user without a profile, or of a new person (0). Null when the user may not edit it.</summary>
    public async Task<EmployeeEdit?> GetEditAsync(int employeeId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        if (!scope.EditsEmployees) return null;
        await HrRules.ApplyDuePromotionsAsync(db);
        var currency = await BaseCurrencyAsync(db);
        if (employeeId == 0)
            return new EmployeeEdit { SalaryCurrency = currency, Code = await NextCodeAsync(db), LocationId = scope.Location.Unlimited ? null : scope.Location.LocationId };
        var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == employeeId);
        if (u is null || !scope.MayManage(u.LocationId)) return null;
        var edit = new EmployeeEdit
        {
            UserId = u.UserId, FullName = u.FullName, Email = HrRules.IsNoLogin(u.Email) ? "" : u.Email, LocationId = u.LocationId, IsActive = u.IsActive,
            SalaryCurrency = currency, AccountLocked = AccountLocked(u, scope)
        };
        var p = await db.HrEmployeeProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == employeeId);
        if (p is null)
        {
            edit.Code = await NextCodeAsync(db);
            return edit;
        }
        edit.HasProfile = true;
        (edit.Code, edit.SupervisorUserId, edit.JobTitle, edit.Department) = (p.EmployeeCode, p.SupervisorUserId, p.JobTitle, p.Department);
        (edit.Phone, edit.NationalId, edit.DateOfBirth, edit.Gender) = (p.Phone, p.NationalId, p.DateOfBirth, p.Gender);
        (edit.HireDate, edit.EndDate, edit.RowVersion) = (p.HireDate, p.EndDate, p.RowVersion);
        (edit.SalaryCurrency, edit.SalaryExchangeRate) = (p.SalaryCurrency.Trim(), p.SalaryExchangeRate);
        if (scope.MaySeeSalary(employeeId, u.LocationId)) edit.MonthlySalary = p.MonthlySalary;
        return edit;
    }

    /// <summary>
    /// The name, email, office and active state of a person who can sign in decide what they reach in the whole system, so only an
    /// administrator changes them (Users page). HR staff keep those of employees who cannot sign in.
    /// </summary>
    private static bool AccountLocked(User u, HrScope scope) => !scope.Location.IsAdmin && !string.IsNullOrEmpty(u.PasswordHash);

    private static async Task<string> BaseCurrencyAsync(ErbDbContext db) =>
        (await db.AccountingSettings.AsNoTracking().Select(s => s.BaseCurrency).FirstOrDefaultAsync())?.Trim() ?? "USD";

    private static async Task<string> NextCodeAsync(ErbDbContext db)
    {
        var codes = await db.HrEmployeeProfiles.AsNoTracking().Select(p => p.EmployeeCode).ToListAsync();
        var last = codes.Where(c => c.StartsWith('E')).Select(c => int.TryParse(c.AsSpan(1), out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return $"E{last + 1:000}";
    }

    /// <summary>
    /// An HR record for the signed-in user when there is none, so that people can fill their timesheet and ask for leave before HR has
    /// entered them. It has only a code: HR adds the salary, supervisor and dates on the Employees page. Until then HR staff approve.
    /// </summary>
    public async Task<Result> EnsureOwnRecordAsync(int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrTimesheets) is { } denied && await pages.EditBlockedAsync(userId, AppPages.HrLeave) is not null) return denied;
        await using var db = await factory.CreateDbContextAsync();
        if (await db.HrEmployeeProfiles.AnyAsync(p => p.UserId == userId)) return Result.Success();
        if (!await db.Users.AnyAsync(u => u.UserId == userId && u.IsActive)) return Result.Fail(HrRules.Refused);
        return (await AddRecordsAsync(db, [userId], userId)).Result;
    }

    /// <summary>The users "Add all users" adds: those without an HR record, without the system's administrators.</summary>
    public async Task<List<HrPerson>> GetUsersToAddAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var admins = await db.Users.AsNoTracking().Where(u => u.Role.RoleName == AppPages.AdminRole).Select(u => u.UserId).ToListAsync();
        return (await GetUsersWithoutProfileAsync(userId)).Where(u => !admins.Contains(u.UserId)).ToList();
    }

    /// <summary>Gives every such user an HR record with only a code. Returns how many were added.</summary>
    public async Task<(Result Result, int Added)> AddAllUsersAsync(int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrEmployees) is { } denied) return (denied, 0);
        var ids = (await GetUsersToAddAsync(userId)).Select(u => u.UserId).ToList();
        await using var db = await factory.CreateDbContextAsync();
        return await AddRecordsAsync(db, ids, userId);
    }

    private static async Task<(Result Result, int Added)> AddRecordsAsync(ErbDbContext db, IReadOnlyCollection<int> userIds, int byId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        // one at a time, so two people starting together do not get the same code
        await db.Database.ExecuteSqlAsync($"EXEC sp_getapplock @Resource = N'ErbHrRecord', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000");
        var have = await db.HrEmployeeProfiles.Where(p => userIds.Contains(p.UserId)).Select(p => p.UserId).ToListAsync();
        var currency = await BaseCurrencyAsync(db);
        var next = int.Parse((await NextCodeAsync(db)).AsSpan(1));
        var added = 0;
        foreach (var id in userIds.Except(have))
        {
            db.HrEmployeeProfiles.Add(new HrEmployeeProfile
            {
                UserId = id, EmployeeCode = $"E{next + added:000}", SalaryCurrency = currency, SalaryExchangeRate = 1m, UpdatedById = byId, UpdatedAt = DateTime.Now
            });
            added++;
        }
        var saved = await db.TrySaveAsync();
        if (saved.Ok) await tx.CommitAsync();
        return (saved, saved.Ok ? added : 0);
    }

    public async Task<(Result Result, int UserId)> SaveEmployeeAsync(EmployeeEdit input, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrEmployees) is { } denied) return (denied, 0);
        static (Result, int) Fail(string message) => (Result.Fail(message), 0);

        var code = (input.Code ?? "").Trim().ToUpperInvariant();
        var name = (input.FullName ?? "").Trim();
        var email = (input.Email ?? "").Trim().ToLowerInvariant();
        if (!CodePattern().IsMatch(code)) return Fail("Enter an employee code: letters, numbers, dots and dashes, at most 20 characters.");
        if (name.Length is 0 or > 150) return Fail("Enter the full name (at most 150 characters).");
        if (email.Length > 0 && (!EmailPattern().IsMatch(email) || email.Length > 150)) return Fail("Enter a valid email address, or leave it empty.");
        if (HrRules.IsNoLogin(email)) return Fail("Leave the email empty for an employee who has none.");
        if (input.Gender is not (null or "" or "Male" or "Female")) return Fail("Choose the gender from the list.");
        if (input.DateOfBirth is DateOnly born && born >= Today) return Fail("The date of birth must be in the past.");
        if (input.HireDate is DateOnly h && input.EndDate is DateOnly e && e < h) return Fail("The last working day cannot be before the hire date.");
        if (input.JobTitle?.Trim().Length > 150 || input.Department?.Trim().Length > 150) return Fail("The job title and department can have at most 150 characters.");
        if (input.Phone?.Trim().Length > 50 || input.NationalId?.Trim().Length > 50) return Fail("The phone and national ID can have at most 50 characters.");

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);

        // ---- the user
        User user;
        if (input.UserId == 0)
        {
            var staff = await db.Roles.Where(r => r.RoleName == "Staff").Select(r => (int?)r.RoleId).FirstOrDefaultAsync();
            if (staff is not int roleId) return Fail("The role \"Staff\" is missing. Ask an administrator to add it.");
            user = new User { RoleId = roleId, IsActive = true };   // no password: an administrator sets one on the Users page when the person needs to sign in
            db.Users.Add(user);
        }
        else
        {
            var found = await db.Users.FirstOrDefaultAsync(u => u.UserId == input.UserId);
            if (found is null) return Fail("This employee no longer exists.");
            if (!scope.MayManage(found.LocationId)) return Fail(HrRules.Refused);
            user = found;
        }
        if (input.UserId == 0 || !AccountLocked(user, scope))
        {
            var canSignIn = !string.IsNullOrEmpty(user.PasswordHash);
            if (!scope.Location.Allows(input.LocationId)) return Fail(scope.Location.LocationId is null ? LocationRules.NoLocation : "Choose your own office.");
            if (input.LocationId is int l && !await db.Locations.AnyAsync(x => x.LocationId == l)) return Fail("The office no longer exists.");
            if (email.Length == 0 && canSignIn) return Fail("This person can sign in, so the email cannot be empty.");
            var address = email.Length > 0 ? email : HrRules.PlaceholderEmail(code);
            if (await db.Users.AnyAsync(u => u.Email == address && u.UserId != input.UserId)) return Fail("Another user already has this email.");
            if (!input.IsActive && user.IsActive && canSignIn) return Fail("Make a person who can sign in inactive on the Users page.");
            (user.FullName, user.Email, user.LocationId, user.IsActive) = (name, address, input.LocationId, input.IsActive);
        }
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);

        // ---- the HR profile
        if (input.SupervisorUserId is int supervisor)
        {
            if (supervisor == user.UserId) return Fail("An employee cannot be their own supervisor.");
            if (!await db.Users.AnyAsync(u => u.UserId == supervisor)) return Fail("The supervisor no longer exists.");
        }
        if (await db.HrEmployeeProfiles.AnyAsync(p => p.EmployeeCode == code && p.UserId != user.UserId)) return Fail($"The code {code} belongs to another employee.");
        var profile = await db.HrEmployeeProfiles.FirstOrDefaultAsync(p => p.UserId == user.UserId);
        var isNew = profile is null;
        var baseCurrency = await BaseCurrencyAsync(db);
        if (profile is null)
            db.HrEmployeeProfiles.Add(profile = new HrEmployeeProfile { UserId = user.UserId, SalaryCurrency = baseCurrency, SalaryExchangeRate = 1m });
        else
        {
            if (input.RowVersion is null) return Fail("This user already has an HR profile. Reload the page.");
            db.Entry(profile).Property(p => p.RowVersion).OriginalValue = input.RowVersion;
        }

        // ---- the salary: only with the tick, and never one's own
        if (scope.EditsSalaries && user.UserId != userId)
        {
            var currency = (input.SalaryCurrency ?? "").Trim().ToUpperInvariant();
            var rate = Math.Round(input.SalaryExchangeRate, 6);
            var salary = Math.Round(input.MonthlySalary, 2);
            if (salary < 0) return Fail("The salary cannot be negative.");
            if (!CurrencyPattern().IsMatch(currency)) return Fail("The salary currency must be a 3-letter code such as USD.");
            if (rate <= 0) return Fail("The exchange rate must be greater than zero.");
            if (currency == baseCurrency && rate != 1m) return Fail($"The rate of the base currency ({baseCurrency}) must be 1.");
            if (!isNew && currency != profile.SalaryCurrency.Trim() && await db.HrPromotions.AnyAsync(p => p.UserId == user.UserId && p.AppliedAt == null))
                return Fail("A promotion is waiting for its date in the old currency. Delete it first.");
            (profile.MonthlySalary, profile.SalaryCurrency, profile.SalaryExchangeRate) = (salary, currency, rate);
        }

        (profile.EmployeeCode, profile.SupervisorUserId, profile.JobTitle, profile.Department) = (code, input.SupervisorUserId, Clean(input.JobTitle), Clean(input.Department));
        (profile.Phone, profile.NationalId, profile.DateOfBirth, profile.Gender) = (Clean(input.Phone), Clean(input.NationalId), input.DateOfBirth, Clean(input.Gender));
        (profile.HireDate, profile.EndDate, profile.UpdatedById, profile.UpdatedAt) = (input.HireDate, input.EndDate, userId, DateTime.Now);
        saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);
        await tx.CommitAsync();
        return (Result.Success(), user.UserId);
    }

    // ============================================================ Employee files

    public async Task<Result> AddFileAsync(int employeeId, string category, IBrowserFile file, int userId)
    {
        if (!FileCategories.Contains(category)) return Result.Fail("Choose the kind of file.");
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        if (await OneAsync(db, scope, employeeId) is not { } x || !scope.MayManage(x.User.LocationId)) return Result.Fail(HrRules.Refused);
        if (await db.HrEmployeeFiles.CountAsync(f => f.UserId == employeeId) >= MaxFiles) return Result.Fail($"An employee can have at most {MaxFiles} files.");
        var (result, path) = await files.SaveAsync($"hr/{employeeId}", file);
        if (!result.Ok) return result;
        var name = Path.GetFileName(file.Name);
        db.HrEmployeeFiles.Add(new HrEmployeeFile
        {
            UserId = employeeId, Category = category, FileName = name.Length > 260 ? name[^260..] : name, FilePath = path!, ContentType = files.ContentType(path!),
            SizeBytes = file.Size, UploadedById = userId, UploadedAt = DateTime.Now
        });
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) await files.DeleteAsync(path!);
        return saved;
    }

    public async Task<Result> DeleteFileAsync(int fileId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        var file = await db.HrEmployeeFiles.FirstOrDefaultAsync(f => f.FileId == fileId);
        if (file is null) return Result.Success();
        if (await OneAsync(db, scope, file.UserId) is not { } x || !scope.MayManage(x.User.LocationId)) return Result.Fail(HrRules.Refused);
        db.HrEmployeeFiles.Remove(file);
        var saved = await db.TrySaveAsync();
        if (saved.Ok) await files.DeleteAsync(file.FilePath);
        return saved;
    }

    /// <summary>The path of a file the user may open, or null. Used by /hr-files/{id}.</summary>
    public async Task<string?> FilePathAsync(int fileId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var file = await db.HrEmployeeFiles.AsNoTracking().FirstOrDefaultAsync(f => f.FileId == fileId);
        if (file is null) return null;
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        return await OneAsync(db, scope, file.UserId) is { } x && scope.MaySeePrivate(x.Profile, x.User.LocationId) ? file.FilePath : null;
    }

    // ============================================================ Promotions

    private static async Task<List<PromotionRow>> PromotionRowsAsync(ErbDbContext db, HrScope scope, IQueryable<HrPromotion> query)
    {
        var rows = await (from m in query
                          join p in db.HrEmployeeProfiles.AsNoTracking() on m.UserId equals p.UserId
                          join u in db.Users.AsNoTracking() on m.UserId equals u.UserId
                          join c in db.Users.AsNoTracking() on m.CreatedById equals c.UserId
                          orderby m.EffectiveDate descending, m.PromotionId descending
                          select new { m, p, u.FullName, u.LocationId, By = c.FullName }).ToListAsync();
        var result = new List<PromotionRow>();
        foreach (var r in rows.Where(r => scope.MaySee(r.p, r.LocationId)))
        {
            var show = scope.MaySeeSalary(r.p.UserId, r.LocationId);
            if (!show) r.m.OldSalary = r.m.NewSalary = 0;
            result.Add(new PromotionRow(r.m, r.FullName, r.p.SalaryCurrency.Trim(), r.By, show));
        }
        return result;
    }

    public async Task<List<PromotionRow>> GetPromotionsAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        await HrRules.ApplyDuePromotionsAsync(db);
        return await PromotionRowsAsync(db, scope, db.HrPromotions.AsNoTracking());
    }

    public async Task<Result> AddPromotionAsync(int employeeId, DateOnly date, string? newTitle, decimal newSalary, string? reason, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrPromotions) is { } denied) return denied;
        if (await pages.EditBlockedAsync(userId, AppPages.HrSalaries) is { } noSalary) return noSalary;
        if (employeeId == userId) return Result.Fail("Someone else has to record your own promotion.");
        if (date == default) return Result.Fail("Enter the date the promotion starts.");
        newSalary = Math.Round(newSalary, 2);
        if (newSalary <= 0) return Result.Fail("Enter the new monthly salary (the same as now when only the title changes).");
        if (newTitle?.Trim().Length > 150 || reason?.Trim().Length > 500) return Result.Fail("The title or the reason is too long.");
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        await HrRules.ApplyDuePromotionsAsync(db);
        if (await OneAsync(db, scope, employeeId) is not { } x || !scope.Location.Allows(x.User.LocationId)) return Result.Fail(HrRules.Refused);
        if (await db.HrPromotions.AnyAsync(p => p.UserId == employeeId && p.EffectiveDate >= date))
            return Result.Fail("There is already a promotion on or after this date. Choose a later date, or delete the one that is waiting.");
        if (newSalary == x.Profile.MonthlySalary && (Clean(newTitle) is null || Clean(newTitle) == x.Profile.JobTitle))
            return Result.Fail("Nothing changes: enter a new title or a new salary.");
        db.HrPromotions.Add(new HrPromotion
        {
            UserId = employeeId, EffectiveDate = date, OldJobTitle = x.Profile.JobTitle, NewJobTitle = Clean(newTitle), OldSalary = x.Profile.MonthlySalary,
            NewSalary = newSalary, Reason = Clean(reason), CreatedById = userId, CreatedAt = DateTime.Now
        });
        var saved = await db.TrySaveAsync();
        if (saved.Ok) await HrRules.ApplyDuePromotionsAsync(db);
        return saved;
    }

    public async Task<Result> DeletePromotionAsync(int promotionId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrPromotions) is { } denied) return denied;
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        var promotion = await db.HrPromotions.FirstOrDefaultAsync(p => p.PromotionId == promotionId);
        if (promotion is null) return Result.Success();
        if (promotion.UserId == userId || await OneAsync(db, scope, promotion.UserId) is not { } x || !scope.Location.Allows(x.User.LocationId))
            return Result.Fail(HrRules.Refused);
        if (promotion.AppliedAt is not null) return Result.Fail("This promotion has started and stays in the history. Record a new one to change it.");
        db.HrPromotions.Remove(promotion);
        return await db.TrySaveAsync();
    }

    // ============================================================ Settings

    public async Task<HrSetting> GetSettingsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await HrRules.SettingsAsync(db);
    }

    public async Task<Result> SaveSettingsAsync(HrSetting input, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrSettings) is { } denied) return denied;
        if (input.AnnualLeaveDays is < 0 or > 366) return Result.Fail("The yearly leave must be between 0 and 366 days.");
        if (input.StandardMonthlyHours is <= 0 or > 744) return Result.Fail("The monthly hours must be between 1 and 744.");
        if (input.WeeklyTolerancePercent is < 0 or > 100) return Result.Fail("The weekly tolerance must be between 0 and 100 percent.");
        var weekend = HrRules.Weekend(input);
        if (weekend.Count > 6) return Result.Fail("At least one day must be a working day.");
        await using var db = await factory.CreateDbContextAsync();
        if (await LocationRules.SetupBlockedAsync(db, userId) is { } blocked) return blocked;
        var row = await db.HrSettings.FirstOrDefaultAsync();
        if (row is null) return Result.Fail("Run ngo_procurement_alter_37_hr_module.sql on the database first.");
        db.Entry(row).Property(s => s.RowVersion).OriginalValue = input.RowVersion;
        (row.AnnualLeaveDays, row.StandardMonthlyHours, row.WeeklyTolerancePercent) = (input.AnnualLeaveDays, input.StandardMonthlyHours, input.WeeklyTolerancePercent);
        row.WeekendDays = string.Join(",", weekend.OrderBy(d => d));
        (row.UpdatedById, row.UpdatedAt) = (userId, DateTime.Now);
        return await db.TrySaveAsync();
    }
}
