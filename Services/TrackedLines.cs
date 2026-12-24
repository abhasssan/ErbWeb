using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// alter_35: tracked lines, the lines of a tracker that have no budget line of their own.
// REPORTING ONLY: nothing here changes accounts, budget lines, budget amounts, committed or spent money, or documents.
//
// Design. In the database each tracking table has two columns, BudgetLineId and TrackedLineId, and a rule (CHECK) that only one
// is set. In the app a line has one number, its "line key" (LineKeys): the budget line id (above 0), or minus the tracked line id
// (below 0). Pages and services pass the key around as they passed the budget line id before; the helpers below turn it back
// into the right column (OfLine, OfLines, InProject).

/// <summary>A line of a project's tracker, budget line or tracked line, as the services check it.</summary>
public sealed record LineInfo(int Key, int ProjectId, int? BudgetLineId, int? TrackedLineId, string Code, string Title,
                              string G1, string G2, string G3, decimal? BaseQuantity, int? UnitId, bool IsActive)
{
    public bool IsTracked => TrackedLineId is not null;

    /// <summary>A line with only the key and the groups, to test a followed group (GroupPath.Contains).</summary>
    public TrackerLine Probe() => new() { LineKey = Key, G1 = G1, G2 = G2, G3 = G3 };

    /// <summary>The audit log rows of the line: ActivityTracking (budget line id) or ProjectTrackedLines (tracked line id).</summary>
    public string AuditTable => IsTracked ? TrackLines.AuditTable : "ActivityTracking";
    public int AuditId => BudgetLineId ?? TrackedLineId!.Value;
}

public static class TrackLines
{
    public const string AuditTable = "ProjectTrackedLines";
    public const string NotInProject = "This line is not in the project any more. Reload the page.";

    /// <summary>The rows of one line (its key).</summary>
    public static IQueryable<T> OfLine<T>(this IQueryable<T> q, int key) where T : class, ILineRef
    {
        if (key > 0) return q.Where(e => e.BudgetLineId == key);
        var t = -key;
        return q.Where(e => e.TrackedLineId == t);
    }

    /// <summary>The rows of some lines (their keys).</summary>
    public static IQueryable<T> OfLines<T>(this IQueryable<T> q, IEnumerable<int> keys) where T : class, ILineRef
    {
        var list = keys.ToList();
        var b = list.Where(k => k > 0).ToList();
        var t = list.Where(k => k < 0).Select(k => -k).ToList();
        return q.Where(e => (e.BudgetLineId != null && b.Contains(e.BudgetLineId.Value)) || (e.TrackedLineId != null && t.Contains(e.TrackedLineId.Value)));
    }

    /// <summary>The rows on the lines (budget or tracked) of a project.</summary>
    public static IQueryable<T> InProject<T>(this IQueryable<T> q, ErbDbContext db, int projectId) where T : class, ILineRef =>
        q.Where(e => (e.BudgetLineId != null && db.BudgetLines.Any(b => b.ProjectId == projectId && b.BudgetLineId == e.BudgetLineId))
                  || (e.TrackedLineId != null && db.ProjectTrackedLines.Any(p => p.ProjectId == projectId && p.TrackedLineId == e.TrackedLineId)));

    public static string TitleOf(string code, string? description, string? subActivity) =>
        (description ?? "").Trim() is { Length: > 0 } d ? d : (subActivity ?? "").Trim() is { Length: > 0 } s ? s : code;

    public static LineInfo Of(BudgetLine b) => new(b.BudgetLineId, b.ProjectId, b.BudgetLineId, null, b.BudgetCode.Trim(),
        TitleOf(b.BudgetCode.Trim(), b.Description, b.SubActivity), (b.BudgetGroup ?? "").Trim(), (b.BudgetGroup2 ?? "").Trim(),
        (b.BudgetGroup3 ?? "").Trim(), b.UnitQuantity, b.UnitId, true);

    public static LineInfo Of(ProjectTrackedLine p) => new(-p.TrackedLineId, p.ProjectId, null, p.TrackedLineId, p.Code.Trim(),
        TitleOf(p.Code.Trim(), p.Description, null), p.BudgetGroup.Trim(), p.BudgetGroup2.Trim(), p.BudgetGroup3.Trim(),
        p.TargetQuantity, p.UnitId, p.IsActive);

    /// <summary>The lines of a project: its budget lines and its tracked lines (only the active ones unless asked).</summary>
    public static async Task<List<LineInfo>> OfProjectAsync(ErbDbContext db, int projectId, bool activeOnly = true)
    {
        var budget = await db.BudgetLines.AsNoTracking().Where(b => b.ProjectId == projectId).ToListAsync();
        var tracked = await db.ProjectTrackedLines.AsNoTracking().Where(p => p.ProjectId == projectId && (!activeOnly || p.IsActive)).ToListAsync();
        return budget.Select(Of).Concat(tracked.Select(Of)).ToList();
    }

    /// <summary>One line of a project (a switched-off tracked line too), or null when it is not in the project.</summary>
    public static async Task<LineInfo?> OneAsync(ErbDbContext db, int projectId, int key)
    {
        if (key > 0)
        {
            var b = await db.BudgetLines.AsNoTracking().FirstOrDefaultAsync(x => x.BudgetLineId == key && x.ProjectId == projectId);
            return b is null ? null : Of(b);
        }
        var p = await db.ProjectTrackedLines.AsNoTracking().FirstOrDefaultAsync(x => x.TrackedLineId == -key && x.ProjectId == projectId);
        return p is null ? null : Of(p);
    }

    /// <summary>The project of a line (its key), or null.</summary>
    public static async Task<int?> ProjectOfAsync(ErbDbContext db, int key) =>
        key > 0
            ? await db.BudgetLines.AsNoTracking().Where(b => b.BudgetLineId == key).Select(b => (int?)b.ProjectId).FirstOrDefaultAsync()
            : await db.ProjectTrackedLines.AsNoTracking().Where(p => p.TrackedLineId == -key).Select(p => (int?)p.ProjectId).FirstOrDefaultAsync();

    /// <summary>The code of each line of a project, by key (switched-off tracked lines too).</summary>
    public static async Task<Dictionary<int, string>> CodesAsync(ErbDbContext db, int projectId) =>
        (await OfProjectAsync(db, projectId, activeOnly: false)).ToDictionary(l => l.Key, l => l.Code);

    /// <summary>
    /// The effective target of every line of a project, by key: a budget line's tracking target (alter_34), else its budget quantity;
    /// a tracked line's own target. Lines without a target are left out.
    /// </summary>
    public static async Task<Dictionary<int, decimal>> TargetsAsync(ErbDbContext db, SchemaStatus schema, int projectId)
    {
        var result = new Dictionary<int, decimal>();
        foreach (var l in await OfProjectAsync(db, projectId, activeOnly: false))
            if (l.BaseQuantity is decimal q) result[l.Key] = q;
        foreach (var (key, target) in await ActivityTrackingService.LoadTargetsAsync(db, schema, projectId))
            if (key > 0) result[key] = target;
        return result;
    }
}

/// <summary>A tracked line as the "Add tracked line" form edits it.</summary>
public sealed class TrackedLineInput
{
    public int TrackedLineId { get; set; }
    public string Code { get; set; } = "";
    public string Description { get; set; } = "";
    public string G1 { get; set; } = "";
    public string G2 { get; set; } = "";
    public string G3 { get; set; } = "";
    public int? BudgetLineId { get; set; }
    public decimal? TargetQuantity { get; set; }
    public int? UnitId { get; set; }
    public string? Note { get; set; }
    public byte[]? RowVersion { get; set; }

    public static TrackedLineInput From(ProjectTrackedLine p) => new()
    {
        TrackedLineId = p.TrackedLineId, Code = p.Code, Description = p.Description, G1 = p.BudgetGroup, G2 = p.BudgetGroup2, G3 = p.BudgetGroup3,
        BudgetLineId = p.BudgetLineId, TargetQuantity = p.TargetQuantity, UnitId = p.UnitId, Note = p.Note, RowVersion = p.RowVersion
    };
}

public sealed partial class ActivityTrackingService
{
    public const int MaxTrackedCodeLength = 50;
    public const int MaxTrackedDescriptionLength = 300;
    public const int MaxTrackedNoteLength = 1000;

    private const string TrackedRefused =
        "Only those who may edit the tracker, and the project managers and supervisors on the project team, can add or change tracked lines.";

    /// <summary>
    /// Who may add, change and switch off tracked lines of a project: Edit on the tracker, or an active member of the project team who
    /// is a project manager there (their team role says "manager") or supervises another active member.
    /// </summary>
    public async Task<bool> MayManageTrackedLinesAsync(int projectId, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return false;
        if (await pages.EditBlockedAsync(userId, AppPages.ActivityTracker) is null) return true;
        await using var db = await factory.CreateDbContextAsync();
        var team = await db.ProjectTeamMembers.AsNoTracking().Where(m => m.ProjectId == projectId && m.IsActive).ToListAsync();
        var me = team.FirstOrDefault(m => m.UserId == userId);
        if (me is null) return false;
        return (me.TeamRole ?? "").Contains("manager", StringComparison.OrdinalIgnoreCase) || team.Any(m => m.SupervisorUserId == userId);
    }

    /// <summary>A tracked line of a project (switched off too), or null.</summary>
    public async Task<ProjectTrackedLine?> GetTrackedLineAsync(int projectId, int trackedLineId, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return null;
        await using var db = await factory.CreateDbContextAsync();
        return await db.ProjectTrackedLines.AsNoTracking().FirstOrDefaultAsync(p => p.TrackedLineId == trackedLineId && p.ProjectId == projectId);
    }

    /// <summary>The switched-off tracked lines of a project (they keep their history; they can be switched on again).</summary>
    public async Task<List<ProjectTrackedLine>> GetInactiveTrackedLinesAsync(int projectId, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return new();
        await using var db = await factory.CreateDbContextAsync();
        return (await db.ProjectTrackedLines.AsNoTracking().Where(p => p.ProjectId == projectId && !p.IsActive).ToListAsync())
            .OrderBy(p => p.Code, NaturalCodeComparer.Instance).ToList();
    }

    /// <summary>
    /// Adds (TrackedLineId 0) or changes a tracked line. The code is unique in the project; the budget line, when given, must be of the
    /// same project (it is shown for reference: its money is never counted again). Goes to the audit log. Returns the line key.
    /// </summary>
    public async Task<(Result Result, int LineKey)> SaveTrackedLineAsync(int projectId, TrackedLineInput input, int userId)
    {
        if (!schema.TrackedLinesReady) return (Result.Fail("The database needs ngo_procurement_alter_35_tracked_lines.sql before tracked lines can be added."), 0);
        if (!await MayManageTrackedLinesAsync(projectId, userId)) return (Result.Fail(TrackedRefused), 0);
        var code = (input.Code ?? "").Trim();
        var description = (input.Description ?? "").Trim();
        var note = (input.Note ?? "").Trim();
        if (code.Length == 0) return (Result.Fail("Give the line a code."), 0);
        if (code.Length > MaxTrackedCodeLength) return (Result.Fail($"The code can have at most {MaxTrackedCodeLength} characters."), 0);
        if (description.Length == 0) return (Result.Fail("Describe the line."), 0);
        if (description.Length > MaxTrackedDescriptionLength) return (Result.Fail($"The description can have at most {MaxTrackedDescriptionLength} characters."), 0);
        if (note.Length > MaxTrackedNoteLength) return (Result.Fail($"The note can have at most {MaxTrackedNoteLength} characters."), 0);
        if ((input.G1 ?? "").Trim().Length > 150 || (input.G2 ?? "").Trim().Length > 150 || (input.G3 ?? "").Trim().Length > 150)
            return (Result.Fail("A group name can have at most 150 characters."), 0);
        if (input.TargetQuantity is <= 0m) return (Result.Fail("The target must be greater than zero (leave it empty for none)."), 0);
        if (input.TargetQuantity is > 999_999_999_999m) return (Result.Fail("The target is too large."), 0);

        await using var db = await factory.CreateDbContextAsync();
        if (await EndedBlockedAsync(db, projectId) is { } ended) return (ended, 0);
        if (input.BudgetLineId is int bl && !await db.BudgetLines.AnyAsync(b => b.BudgetLineId == bl && b.ProjectId == projectId))
            return (Result.Fail("The chosen budget line is not in this project."), 0);
        if (input.UnitId is int u && !await db.Units.AnyAsync(x => x.UnitId == u)) return (Result.Fail("The chosen unit no longer exists."), 0);
        if (await db.ProjectTrackedLines.AnyAsync(p => p.ProjectId == projectId && p.Code == code && p.TrackedLineId != input.TrackedLineId))
            return (Result.Fail($"Another tracked line of this project already has the code {code}."), 0);
        if (await db.BudgetLines.AnyAsync(b => b.ProjectId == projectId && b.BudgetCode.Trim() == code))
            return (Result.Fail($"A budget line of this project already has the code {code}. Choose another code."), 0);

        // groups: a level is kept only when the level above it is given
        var g1 = Clip(input.G1);
        var g2 = g1.Length == 0 ? "" : Clip(input.G2);
        var g3 = g2.Length == 0 ? "" : Clip(input.G3);

        string Show(ProjectTrackedLine p) =>
            $"{p.Code} - {p.Description}" + (p.BudgetGroup.Length > 0 ? $" | {string.Join(" > ", new[] { p.BudgetGroup, p.BudgetGroup2, p.BudgetGroup3 }.Where(g => g.Length > 0))}" : "")
            + (p.TargetQuantity is decimal t ? $" | target {t:0.##}" : "") + (p.BudgetLineId is int b ? $" | budget line {b}" : "")
            + (p.IsActive ? "" : " | switched off");

        ProjectTrackedLine row;
        string? before = null;
        var now = DateTime.Now;
        if (input.TrackedLineId == 0)
        {
            row = new ProjectTrackedLine { ProjectId = projectId, CreatedById = userId, CreatedAt = now, IsActive = true };
            db.ProjectTrackedLines.Add(row);
        }
        else
        {
            var found = await db.ProjectTrackedLines.FirstOrDefaultAsync(p => p.TrackedLineId == input.TrackedLineId && p.ProjectId == projectId);
            if (found is null) return (Result.Fail("This tracked line no longer exists. Reload the page."), 0);
            row = found;
            if (input.RowVersion is not null) db.Entry(row).Property(p => p.RowVersion).OriginalValue = input.RowVersion;
            before = Show(row);
            row.UpdatedById = userId;
            row.UpdatedAt = now;
        }
        row.Code = code;
        row.Description = description;
        row.BudgetGroup = g1;
        row.BudgetGroup2 = g2;
        row.BudgetGroup3 = g3;
        row.BudgetLineId = input.BudgetLineId;
        row.TargetQuantity = input.TargetQuantity is decimal q ? Math.Round(q, 2) : null;
        row.UnitId = input.UnitId;
        row.Note = note.Length == 0 ? null : note;
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);
        var after = Show(row);
        if (before != after)
        {
            db.AuditLogs.Add(new AuditLog
            {
                TableName = TrackLines.AuditTable, RecordId = row.TrackedLineId, Action = before is null ? "Tracked line added" : "Tracked line changed",
                OldValue = before, NewValue = after, ChangedById = userId, ChangedAt = now
            });
            saved = await db.TrySaveAsync();
        }
        return (saved, saved.Ok ? -row.TrackedLineId : 0);
    }

    /// <summary>Switches a tracked line off (it leaves the tracker; its history stays) or on again. Goes to the audit log.</summary>
    public async Task<Result> SetTrackedLineActiveAsync(int projectId, int trackedLineId, bool active, int userId)
    {
        if (!await MayManageTrackedLinesAsync(projectId, userId)) return Result.Fail(TrackedRefused);
        await using var db = await factory.CreateDbContextAsync();
        if (await EndedBlockedAsync(db, projectId) is { } ended) return ended;
        var row = await db.ProjectTrackedLines.FirstOrDefaultAsync(p => p.TrackedLineId == trackedLineId && p.ProjectId == projectId);
        if (row is null) return Result.Fail("This tracked line no longer exists. Reload the page.");
        if (row.IsActive == active) return Result.Success();
        var now = DateTime.Now;
        row.IsActive = active;
        row.UpdatedById = userId;
        row.UpdatedAt = now;
        db.AuditLogs.Add(new AuditLog
        {
            TableName = TrackLines.AuditTable, RecordId = row.TrackedLineId, Action = active ? "Tracked line switched on" : "Tracked line switched off",
            OldValue = active ? "switched off" : "active", NewValue = $"{row.Code}: " + (active ? "active" : "switched off"), ChangedById = userId, ChangedAt = now
        });
        return await db.TrySaveAsync();
    }

    /// <summary>The active units, for the unit list of the form.</summary>
    public async Task<List<UnitOfMeasure>> GetUnitsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Units.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.UnitName).ToListAsync();
    }

    /// <summary>The groups used in a project (budget lines and tracked lines), for the group lists of the form.</summary>
    public async Task<List<GroupPath>> GetGroupsAsync(int projectId, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return new();
        await using var db = await factory.CreateDbContextAsync();
        return (await TrackLines.OfProjectAsync(db, projectId, activeOnly: false))
            .Where(l => l.G1.Length > 0).Select(l => new GroupPath(l.G1, l.G2, l.G3)).DistinctBy(g => g.Key)
            .OrderBy(g => g.G1).ThenBy(g => g.G2).ThenBy(g => g.G3).ToList();
    }
}
