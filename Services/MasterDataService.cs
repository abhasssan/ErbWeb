using System.Text.RegularExpressions;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>The outcome of saving the budget sheet: the message, and the problem of each wrong row.</summary>
public sealed record BudgetSheetResult(Result Result, Dictionary<int, string> RowErrors);

/// <summary>
/// Reads and writes the master data tables. Every save loads the current row, checks the
/// RowVersion the user saw, and copies only the fields the page is allowed to change.
/// Committed and spent amounts on budget lines are never written from here.
/// </summary>
public sealed partial class MasterDataService(IDbContextFactory<ErbDbContext> factory, PageAccess pages)
{
    /// <summary>Roles that the application itself relies on; they cannot be renamed or deleted.</summary>
    public static readonly string[] ProtectedRoles = ["Administrator", "Finance Officer", "Procurement Officer"];

    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex CurrencyPattern();

    /// <summary>Shared setup is changed by the main office only (see LocationRules).</summary>
    private async Task<Result?> SetupBlockedAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await LocationRules.SetupBlockedAsync(db, userId);
    }

    // ------------------------------------------------------------ Projects

    public async Task<List<Project>> GetProjectsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Projects.AsNoTracking().OrderBy(p => p.ProjectCode).ToListAsync();
    }

    public async Task<Result> SaveProjectAsync(Project input, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.Projects) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        var code = (input.ProjectCode ?? "").Trim().ToUpperInvariant();
        var name = (input.ProjectName ?? "").Trim();
        if (code.Length == 0 || name.Length == 0) return Result.Fail("Project code and name are required.");
        if (input.StartDate is not null && input.EndDate is not null && input.EndDate < input.StartDate)
            return Result.Fail("The end date cannot be before the start date.");
        var currency = (input.Currency ?? "").Trim().ToUpperInvariant();
        if (!CurrencyPattern().IsMatch(currency)) return Result.Fail("The currency must be a 3-letter code such as USD.");
        var rate = Math.Round(input.ExchangeRate, 6);
        var rateError = await CheckRateAsync(currency, rate);
        if (rateError is not null) return Result.Fail(rateError);

        await using var db = await factory.CreateDbContextAsync();
        Project entity;
        if (input.ProjectId == 0)
        {
            entity = new Project();
            db.Projects.Add(entity);
        }
        else
        {
            var existing = await db.Projects.FindAsync(input.ProjectId);
            if (existing is null) return Result.Fail("This project no longer exists.");
            entity = existing;
            db.Entry(entity).Property(p => p.RowVersion).OriginalValue = input.RowVersion;
            if ((code != entity.ProjectCode || currency != entity.Currency.Trim()) && await CompanyBudgets.IsCompanyAsync(db, entity.ProjectId))
                return Result.Fail("The code and currency of the company budget cannot change.");
        }

        entity.ProjectCode = code;
        entity.ProjectName = name;
        // the donor comes from the Donors list (alter_24); the old text column keeps its name for the reports that read it
        if (input.DonorId is int donorId)
        {
            var donor = await db.Donors.AsNoTracking().FirstOrDefaultAsync(d => d.DonorId == donorId);
            if (donor is null) return Result.Fail("The donor no longer exists.");
            if (!donor.IsActive && entity.DonorId != donorId) return Result.Fail("This donor is no longer active. Choose another one.");
            entity.DonorName = donor.DonorName;
        }
        else entity.DonorName = null;
        entity.DonorId = input.DonorId;
        entity.StartDate = input.StartDate;
        entity.EndDate = input.EndDate;
        entity.Currency = currency;
        entity.ExchangeRate = rate;
        return await db.TrySaveAsync();
    }

    public async Task<Result> DeleteProjectAsync(int projectId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.Projects) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        await using var db = await factory.CreateDbContextAsync();
        var entity = await db.Projects.FindAsync(projectId);
        if (entity is null) return Result.Success();
        if (await CompanyBudgets.IsCompanyAsync(db, projectId)) return Result.Fail(CompanyBudgets.Permanent);
        if (await db.BudgetLines.AnyAsync(b => b.ProjectId == projectId))
            return Result.Fail("Delete or move this project's budget lines first.");
        if (await db.SubBudgets.AnyAsync(s => s.ProjectId == projectId))
            return Result.Fail("Delete this project's sub-budgets first.");
        db.Projects.Remove(entity);
        return await db.TrySaveAsync();
    }

    // ------------------------------------------------------------ Budget lines

    public async Task<List<BudgetLine>> GetBudgetLinesAsync(int? projectId)
    {
        await using var db = await factory.CreateDbContextAsync();
        IQueryable<BudgetLine> query = db.BudgetLines.AsNoTracking().Include(b => b.Project);
        if (projectId is int id && id > 0) query = query.Where(b => b.ProjectId == id);
        return await query.OrderBy(b => b.Project.ProjectCode).ThenBy(b => b.BudgetCode).ToListAsync();
    }

    /// <summary>For the master budget page: how much of each line is in sub-budgets and how much is still free to allocate.</summary>
    public async Task<Dictionary<int, MasterPosition>> GetBudgetPositionsAsync(List<BudgetLine> lines)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await MasterBudget.PositionsAsync(db, lines);
    }

    /// <summary>The budget groups already in use, with the project they are used in, for suggestions.</summary>
    public async Task<List<(int ProjectId, string Group)>> GetBudgetGroupsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.BudgetLines.AsNoTracking()
            .Where(b => b.BudgetGroup != null && b.BudgetGroup != "")
            .Select(b => new { b.ProjectId, Group = b.BudgetGroup! }).Distinct().ToListAsync();
        return rows.Select(r => (r.ProjectId, r.Group)).ToList();
    }

    /// <summary>
    /// Saves the new and changed rows of the master budget sheet together: either every row is saved or none is.
    /// <see cref="BudgetSheetResult.RowErrors"/> gives the problem of each wrong row, by its position in <paramref name="inputs"/>.
    /// </summary>
    public async Task<BudgetSheetResult> SaveBudgetSheetAsync(IReadOnlyList<BudgetLine> inputs, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.BudgetLines) is { } denied) return new(denied, new Dictionary<int, string>());
        var errors = new Dictionary<int, string>();
        if (await SetupBlockedAsync(userId) is { } blocked) return new(blocked, errors);
        if (inputs.Count == 0) return new(Result.Fail("There are no changes to save."), errors);

        await using var db = await factory.CreateDbContextAsync();
        for (var i = 0; i < inputs.Count; i++)
        {
            var error = await ApplyBudgetLineAsync(db, inputs[i]);
            if (error is not null) errors[i] = error;
        }

        // a budget code is used once in a project; the other rows of the sheet count with their new values
        var projectIds = inputs.Select(l => l.ProjectId).Distinct().ToList();
        var changedIds = inputs.Where(l => l.BudgetLineId != 0).Select(l => l.BudgetLineId).ToHashSet();
        var others = (await db.BudgetLines.AsNoTracking().Where(b => projectIds.Contains(b.ProjectId))
                .Select(b => new { b.BudgetLineId, b.ProjectId, b.BudgetCode }).ToListAsync())
            .Where(b => !changedIds.Contains(b.BudgetLineId))
            .Select(b => (b.ProjectId, Code: b.BudgetCode.Trim().ToUpperInvariant())).ToHashSet();
        var keys = inputs.Select(l => (l.ProjectId, Code: (l.BudgetCode ?? "").Trim().ToUpperInvariant())).ToList();
        for (var i = 0; i < keys.Count; i++)
            if (keys[i].Code.Length > 0 && !errors.ContainsKey(i) && (others.Contains(keys[i]) || keys.Count(k => k == keys[i]) > 1))
                errors[i] = "This budget code is used more than once in the project.";

        if (errors.Count > 0) return new(Result.Fail("Nothing was saved. Correct the marked rows."), errors);
        return new(await db.TrySaveAsync(), errors);
    }

    /// <summary>Checks one row and puts it into the context without saving. Returns the problem, or null.</summary>
    private async Task<string?> ApplyBudgetLineAsync(ErbDbContext db, BudgetLine input)
    {
        var code = (input.BudgetCode ?? "").Trim();
        var currency = (input.Currency ?? "").Trim().ToUpperInvariant();
        if (input.ProjectId <= 0) return "Choose a project.";
        if (code.Length == 0) return "The budget code is required.";
        if (code.Length > 50) return "The budget code is too long (50 characters at most).";
        if ((input.Description?.Trim().Length ?? 0) > 300) return "The description is too long (300 characters at most).";
        if ((input.BudgetGroup?.Trim().Length ?? 0) > 150) return "The budget group is too long (150 characters at most).";
        if ((input.BudgetGroup2?.Trim().Length ?? 0) > 150) return "Group level 2 is too long (150 characters at most).";
        if ((input.BudgetGroup3?.Trim().Length ?? 0) > 150) return "Group level 3 is too long (150 characters at most).";
        if ((input.SubActivity?.Trim().Length ?? 0) > 300) return "The sub-activity is too long (300 characters at most).";
        if (!CurrencyPattern().IsMatch(currency)) return "The currency must be a 3-letter code such as USD.";
        if (input.ApprovedAmount < 0) return "The approved amount cannot be negative.";
        if ((input.FundCode?.Trim().Length ?? 0) > 50) return "The fund code is too long (50 characters at most).";
        if ((input.Activity?.Trim().Length ?? 0) > 300) return "The activity is too long (300 characters at most).";
        if ((input.Note?.Trim().Length ?? 0) > 1000) return "The note is too long (1000 characters at most).";
        if (input.UnitQuantity is decimal q && (q <= 0 || q > 999_999_999_999_999m || Math.Round(q, 3) != q))
            return "The unit quantity must be more than zero, with at most three decimals.";
        if (input.Duration is decimal d && (d <= 0 || d > 9_999_999.99m || Math.Round(d, 2) != d))
            return "The duration must be more than zero, with at most two decimals.";
        if (input.UnitCost is decimal c && (c < 0 || c > 9_999_999_999_999_999.99m || Math.Round(c, 2) != c))
            return "The unit cost must be zero or more, with at most two decimals.";
        if (input.LocationId is int locationId && !await db.Locations.AnyAsync(l => l.LocationId == locationId))
            return "The location no longer exists.";
        if (input.UnitId is int unitId && !await db.Units.AnyAsync(u => u.UnitId == unitId))
            return "The unit no longer exists.";
        var rate = Math.Round(input.ExchangeRate, 6);
        var rateError = await CheckRateAsync(currency, rate);
        if (rateError is not null) return rateError;

        if (input.AccountId is int accountId)
        {
            var account = await db.ChartOfAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.AccountId == accountId);
            if (account is null || account.AccountType != "Expense" || !account.IsPostable || !account.IsActive)
                return "Choose an active expense account that accepts entries.";
        }

        BudgetLine entity;
        if (input.BudgetLineId == 0)
        {
            entity = new BudgetLine { CommittedAmount = 0, SpentAmount = 0 };
            db.BudgetLines.Add(entity);
        }
        else
        {
            var existing = await db.BudgetLines.FindAsync(input.BudgetLineId);
            if (existing is null) return "This budget line no longer exists.";
            if (input.RowVersion is null || !existing.RowVersion.SequenceEqual(input.RowVersion))
                return "This line changed after the sheet was opened (an approval, a payment or another user). Discard changes and try again.";
            entity = existing;
            db.Entry(entity).Property(b => b.RowVersion).OriginalValue = input.RowVersion;

            var used = entity.CommittedAmount + entity.SpentAmount;
            if (input.ApprovedAmount < used)
                return $"The approved amount cannot be lower than what is already committed and spent ({used:N2}).";
            if (input.ProjectId != entity.ProjectId && (await CompanyBudgets.GetAsync(db))?.SalaryBudgetLineId == entity.BudgetLineId)
                return "This line takes the salaries of the company budget and cannot move to another project.";
            if (used > 0 && (input.ProjectId != entity.ProjectId || currency != entity.Currency))
                return "The project and currency cannot change once money is committed or spent.";
            if ((input.ProjectId != entity.ProjectId || currency != entity.Currency)
                && await db.SubBudgetLines.AnyAsync(s => s.BudgetLineId == entity.BudgetLineId))
                return "The project and currency cannot change while the line is in a sub-budget.";
            if (input.ApprovedAmount < entity.ApprovedAmount)
            {
                var position = (await MasterBudget.PositionsAsync(db, new[] { entity }))[entity.BudgetLineId];
                var taken = position.InSubBudgets + position.UsedOutside;
                if (input.ApprovedAmount < taken)
                    return $"The approved amount cannot be lower than what sub-budgets and earlier documents have taken from it ({taken:N2}).";
            }
        }

        entity.ProjectId = input.ProjectId;
        entity.BudgetCode = code;
        entity.BudgetGroup = Clean(input.BudgetGroup);
        entity.BudgetGroup2 = Clean(input.BudgetGroup2);
        entity.BudgetGroup3 = Clean(input.BudgetGroup3);
        entity.SubActivity = Clean(input.SubActivity);
        entity.Description = Clean(input.Description);
        entity.LocationId = input.LocationId;
        entity.FundCode = Clean(input.FundCode);
        entity.Activity = Clean(input.Activity);
        entity.UnitId = input.UnitId;
        entity.UnitQuantity = input.UnitQuantity;
        entity.Duration = input.Duration;
        entity.UnitCost = input.UnitCost;
        entity.Note = Clean(input.Note);
        entity.ApprovedAmount = input.ApprovedAmount;
        entity.Currency = currency;
        entity.ExchangeRate = rate;          // payment vouchers copy this rate when they are saved and paid
        entity.AccountId = input.AccountId;
        entity.BudgetAccountType = "Expense"; // the database accepts only expense accounts on a budget line
        return null;
    }

    public async Task<Result> DeleteBudgetLineAsync(int budgetLineId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.BudgetLines) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        await using var db = await factory.CreateDbContextAsync();
        var entity = await db.BudgetLines.FindAsync(budgetLineId);
        if (entity is null) return Result.Success();
        if ((await CompanyBudgets.GetAsync(db))?.SalaryBudgetLineId == budgetLineId)
            return Result.Fail("This line takes the salaries of the company budget and cannot be deleted. Choose another line on the HR settings page first.");
        if (entity.CommittedAmount + entity.SpentAmount > 0)
            return Result.Fail("This budget line has committed or spent money and cannot be deleted.");
        if (await db.SubBudgetLines.AnyAsync(s => s.BudgetLineId == budgetLineId))
            return Result.Fail("This budget line is in a sub-budget. Remove it from the sub-budgets first.");
        db.BudgetLines.Remove(entity);
        return await db.TrySaveAsync();
    }

    // ------------------------------------------------------------ Currency and accounts

    /// <summary>The reporting currency of the books (AccountingSettings.BaseCurrency).</summary>
    public async Task<string> GetBaseCurrencyAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var value = await db.AccountingSettings.AsNoTracking().Select(s => s.BaseCurrency).FirstOrDefaultAsync();
        return string.IsNullOrWhiteSpace(value) ? "USD" : value.Trim().ToUpperInvariant();
    }

    /// <summary>Expense accounts a budget line can be booked to.</summary>
    public async Task<List<ChartOfAccount>> GetExpenseAccountsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.ChartOfAccounts.AsNoTracking()
            .Where(a => a.AccountType == "Expense" && a.IsPostable && a.IsActive)
            .OrderBy(a => a.AccountCode)
            .ToListAsync();
    }

    /// <summary>Returns a message when the rate is not valid for the currency, otherwise null.</summary>
    private async Task<string?> CheckRateAsync(string currency, decimal rate)
    {
        if (rate <= 0) return "The exchange rate must be greater than zero.";
        var baseCurrency = await GetBaseCurrencyAsync();
        if (currency == baseCurrency && rate != 1m)
            return $"The rate of the base currency ({baseCurrency}) must be 1.";
        return null;
    }

    // ------------------------------------------------------------ Suppliers

    public async Task<List<Supplier>> GetSuppliersAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Suppliers.AsNoTracking().OrderBy(s => s.SupplierName).ToListAsync();
    }

    public async Task<Result> SaveSupplierAsync(Supplier input, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.Suppliers) is { } denied) return denied;
        var name = (input.SupplierName ?? "").Trim();
        if (name.Length == 0) return Result.Fail("The supplier name is required.");

        await using var db = await factory.CreateDbContextAsync();
        Supplier entity;
        if (input.SupplierId == 0)
        {
            entity = new Supplier();
            db.Suppliers.Add(entity);
        }
        else
        {
            var existing = await db.Suppliers.FindAsync(input.SupplierId);
            if (existing is null) return Result.Fail("This supplier no longer exists.");
            entity = existing;
            db.Entry(entity).Property(s => s.RowVersion).OriginalValue = input.RowVersion;
        }

        var group = Clean(input.SupplierGroup);
        var position = Clean(input.ContactPosition);
        if (group?.Length > 150) return Result.Fail("The supplier group can have at most 150 characters.");
        if (position?.Length > 150) return Result.Fail("The contact person's position can have at most 150 characters.");

        entity.SupplierName = name;
        entity.SupplierGroup = group;
        entity.ContactPerson = Clean(input.ContactPerson);
        entity.ContactPosition = position;
        entity.Phone = Clean(input.Phone);
        entity.Email = Clean(input.Email);
        entity.Address = Clean(input.Address);
        entity.IsApproved = input.IsApproved;
        return await db.TrySaveAsync();
    }

    public async Task<Result> DeleteSupplierAsync(int supplierId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.Suppliers) is { } denied) return denied;
        await using var db = await factory.CreateDbContextAsync();
        var entity = await db.Suppliers.FindAsync(supplierId);
        if (entity is null) return Result.Success();
        db.Suppliers.Remove(entity);
        return await db.TrySaveAsync();
    }

    // ------------------------------------------------------------ Locations

    public async Task<List<Location>> GetLocationsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Locations.AsNoTracking().OrderBy(l => l.Country).ThenBy(l => l.LocationName).ToListAsync();
    }

    public async Task<Result> SaveLocationAsync(Location input, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.Locations) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        var name = (input.LocationName ?? "").Trim();
        if (name.Length == 0) return Result.Fail("The location name is required.");

        await using var db = await factory.CreateDbContextAsync();
        var scope = await LocationRules.ScopeAsync(db, userId);
        Location entity;
        if (input.LocationId == 0)
        {
            entity = new Location();
            db.Locations.Add(entity);
        }
        else
        {
            var existing = await db.Locations.FindAsync(input.LocationId);
            if (existing is null) return Result.Fail("This location no longer exists.");
            entity = existing;
        }

        if (entity.IsMainOffice != input.IsMainOffice)
        {
            if (!scope.IsAdmin) return Result.Fail("Only an administrator can change which location is the main office.");
            if (!input.IsMainOffice && scope.RuleOn
                && !await db.Locations.AnyAsync(l => l.IsMainOffice && l.LocationId != input.LocationId))
                return Result.Fail("While the location rule is on, one location must stay the main office.");
            if (input.IsMainOffice && await db.PaymentAccounts.AnyAsync(p => p.LocationId == input.LocationId && input.LocationId != 0))
                return Result.Fail("This location has its own cash box. Remove it under Accounting settings before making it the main office.");
            entity.IsMainOffice = input.IsMainOffice;
        }
        entity.LocationName = name;
        entity.Country = Clean(input.Country);
        return await db.TrySaveAsync();
    }

    public async Task<Result> DeleteLocationAsync(int locationId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.Locations) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        await using var db = await factory.CreateDbContextAsync();
        var entity = await db.Locations.FindAsync(locationId);
        if (entity is null) return Result.Success();
        if (entity.IsMainOffice)
        {
            if (!(await LocationRules.ScopeAsync(db, userId)).IsAdmin)
                return Result.Fail("Only an administrator can delete a main office.");
            if (await LocationRules.IsOnAsync(db) && !await db.Locations.AnyAsync(l => l.IsMainOffice && l.LocationId != locationId))
                return Result.Fail("While the location rule is on, one location must stay the main office.");
        }
        if (await db.Users.AnyAsync(u => u.LocationId == locationId))
            return Result.Fail("Users belong to this location. Move them first.");
        if (await db.PaymentAccounts.AnyAsync(p => p.LocationId == locationId))
            return Result.Fail("This location has its own cash box. Remove it under Accounting settings first.");
        if (await db.JournalEntryLines.AnyAsync(l => l.LocationId == locationId))
            return Result.Fail("Journal entries use this location, so it cannot be deleted.");
        db.Locations.Remove(entity);
        return await db.TrySaveAsync();
    }

    // ------------------------------------------------------------ Roles

    public async Task<List<Role>> GetRolesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Roles.AsNoTracking().OrderBy(r => r.RoleName).ToListAsync();
    }

    public async Task<Result> SaveRoleAsync(Role input)
    {
        var name = (input.RoleName ?? "").Trim();
        if (name.Length == 0) return Result.Fail("The role name is required.");

        await using var db = await factory.CreateDbContextAsync();
        Role entity;
        if (input.RoleId == 0)
        {
            entity = new Role();
            db.Roles.Add(entity);
        }
        else
        {
            var existing = await db.Roles.FindAsync(input.RoleId);
            if (existing is null) return Result.Fail("This role no longer exists.");
            entity = existing;
            if (IsProtectedRole(entity.RoleName) && !string.Equals(entity.RoleName, name, StringComparison.OrdinalIgnoreCase))
                return Result.Fail($"The built-in role \"{entity.RoleName}\" cannot be renamed.");
        }

        entity.RoleName = name;
        return await db.TrySaveAsync();
    }

    public async Task<Result> DeleteRoleAsync(int roleId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var entity = await db.Roles.FindAsync(roleId);
        if (entity is null) return Result.Success();
        if (IsProtectedRole(entity.RoleName))
            return Result.Fail($"The built-in role \"{entity.RoleName}\" cannot be deleted.");
        db.Roles.Remove(entity);
        return await db.TrySaveAsync();
    }

    public static bool IsProtectedRole(string? roleName) =>
        ProtectedRoles.Contains(roleName ?? "", StringComparer.OrdinalIgnoreCase);

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
