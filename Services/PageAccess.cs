using System.Security.Claims;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace ErbWeb.Services;

public enum PageLevel { None = 0, View = 1, Edit = 2 }

/// <summary>What one signed-in user may do on each page of <see cref="AppPages"/>.</summary>
public sealed class PageRights
{
    private readonly IReadOnlyDictionary<string, PageLevel> _levels;
    public bool IsAdmin { get; }

    public PageRights(bool isAdmin, IReadOnlyDictionary<string, PageLevel> levels)
    {
        IsAdmin = isAdmin;
        _levels = levels;
    }

    /// <summary>Nobody signed in: nothing.</summary>
    public static readonly PageRights Nothing = new(false, new Dictionary<string, PageLevel>());

    public PageLevel Level(string page) => IsAdmin ? PageLevel.Edit : _levels.GetValueOrDefault(page, PageLevel.None);
    public bool CanView(string page) => Level(page) >= PageLevel.View;
    public bool CanEdit(string page) => Level(page) == PageLevel.Edit;
}

/// <summary>
/// The ticks of the Roles page (table RolePageAccess, alter_26): reads them, caches them per role for a minute, and saves them.
/// While alter_26 has not run, the default ticks of <see cref="AppPages"/> apply.
/// </summary>
public sealed class PageAccess(IDbContextFactory<ErbDbContext> factory, IMemoryCache cache)
{
    private const string CacheKey = "page-access:all";

    /// <summary>Role name -> page -> level, for every role.</summary>
    private async Task<Dictionary<string, Dictionary<string, PageLevel>>> AllAsync()
    {
        if (cache.TryGetValue(CacheKey, out Dictionary<string, Dictionary<string, PageLevel>>? hit) && hit is not null) return hit;

        Dictionary<string, Dictionary<string, PageLevel>> map;
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var rows = await (from a in db.RolePageAccesses.AsNoTracking()
                              join r in db.Roles.AsNoTracking() on a.RoleId equals r.RoleId
                              select new { r.RoleName, a.PageKey, a.CanEdit }).ToListAsync();
            map = rows.GroupBy(r => r.RoleName, StringComparer.OrdinalIgnoreCase)
                      .ToDictionary(g => g.Key, g => g.ToDictionary(x => x.PageKey, x => x.CanEdit ? PageLevel.Edit : PageLevel.View,
                                                                   StringComparer.OrdinalIgnoreCase),
                                    StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            map = Defaults();   // alter_26 not run yet (or the database is unreachable): the built-in defaults
        }
        cache.Set(CacheKey, map, TimeSpan.FromMinutes(1));
        return map;
    }

    /// <summary>The default ticks, as alter_26 inserts them.</summary>
    public static Dictionary<string, Dictionary<string, PageLevel>> Defaults()
    {
        var map = new Dictionary<string, Dictionary<string, PageLevel>>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in AppPages.All)
        {
            foreach (var role in page.DefaultView) Put(role, page.Key, PageLevel.View);
            foreach (var role in page.DefaultEdit) Put(role, page.Key, page.HasEdit ? PageLevel.Edit : PageLevel.View);
        }
        return map;

        void Put(string role, string key, PageLevel level)
        {
            if (!map.TryGetValue(role, out var pages)) map[role] = pages = new(StringComparer.OrdinalIgnoreCase);
            pages[key] = level;
        }
    }

    public async Task<PageRights> ForRoleAsync(string? roleName)
    {
        if (string.IsNullOrEmpty(roleName)) return PageRights.Nothing;
        if (string.Equals(roleName, AppPages.AdminRole, StringComparison.OrdinalIgnoreCase))
            return new PageRights(true, new Dictionary<string, PageLevel>());
        var all = await AllAsync();
        return new PageRights(false, all.TryGetValue(roleName, out var pages) ? pages : new Dictionary<string, PageLevel>());
    }

    /// <summary>
    /// The level the Roles page stores for a role and a page, or null when it has no row for them (then the caller keeps its
    /// own older rule). The Administrator always has Edit.
    /// </summary>
    public async Task<PageLevel?> StoredLevelAsync(string? roleName, string page)
    {
        if (string.IsNullOrEmpty(roleName)) return PageLevel.None;
        if (string.Equals(roleName, AppPages.AdminRole, StringComparison.OrdinalIgnoreCase)) return PageLevel.Edit;
        var all = await AllAsync();
        return all.TryGetValue(roleName, out var pages) && pages.TryGetValue(page, out var level) ? level : null;
    }

    public Task<PageRights> ForUserAsync(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true ? ForRoleAsync(user.FindFirst(ClaimTypes.Role)?.Value) : Task.FromResult(PageRights.Nothing);

    /// <summary>
    /// For the services' save and delete functions: null when the user's role has Edit on the page, otherwise the refusal.
    /// The buttons are hidden for view-only users; this stops a change that reaches the service another way.
    /// </summary>
    public async Task<Result?> EditBlockedAsync(int userId, string page)
    {
        string? roleName;
        await using (var db = await factory.CreateDbContextAsync())
            roleName = await db.Users.AsNoTracking().Where(u => u.UserId == userId && u.IsActive)
                               .Select(u => u.Role.RoleName).FirstOrDefaultAsync();
        if ((await ForRoleAsync(roleName)).CanEdit(page)) return null;
        var title = AppPages.ByKey.TryGetValue(page, out var info) ? info.Title : page;
        return Result.Fail($"Your role may only view \"{title}\". An administrator can give it Edit on the Roles page.");
    }

    // ------------------------------------------------------------ the Roles page

    /// <summary>The ticks of one role (page -> level), as stored.</summary>
    public async Task<Dictionary<string, PageLevel>> GetRoleAsync(int roleId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.RolePageAccesses.AsNoTracking().Where(a => a.RoleId == roleId)
            .ToDictionaryAsync(a => a.PageKey, a => a.CanEdit ? PageLevel.Edit : PageLevel.View, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Replaces the ticks of one role. The Administrator role always has everything and cannot be changed.</summary>
    public async Task<Result> SaveRoleAsync(int roleId, IReadOnlyDictionary<string, PageLevel> levels)
    {
        await using var db = await factory.CreateDbContextAsync();
        var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.RoleId == roleId);
        if (role is null) return Result.Fail("This role no longer exists.");
        if (string.Equals(role.RoleName, AppPages.AdminRole, StringComparison.OrdinalIgnoreCase))
            return Result.Fail("The Administrator role always has every page.");

        var existing = await db.RolePageAccesses.Where(a => a.RoleId == roleId).ToListAsync();
        db.RolePageAccesses.RemoveRange(existing);
        foreach (var (key, level) in levels)
        {
            if (level == PageLevel.None || !AppPages.ByKey.TryGetValue(key, out var page)) continue;
            db.RolePageAccesses.Add(new RolePageAccess
            {
                RoleId = roleId,
                PageKey = page.Key,
                CanEdit = page.HasEdit && level == PageLevel.Edit
            });
        }
        var result = await db.TrySaveAsync();
        cache.Remove(CacheKey);
        return result;
    }

    public void Forget() => cache.Remove(CacheKey);
}

// ------------------------------------------------------------ authorization: [Authorize(Policy = "Page:projects")]

public sealed class PageRequirement(string page, PageLevel level) : IAuthorizationRequirement
{
    public string Page { get; } = page;
    public PageLevel Level { get; } = level;
}

/// <summary>Passes when the user's role has the page ticked at the level asked for (the Administrator always passes).</summary>
public sealed class PageHandler(PageAccess access) : AuthorizationHandler<PageRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PageRequirement requirement)
    {
        var rights = await access.ForUserAsync(context.User);
        if (rights.Level(requirement.Page) >= requirement.Level) context.Succeed(requirement);
    }
}

/// <summary>Builds the "Page:key" and "PageEdit:key" policies on demand; every other name goes to the normal provider.</summary>
public sealed class PagePolicyProvider(IOptions<AuthorizationOptions> options) : IAuthorizationPolicyProvider
{
    private readonly DefaultAuthorizationPolicyProvider _fallback = new(options);

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        PageLevel? level = policyName.StartsWith(AppPages.Edit, StringComparison.Ordinal) ? PageLevel.Edit
                         : policyName.StartsWith(AppPages.View, StringComparison.Ordinal) ? PageLevel.View
                         : null;
        if (level is null) return _fallback.GetPolicyAsync(policyName);

        var key = policyName[(level == PageLevel.Edit ? AppPages.Edit.Length : AppPages.View.Length)..];
        if (!AppPages.ByKey.ContainsKey(key)) throw new InvalidOperationException($"Unknown page key in policy \"{policyName}\".");
        return Task.FromResult<AuthorizationPolicy?>(new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new PageRequirement(key, level.Value))
            .Build());
    }

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => _fallback.GetDefaultPolicyAsync();
    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => _fallback.GetFallbackPolicyAsync();
}
