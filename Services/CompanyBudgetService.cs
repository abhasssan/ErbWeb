using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>
/// The permanent company budget (alter_36): an ordinary project whose id is kept in the one-row table CompanyBudget, with the budget
/// line that takes salaries by default. The database refuses to delete either; the services refuse it first, with a clear message.
/// </summary>
public static class CompanyBudgets
{
    public const string Permanent = "The company budget is permanent and cannot be deleted.";

    /// <summary>The company budget's ids, or null while alter_36 has not run.</summary>
    public static async Task<CompanyBudget?> GetAsync(ErbDbContext db)
    {
        try { return await db.CompanyBudgets.AsNoTracking().FirstOrDefaultAsync(); }
        catch (SqlException ex) when (ex.Number == 208) { return null; }
    }

    public static async Task<bool> IsCompanyAsync(ErbDbContext db, int projectId) => (await GetAsync(db))?.ProjectId == projectId;
}

/// <summary>The company budget for pages.</summary>
public sealed class CompanyBudgetService(IDbContextFactory<ErbDbContext> factory, PageAccess pages)
{
    public async Task<CompanyBudget?> GetAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await CompanyBudgets.GetAsync(db);
    }

    /// <summary>The projects of a list without the company budget: the tracking tools follow activities, not running costs.</summary>
    public async Task<List<Project>> WithoutCompanyAsync(List<Project> projects) =>
        await GetAsync() is { } company ? projects.Where(p => p.ProjectId != company.ProjectId).ToList() : projects;

    public async Task<List<BudgetLine>> GetLinesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await CompanyBudgets.GetAsync(db) is not { } company) return new();
        return await db.BudgetLines.AsNoTracking().Where(b => b.ProjectId == company.ProjectId).OrderBy(b => b.BudgetCode).ToListAsync();
    }

    /// <summary>Chooses the company budget line that takes the part of a salary no project pays.</summary>
    public async Task<Result> SetSalaryLineAsync(int budgetLineId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.HrSettings) is { } denied) return denied;
        await using var db = await factory.CreateDbContextAsync();
        if (await LocationRules.SetupBlockedAsync(db, userId) is { } blocked) return blocked;
        var company = await db.CompanyBudgets.FirstOrDefaultAsync();
        if (company is null) return Result.Fail("The company budget is missing. Run ngo_procurement_alter_36_company_budget.sql first.");
        if (!await db.BudgetLines.AnyAsync(b => b.BudgetLineId == budgetLineId && b.ProjectId == company.ProjectId))
            return Result.Fail("Choose a line of the company budget.");
        company.SalaryBudgetLineId = budgetLineId;
        return await db.TrySaveAsync();
    }
}