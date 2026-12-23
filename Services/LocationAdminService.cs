using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

public sealed class LocationReview
{
    public bool RuleOn { get; set; }
    public List<string> MainOffices { get; set; } = new();
    public List<string> UsersWithoutLocation { get; set; } = new();
    public int BlankRequests { get; set; }
    public int BlankOrders { get; set; }
    public int BlankAdvances { get; set; }
    public int BlankAssets { get; set; }
    /// <summary>Approval steps that nobody could take for a location.</summary>
    public List<string> Gaps { get; set; } = new();
}

/// <summary>The Location access page: review, fill blank locations, turn the rule on or off. Administrators only.</summary>
public sealed class LocationAdminService(IDbContextFactory<ErbDbContext> factory)
{
    private const string NotAllowed = "Only an administrator can do this.";

    public async Task<LocationReview> ReviewAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var review = new LocationReview
        {
            RuleOn = await LocationRules.IsOnAsync(db),
            MainOffices = await db.Locations.AsNoTracking().Where(l => l.IsMainOffice).OrderBy(l => l.LocationName).Select(l => l.LocationName).ToListAsync(),
            UsersWithoutLocation = await db.Users.AsNoTracking()
                .Where(u => u.IsActive && u.LocationId == null && u.Role.RoleName != LocationRules.AdminRole)
                .OrderBy(u => u.FullName).Select(u => u.FullName).ToListAsync(),
            BlankRequests = await db.PurchaseDocuments.CountAsync(d => d.DocType == "PR" && d.LocationId == null),
            BlankOrders = await db.PurchaseDocuments.CountAsync(d => d.DocType == "PO" && d.LocationId == null),
            BlankAdvances = await db.Advances.CountAsync(a => a.LocationId == null),
            BlankAssets = await db.FixedAssets.CountAsync(a => a.LocationId == null)
        };

        var locations = await db.Locations.AsNoTracking().OrderBy(l => l.LocationName).ToListAsync();
        var main = locations.Where(l => l.IsMainOffice).Select(l => l.LocationId).ToHashSet();
        var users = await db.Users.AsNoTracking().Where(u => u.IsActive)
            .Select(u => new { u.RoleId, u.LocationId, IsAdmin = u.Role.RoleName == LocationRules.AdminRole }).ToListAsync();
        var steps = await (from s in db.WorkflowTemplateSteps.AsNoTracking()
                           join t in db.WorkflowTemplates.AsNoTracking() on s.TemplateId equals t.TemplateId
                           where t.IsActive
                           orderby t.TemplateName, s.StepOrder
                           select new { s.TemplateStepId, s.StepName, t.TemplateName }).ToListAsync();
        foreach (var step in steps)
        {
            var roles = await db.Database
                .SqlQueryRaw<int>("SELECT RoleId AS Value FROM dbo.WorkflowStepRoles WHERE TemplateStepId = {0}", step.TemplateStepId).ToListAsync();
            if (roles.Count == 0) continue;   // the creator's own step
            var holders = users.Where(u => roles.Contains(u.RoleId)).ToList();
            foreach (var l in locations)
                if (!holders.Any(u => u.IsAdmin || (u.LocationId is int at && (at == l.LocationId || main.Contains(at)))))
                    review.Gaps.Add($"{step.TemplateName}, step \"{step.StepName}\": nobody can take it for {l.LocationName}.");
        }
        return review;
    }

    /// <summary>
    /// Gives blank documents and assets their creator's location; an order made from a request takes the request's.
    /// What cannot be decided (the creator has no location) stays blank, which counts as the main office.
    /// </summary>
    public async Task<(Result Result, int Filled)> FillBlanksAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!(await LocationRules.ScopeAsync(db, userId)).IsAdmin) return (Result.Fail(NotAllowed), 0);
        await using var tx = await db.Database.BeginTransactionAsync();
        var filled = await db.Database.ExecuteSqlRawAsync("""
            UPDATE d SET LocationId = u.LocationId FROM dbo.PurchaseDocuments d JOIN dbo.Users u ON u.UserId = d.CreatedById
            WHERE d.DocType = 'PR' AND d.LocationId IS NULL AND u.LocationId IS NOT NULL
            """);
        filled += await db.Database.ExecuteSqlRawAsync("""
            UPDATE d SET LocationId = s.LocationId FROM dbo.PurchaseDocuments d JOIN dbo.PurchaseDocuments s ON s.DocumentId = d.SourceDocumentId
            WHERE d.DocType = 'PO' AND d.LocationId IS NULL AND s.LocationId IS NOT NULL
            """);
        filled += await db.Database.ExecuteSqlRawAsync("""
            UPDATE d SET LocationId = u.LocationId FROM dbo.PurchaseDocuments d JOIN dbo.Users u ON u.UserId = d.CreatedById
            WHERE d.DocType = 'PO' AND d.SourceDocumentId IS NULL AND d.LocationId IS NULL AND u.LocationId IS NOT NULL
            """);
        filled += await db.Database.ExecuteSqlRawAsync("""
            UPDATE a SET LocationId = u.LocationId FROM dbo.Advances a JOIN dbo.Users u ON u.UserId = a.RequesterId
            WHERE a.LocationId IS NULL AND u.LocationId IS NOT NULL
            """);
        filled += await db.Database.ExecuteSqlRawAsync("""
            UPDATE f SET LocationId = u.LocationId FROM dbo.FixedAssets f JOIN dbo.Users u ON u.UserId = f.CreatedById
            WHERE f.LocationId IS NULL AND u.LocationId IS NOT NULL
            """);
        await tx.CommitAsync();
        return (Result.Success(), filled);
    }

    public async Task<Result> SetRuleAsync(bool on, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!(await LocationRules.ScopeAsync(db, userId)).IsAdmin) return Result.Fail(NotAllowed);
        if (on && !await db.Locations.AnyAsync(l => l.IsMainOffice))
            return Result.Fail("Mark the main office on the Locations page first.");
        var row = await db.AccessSettings.FirstOrDefaultAsync();
        if (row is null) db.AccessSettings.Add(row = new AccessSetting { SettingId = 1 });
        row.LocationRuleOn = on;
        return await db.TrySaveAsync();
    }
}
