using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

public sealed class TemplateStepEdit
{
    public string StepName { get; set; } = "";
    public string ActionType { get; set; } = "Approve";
    public bool RequiresSignature { get; set; } = true;
    public int? SlaHours { get; set; }
    public List<int> RoleIds { get; set; } = new();
}

public sealed class TemplateEdit
{
    public int TemplateId { get; set; }
    public string DocType { get; set; } = "PR";
    public string TemplateName { get; set; } = "";
    public decimal? MinAmount { get; set; }
    public decimal? MaxAmount { get; set; }
    public string? Currency { get; set; }
    public bool IsActive { get; set; } = true;
    public List<TemplateStepEdit> Steps { get; set; } = new();

    /// <summary>Set when the template is read: an approval is running on it, so its steps cannot change.</summary>
    public bool StepsLocked { get; set; }
    public bool CanDelete { get; set; }
    public int InProgress { get; set; }
}

public sealed class TemplateRow
{
    public int TemplateId { get; set; }
    public string DocType { get; set; } = "";
    public string TemplateName { get; set; } = "";
    public decimal? MinAmount { get; set; }
    public decimal? MaxAmount { get; set; }
    public string? Currency { get; set; }
    public bool IsActive { get; set; }
    public string Steps { get; set; } = "";
    public int InProgress { get; set; }
}

public sealed record RoleChoice(int RoleId, string RoleName, int ActiveUsers);

public sealed class StepRoleRow
{
    public int TemplateStepId { get; set; }
    public int RoleId { get; set; }
}

/// <summary>
/// Approval route templates (PR, PO, PV, AD, SE). Step 1 is always the preparer's signature (no roles); every later step names
/// the roles whose holders can be picked to receive it. Steps are locked while an approval is running on the template.
/// </summary>
public sealed class WorkflowAdminService(IDbContextFactory<ErbDbContext> factory)
{
    public static readonly string[] DocTypes = ["PR", "PO", "PV", "AD", "SE", "SI"];
    public static readonly string[] ActionTypes = ["Sign", "Review", "Approve"];
    public const int MaxSteps = 10;

    public static string DocTypeName(string type) => type.Trim() switch
    {
        "PR" => "Purchase request",
        "PO" => "Purchase order",
        "PV" => "Payment voucher",
        "AD" => "Advance",
        "SE" => "Advance settlement",
        "SI" => "Stock issue",
        "IS" => "Issue",   // notices about activity issues (alter_30); not an approval route
        "RM" => "Report reminder",   // weekly progress report reminders (alter_31); not an approval route
        "MR" => "Main office request",   // requests to main office (alter_40); not an approval route
        _ => type
    };

    // ============================================================ Reading

    public async Task<List<RoleChoice>> GetRoleChoicesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var roles = await db.Roles.AsNoTracking().Where(r => r.RoleName != "Administrator").OrderBy(r => r.RoleName).ToListAsync();
        var counts = await db.Users.AsNoTracking().Where(u => u.IsActive).GroupBy(u => u.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.RoleId, x => x.Count);
        return roles.Select(r => new RoleChoice(r.RoleId, r.RoleName, counts.GetValueOrDefault(r.RoleId))).ToList();
    }

    private static async Task<List<StepRoleRow>> StepRolesAsync(ErbDbContext db) =>
        await db.Database.SqlQueryRaw<StepRoleRow>("SELECT TemplateStepId, RoleId FROM dbo.WorkflowStepRoles").ToListAsync();

    public async Task<List<TemplateRow>> GetListAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var templates = await db.WorkflowTemplates.AsNoTracking().OrderBy(t => t.DocType).ThenBy(t => t.MinAmount ?? 0m).ThenBy(t => t.TemplateName).ToListAsync();
        var steps = await db.WorkflowTemplateSteps.AsNoTracking().OrderBy(s => s.StepOrder).ToListAsync();
        var running = await db.WorkflowInstances.AsNoTracking().Where(i => i.Status == "InProgress")
            .GroupBy(i => i.TemplateId).Select(g => new { TemplateId = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.TemplateId, x => x.Count);
        return templates.Select(t => new TemplateRow
        {
            TemplateId = t.TemplateId, DocType = t.DocType.Trim(), TemplateName = t.TemplateName, MinAmount = t.MinAmount, MaxAmount = t.MaxAmount,
            Currency = t.Currency?.Trim(), IsActive = t.IsActive, InProgress = running.GetValueOrDefault(t.TemplateId),
            Steps = string.Join(" → ", steps.Where(s => s.TemplateId == t.TemplateId).Select(s => s.StepName))
        }).ToList();
    }

    public async Task<TemplateEdit?> GetAsync(int templateId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var t = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.TemplateId == templateId);
        if (t is null) return null;
        var steps = await db.WorkflowTemplateSteps.AsNoTracking().Where(s => s.TemplateId == templateId).OrderBy(s => s.StepOrder).ToListAsync();
        var stepIds = steps.Select(s => s.TemplateStepId).ToHashSet();
        var roles = (await StepRolesAsync(db)).Where(r => stepIds.Contains(r.TemplateStepId)).ToList();
        var inProgress = await db.WorkflowInstances.CountAsync(i => i.TemplateId == templateId && i.Status == "InProgress");
        var everUsed = await db.WorkflowInstances.AnyAsync(i => i.TemplateId == templateId);
        return new TemplateEdit
        {
            TemplateId = t.TemplateId, DocType = t.DocType.Trim(), TemplateName = t.TemplateName, MinAmount = t.MinAmount, MaxAmount = t.MaxAmount,
            Currency = t.Currency?.Trim(), IsActive = t.IsActive, InProgress = inProgress, StepsLocked = inProgress > 0, CanDelete = !everUsed,
            Steps = steps.Select(s => new TemplateStepEdit
            {
                StepName = s.StepName, ActionType = s.ActionType, RequiresSignature = s.RequiresSignature, SlaHours = s.SlaHours,
                RoleIds = roles.Where(r => r.TemplateStepId == s.TemplateStepId).Select(r => r.RoleId).ToList()
            }).ToList()
        };
    }

    // ============================================================ Rules

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Checks one template on its own. Returns the first problem or null.</summary>
    private static async Task<string?> ValidateAsync(ErbDbContext db, TemplateEdit e, bool checkSteps)
    {
        if (!DocTypes.Contains(e.DocType)) return "Choose what the route is for.";
        if (Clean(e.TemplateName) is null) return "Enter a name for the route.";
        if (e.TemplateName.Trim().Length > 100) return "The name is too long (at most 100 characters).";
        if (e.MinAmount is < 0m) return "The lowest amount cannot be negative.";
        if (e.MaxAmount is <= 0m) return "The highest amount must be more than zero.";
        if (e.MinAmount is decimal lo && e.MaxAmount is decimal hi && hi <= lo) return "The highest amount must be more than the lowest amount.";
        var currency = Clean(e.Currency)?.ToUpperInvariant();
        if (currency is not null && currency.Length != 3) return "A currency code has three letters, for example USD.";
        if ((e.MinAmount is not null || e.MaxAmount is not null) && currency is null)
            return "An amount range needs a currency, because amounts in different currencies cannot be compared.";

        if (!checkSteps) return null;
        if (e.Steps.Count < 2) return "A route needs at least two steps: the preparer's signature and one approval.";
        if (e.Steps.Count > MaxSteps) return $"A route can have at most {MaxSteps} steps.";

        var roles = await db.Roles.AsNoTracking().ToDictionaryAsync(r => r.RoleId, r => r.RoleName);
        for (var i = 0; i < e.Steps.Count; i++)
        {
            var s = e.Steps[i];
            var label = $"Step {i + 1}";
            if (Clean(s.StepName) is null) return $"{label}: enter a name.";
            if (s.StepName.Trim().Length > 100) return $"{label}: the name is too long.";
            if (!ActionTypes.Contains(s.ActionType)) return $"{label}: choose the kind of action.";
            if (s.SlaHours is int h && (h < 1 || h > 24 * 90)) return $"{label}: the time allowed must be between 1 hour and 90 days.";
            var ids = s.RoleIds.Distinct().ToList();
            if (i == 0)
            {
                if (ids.Count > 0) return "Step 1 is the preparer's own signature, so it takes no roles.";
            }
            else
            {
                if (ids.Count == 0) return $"{label}: choose at least one role that can act on it.";
                foreach (var id in ids)
                {
                    if (!roles.TryGetValue(id, out var name)) return $"{label}: a chosen role no longer exists.";
                    if (name == "Administrator") return $"{label}: the Administrator role cannot be an approval step (it is for running the system).";
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Two active routes of the same kind that start at the same amount and can apply to the same currency leave the
    /// engine guessing. (When ranges differ it takes the one with the highest lowest-amount.)
    /// </summary>
    private static async Task<string?> AmbiguityAsync(ErbDbContext db, TemplateEdit e)
    {
        if (!e.IsActive) return null;
        var currency = Clean(e.Currency)?.ToUpperInvariant();
        var others = await db.WorkflowTemplates.AsNoTracking()
            .Where(t => t.DocType == e.DocType && t.IsActive && t.TemplateId != e.TemplateId).ToListAsync();
        foreach (var o in others)
        {
            var sameStart = (o.MinAmount ?? 0m) == (e.MinAmount ?? 0m);
            var oc = o.Currency?.Trim();
            var overlapCurrency = oc is null || currency is null || string.Equals(oc, currency, StringComparison.OrdinalIgnoreCase);
            if (sameStart && overlapCurrency)
                return $"The active route \"{o.TemplateName}\" starts at the same amount and applies to the same currency. Change this route's range or currency, or switch the other one off.";
        }
        return null;
    }

    // ============================================================ Save

    public async Task<(Result Result, int TemplateId)> SaveAsync(TemplateEdit e)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        WorkflowTemplate? t = null;
        var stepsLocked = false;
        if (e.TemplateId != 0)
        {
            t = await db.WorkflowTemplates.FirstOrDefaultAsync(x => x.TemplateId == e.TemplateId);
            if (t is null) return (Result.Fail("This route no longer exists."), 0);
            if (t.DocType.Trim() != e.DocType && await db.WorkflowInstances.AnyAsync(i => i.TemplateId == t.TemplateId))
                return (Result.Fail("A route that has been used cannot change what it is for. Duplicate it instead."), 0);
            stepsLocked = await db.WorkflowInstances.AnyAsync(i => i.TemplateId == t.TemplateId && i.Status == "InProgress");
        }

        var error = await ValidateAsync(db, e, checkSteps: !stepsLocked);
        if (error is null && e.IsActive) error = await AmbiguityAsync(db, e);
        if (error is not null) return (Result.Fail(error), 0);

        // the last active route of a kind cannot be switched off: nobody could submit that kind of document
        if (t is not null && t.IsActive && !e.IsActive
            && !await db.WorkflowTemplates.AnyAsync(x => x.DocType == t.DocType && x.IsActive && x.TemplateId != t.TemplateId))
            return (Result.Fail($"This is the only active {DocTypeName(e.DocType).ToLowerInvariant()} route. Switch another one on first, or nobody can submit."), 0);

        if (t is null)
        {
            t = new WorkflowTemplate { DocType = e.DocType };
            db.WorkflowTemplates.Add(t);
        }
        t.TemplateName = e.TemplateName.Trim();
        t.MinAmount = e.MinAmount;
        t.MaxAmount = e.MaxAmount;
        t.Currency = Clean(e.Currency)?.ToUpperInvariant();
        t.IsActive = e.IsActive;
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);

        if (!stepsLocked)
        {
            // remove the old steps first so the (template, order) key never clashes; their roles go with them
            var old = await db.WorkflowTemplateSteps.Where(s => s.TemplateId == t.TemplateId).ToListAsync();
            if (old.Count > 0)
            {
                db.WorkflowTemplateSteps.RemoveRange(old);
                var removed = await db.TrySaveAsync();
                if (!removed.Ok) return (removed, 0);
            }
            for (var i = 0; i < e.Steps.Count; i++)
            {
                var s = e.Steps[i];
                var step = new WorkflowTemplateStep
                {
                    TemplateId = t.TemplateId, StepOrder = (byte)(i + 1), StepName = s.StepName.Trim(), ActionType = s.ActionType,
                    RequiresSignature = s.RequiresSignature, SlaHours = s.SlaHours
                };
                db.WorkflowTemplateSteps.Add(step);
                var stepSaved = await db.TrySaveAsync();
                if (!stepSaved.Ok) return (stepSaved, 0);
                foreach (var roleId in s.RoleIds.Distinct())
                    await db.Database.ExecuteSqlRawAsync("INSERT INTO dbo.WorkflowStepRoles (TemplateStepId, RoleId) VALUES ({0}, {1})", step.TemplateStepId, roleId);
            }
        }
        await tx.CommitAsync();
        return (Result.Success(), t.TemplateId);
    }

    public async Task<Result> SetActiveAsync(int templateId, bool active)
    {
        var e = await GetAsync(templateId);
        if (e is null) return Result.Fail("This route no longer exists.");
        if (e.IsActive == active) return Result.Success();
        e.IsActive = active;
        var (result, _) = await SaveAsync(e);
        return result;
    }

    /// <summary>A copy that is switched off, so it can be changed freely and then switched on in place of the old one.</summary>
    public async Task<(Result Result, int TemplateId)> DuplicateAsync(int templateId)
    {
        var e = await GetAsync(templateId);
        if (e is null) return (Result.Fail("This route no longer exists."), 0);
        e.TemplateId = 0;
        e.IsActive = false;
        e.TemplateName = (e.TemplateName.Length > 90 ? e.TemplateName[..90] : e.TemplateName) + " (copy)";
        return await SaveAsync(e);
    }

    public async Task<Result> DeleteAsync(int templateId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var t = await db.WorkflowTemplates.FirstOrDefaultAsync(x => x.TemplateId == templateId);
        if (t is null) return Result.Success();
        if (await db.WorkflowInstances.AnyAsync(i => i.TemplateId == templateId))
            return Result.Fail("This route has been used by documents, so it cannot be deleted. Switch it off instead.");
        if (t.IsActive && !await db.WorkflowTemplates.AnyAsync(x => x.DocType == t.DocType && x.IsActive && x.TemplateId != templateId))
            return Result.Fail("This is the only active route of its kind. Switch another one on first.");
        db.WorkflowTemplates.Remove(t);   // steps and their roles are removed by the database
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        await tx.CommitAsync();
        return result;
    }
}
