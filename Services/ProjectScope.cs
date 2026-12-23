using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>The projects one user may see in the tracking tools.</summary>
public sealed class ProjectScopeInfo(bool all, IReadOnlySet<int> projectIds, int? companyProjectId = null)
{
    /// <summary>The role has "See all projects" (or is the Administrator).</summary>
    public bool All { get; } = all;
    /// <summary>The projects whose team the user is on today (empty when <see cref="All"/>).</summary>
    public IReadOnlySet<int> ProjectIds { get; } = projectIds;
    /// <summary>The company budget (alter_36) has no activities, so nobody sees it in the tracking tools.</summary>
    public bool Can(int projectId) => projectId != companyProjectId && (All || ProjectIds.Contains(projectId));
    /// <summary>The user is on no project team and may not see all projects.</summary>
    public bool NoTeam => !All && ProjectIds.Count == 0;

    public static readonly ProjectScopeInfo None = new(false, new HashSet<int>());

    /// <summary>Keeps the projects the user may see.</summary>
    public List<Project> Filter(IEnumerable<Project> projects) => projects.Where(p => Can(p.ProjectId)).ToList();
}

/// <summary>An active user who is on no active project team and whose role may not see all projects.</summary>
public sealed record UserWithoutTeam(int UserId, string Name, string? Email, string RoleName);

/// <summary>
/// Project access in the tracking tools (activity tracker, dashboard, project team, indicator tracking, progress reports, issues,
/// monthly snapshots and the DIP export, reminders and the tracking notices). A user sees a project when they are an active member of
/// its team today (Project team page: active, and today between its start and end dates), or when their role has "See all projects"
/// (the tick <see cref="AppPages.AllProjects"/> of the Roles page, alter_34; the Administrator always has it). Supervisors and project
/// managers follow the same rule. When someone leaves a team their access ends; what they wrote stays and stays theirs.
/// Purchasing, budget and finance pages are not affected.
/// </summary>
public sealed class ProjectScope(IDbContextFactory<ErbDbContext> factory, PageAccess pages, SchemaStatus schema)
{
    public const string NoAccessText = "No access: you are not on the team of this project. Ask its project manager to add you.";
    public const string NoTeamText = "You are not on any project team. Ask your project manager to add you.";

    // a Blazor circuit keeps this service: a short memory so that a page does not ask the database at every click
    private readonly Dictionary<int, (DateTime At, ProjectScopeInfo Info)> _cache = new();
    private static readonly TimeSpan Keep = TimeSpan.FromSeconds(20);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    /// <summary>The project ids of the teams the user is on today.</summary>
    public static IQueryable<int> TeamProjectIds(ErbDbContext db, int userId)
    {
        var today = Today;
        return db.ProjectTeamMembers.Where(m => m.UserId == userId && m.IsActive && m.StartDate <= today && (m.EndDate == null || m.EndDate >= today))
                                    .Select(m => m.ProjectId);
    }

    /// <summary>True when the role sees every project. Before alter_34 the built-in roles of <see cref="AppPages"/> do.</summary>
    public async Task<bool> RoleSeesAllAsync(string? roleName)
    {
        if (string.IsNullOrEmpty(roleName)) return false;
        if (string.Equals(roleName, AppPages.AdminRole, StringComparison.OrdinalIgnoreCase)) return true;
        var level = await pages.StoredLevelAsync(roleName, AppPages.AllProjects);
        if (level is PageLevel l) return l >= PageLevel.View;
        return !schema.AccessReady && AppPages.ByKey[AppPages.AllProjects].DefaultView.Contains(roleName, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<ProjectScopeInfo> ForUserAsync(int userId)
    {
        if (userId <= 0) return ProjectScopeInfo.None;
        if (_cache.TryGetValue(userId, out var hit) && DateTime.UtcNow - hit.At < Keep) return hit.Info;

        await using var db = await factory.CreateDbContextAsync();
        var role = await db.Users.AsNoTracking().Where(u => u.UserId == userId && u.IsActive).Select(u => u.Role.RoleName).FirstOrDefaultAsync();
        ProjectScopeInfo info;
        if (role is null) info = ProjectScopeInfo.None;
        else if (await RoleSeesAllAsync(role))
            info = new ProjectScopeInfo(true, new HashSet<int>(), schema.HrReady() ? (await CompanyBudgets.GetAsync(db))?.ProjectId : null);
        else info = new ProjectScopeInfo(false, (await TeamProjectIds(db, userId).Distinct().ToListAsync()).ToHashSet());
        _cache[userId] = (DateTime.UtcNow, info);
        return info;
    }

    public async Task<bool> CanSeeAsync(int userId, int projectId) => (await ForUserAsync(userId)).Can(projectId);

    /// <summary>For the services: null when the user may see the project, otherwise the refusal.</summary>
    public async Task<Result?> BlockedAsync(int userId, int projectId) =>
        await CanSeeAsync(userId, projectId) ? null : Result.Fail(NoAccessText);

    /// <summary>The projects of the list the user may see.</summary>
    public async Task<List<Project>> FilterAsync(int userId, IEnumerable<Project> projects) => (await ForUserAsync(userId)).Filter(projects);

    /// <summary>Active users on no active project team whose role may not see all projects (the Project team page lists them).</summary>
    public async Task<List<UserWithoutTeam>> UsersWithoutTeamAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var today = Today;
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive && !db.ProjectTeamMembers.Any(m => m.UserId == u.UserId && m.IsActive && m.StartDate <= today
                                                                   && (m.EndDate == null || m.EndDate >= today)))
            .OrderBy(u => u.FullName)
            .Select(u => new UserWithoutTeam(u.UserId, u.FullName, u.Email, u.Role.RoleName)).ToListAsync();
        var result = new List<UserWithoutTeam>();
        foreach (var u in users)
            if (!await RoleSeesAllAsync(u.RoleName)) result.Add(u);
        return result;
    }

    /// <summary>
    /// Of the given users, the ones who may see the project (for notices, which are written by static code without this service):
    /// active users whose role sees all projects, or who are on the project team today.
    /// </summary>
    public static async Task<HashSet<int>> WhoSeesAsync(ErbDbContext db, int projectId, IReadOnlyCollection<int> userIds)
    {
        if (userIds.Count == 0) return new();
        var today = Today;
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.UserId) && u.IsActive)
            .Select(u => new { u.UserId, u.RoleId, u.Role.RoleName }).ToListAsync();
        var onTeam = (await db.ProjectTeamMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId && userIds.Contains(m.UserId) && m.IsActive && m.StartDate <= today && (m.EndDate == null || m.EndDate >= today))
            .Select(m => m.UserId).ToListAsync()).ToHashSet();

        // the roles with "See all projects": the ticks of the Roles page once alter_34 ran, the built-in roles before
        HashSet<int> seeAllRoles;
        try
        {
            var ready = (await db.Database.SqlQueryRaw<int>(
                "SELECT CASE WHEN COL_LENGTH(N'dbo.ActivityTracking', N'TrackingTarget') IS NULL THEN 0 ELSE 1 END AS Value").ToListAsync()).FirstOrDefault() == 1;
            var defaults = AppPages.ByKey[AppPages.AllProjects].DefaultView;
            seeAllRoles = ready
                ? (await db.RolePageAccesses.AsNoTracking().Where(a => a.PageKey == AppPages.AllProjects).Select(a => a.RoleId).ToListAsync()).ToHashSet()
                : users.Where(u => defaults.Contains(u.RoleName, StringComparer.OrdinalIgnoreCase)).Select(u => u.RoleId).ToHashSet();
        }
        catch (Microsoft.Data.SqlClient.SqlException)
        {
            seeAllRoles = new();   // no RolePageAccess table (alter_26 not run): the team decides
        }
        return users.Where(u => string.Equals(u.RoleName, AppPages.AdminRole, StringComparison.OrdinalIgnoreCase)
                                || seeAllRoles.Contains(u.RoleId) || onTeam.Contains(u.UserId))
                    .Select(u => u.UserId).ToHashSet();
    }

    /// <summary>Forget what was read (after the team or the ticks changed).</summary>
    public void Forget() => _cache.Clear();
}
