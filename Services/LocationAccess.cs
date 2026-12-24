using System.Security.Claims;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Access by location (README, "Access by location"). The location rule comes on top of the role rules.
//
//   View = the user's role sees this kind of document AND its location is theirs, OR they are involved
//          (they made it or asked for it, or it was sent to them for approval).
//   Use  = doing a job on it: only its location counts, not involvement. Roles are checked by the services.
//
// A document without a location counts as the main office's. An unknown or inactive user gets nothing.

/// <summary>What the location rule allows one user, read from the database for every action.</summary>
public sealed record LocationScope(int UserId, bool RuleOn, bool IsAdmin, bool Unlimited, int? LocationId, string RoleName)
{
    /// <summary>The location a limited user works with; matches nothing when they have none.</summary>
    public int Only => LocationId ?? Offices.Nothing;

    public bool Allows(int? locationId) => Unlimited || (locationId is int id && id == LocationId);
}

public static class LocationRules
{
    public const string MainOfficePolicy = "MainOffice";
    public const string AdminRole = "Administrator";
    public const string Refused = "This belongs to another location.";
    public const string NoLocation = "You have no location yet. Ask an administrator to set it on the Users page.";
    public const string MainOfficeOnly = "Only the main office can change this.";

    public static Task<bool> IsOnAsync(ErbDbContext db) => db.AccessSettings.AsNoTracking().AnyAsync(s => s.LocationRuleOn);

    public static async Task<LocationScope> ScopeAsync(ErbDbContext db, int userId)
    {
        var on = await IsOnAsync(db);
        var user = await db.Users.AsNoTracking().Where(u => u.UserId == userId && u.IsActive)
            .Select(u => new { u.LocationId, u.Role.RoleName }).FirstOrDefaultAsync();
        if (user is null) return new LocationScope(userId, on, false, false, null, "");
        var admin = user.RoleName == AdminRole;
        var main = user.LocationId is int id && await db.Locations.AnyAsync(l => l.LocationId == id && l.IsMainOffice);
        return new LocationScope(userId, on, admin, !on || admin || main, user.LocationId, user.RoleName);
    }

    /// <summary>Null when the user may change shared setup and budgets; otherwise the refusal.</summary>
    public static async Task<Result?> SetupBlockedAsync(ErbDbContext db, int userId)
    {
        if ((await ScopeAsync(db, userId)).Unlimited) return null;
        return Result.Fail(MainOfficeOnly);
    }

    /// <summary>
    /// The location to save on a request, order or advance. A limited user's new document gets their location, and an
    /// existing one keeps its own.
    /// </summary>
    public static (int? LocationId, string? Error) ForSave(LocationScope scope, int? requested, bool isNew, int? current)
    {
        if (scope.Unlimited) return (requested, null);
        if (!isNew) return (current, null);
        return scope.LocationId is int own ? (own, null) : (null, NoLocation);
    }

    // ------------------------------------------------------------ one record

    private sealed record Info(int? LocationId, List<int> People, List<(string Kind, int Id)> Routes);

    /// <summary>Where a record belongs and who is involved in it. Null when it does not exist.</summary>
    private static async Task<Info?> LoadAsync(ErbDbContext db, string kind, int id)
    {
        switch (kind)
        {
            case "PR" or "PO":
            {
                var d = await db.PurchaseDocuments.AsNoTracking().Where(x => x.DocumentId == id && x.DocType == kind)
                    .Select(x => new { x.LocationId, x.CreatedById }).FirstOrDefaultAsync();
                return d is null ? null : new Info(d.LocationId, [d.CreatedById], [(kind, id)]);
            }
            case "GR":
            {
                var g = await db.GoodsReceipts.AsNoTracking().Where(x => x.GRId == id)
                    .Select(x => new { x.DocumentId, x.ReceivedById }).FirstOrDefaultAsync();
                if (g is null) return null;
                var d = await db.PurchaseDocuments.AsNoTracking().Where(x => x.DocumentId == g.DocumentId)
                    .Select(x => new { x.LocationId, x.CreatedById, x.DocType }).FirstOrDefaultAsync();
                return d is null ? null : new Info(d.LocationId, [g.ReceivedById, d.CreatedById], [(d.DocType.Trim(), g.DocumentId)]);
            }
            case "PV":
            {
                var v = await db.PaymentVouchers.AsNoTracking().Where(x => x.PVId == id)
                    .Select(x => new { x.DocumentId, x.AdvanceId, x.PreparedById, x.LocationId, x.PayeeUserId }).FirstOrDefaultAsync();
                if (v is null) return null;
                int? location = null;
                var people = new List<int> { v.PreparedById };
                if (v.DocumentId is null && v.AdvanceId is null)
                {
                    // a direct voucher has its own office; an employee it pays may see it
                    location = v.LocationId;
                    if (v.PayeeUserId is int payee) people.Add(payee);
                }
                else if (v.DocumentId is int docId)
                    location = await db.PurchaseDocuments.AsNoTracking().Where(x => x.DocumentId == docId).Select(x => x.LocationId).FirstOrDefaultAsync();
                else if (v.AdvanceId is int advanceId
                         && await db.Advances.AsNoTracking().Where(x => x.AdvanceId == advanceId)
                             .Select(x => new { x.LocationId, x.RequesterId }).FirstOrDefaultAsync() is { } advance)
                {
                    location = advance.LocationId;
                    people.Add(advance.RequesterId);
                }
                return new Info(location, people, [("PV", id)]);
            }
            case "AD":
            {
                var a = await db.Advances.AsNoTracking().Where(x => x.AdvanceId == id)
                    .Select(x => new { x.LocationId, x.RequesterId }).FirstOrDefaultAsync();
                return a is null ? null : new Info(a.LocationId, [a.RequesterId], [("AD", id)]);
            }
            case "SE":
            {
                var s = await (from x in db.AdvanceSettlements.AsNoTracking()
                               join a in db.Advances.AsNoTracking() on x.AdvanceId equals a.AdvanceId
                               where x.SettlementId == id
                               select new { a.LocationId, a.RequesterId, x.CreatedById }).FirstOrDefaultAsync();
                return s is null ? null : new Info(s.LocationId, [s.CreatedById, s.RequesterId], [("SE", id)]);
            }
            case "SI":
            {
                var s = await db.StockIssues.AsNoTracking().Where(x => x.IssueId == id)
                    .Select(x => new { x.LocationId, x.RequestedById }).FirstOrDefaultAsync();
                return s is null ? null : new Info(s.LocationId, [s.RequestedById], [("SI", id)]);
            }
            case "FA":
            {
                var f = await db.FixedAssets.AsNoTracking().Where(x => x.AssetId == id)
                    .Select(x => new { x.LocationId }).FirstOrDefaultAsync();
                return f is null ? null : new Info(f.LocationId, [], []);
            }
            default:
                return null;
        }
    }

    public static async Task<int?> LocationOfAsync(ErbDbContext db, string kind, int id) => (await LoadAsync(db, kind, id))?.LocationId;

    /// <summary>The roles that see every record of a kind (README, "Who can do what").</summary>
    private static bool RoleSees(string kind, string role) => kind switch
    {
        "PR" or "PO" or "GR" or "FA" => role.Length > 0,
        "PV" => role is AdminRole or "Finance Officer" or "Procurement Officer",
        "AD" or "SE" => role is AdminRole or "Finance Officer",
        "SI" => role is AdminRole or "Store Keeper" or "Project Manager" or "Admin Manager",
        _ => false
    };

    public static async Task<bool> CanViewAsync(ErbDbContext db, string kind, int id, int userId)
    {
        var scope = await ScopeAsync(db, userId);
        if (scope.RoleName.Length == 0) return false;   // unknown or inactive
        if (await LoadAsync(db, kind, id) is not { } info) return false;
        if (RoleSees(kind, scope.RoleName) && scope.Allows(info.LocationId)) return true;
        if (info.People.Contains(userId)) return true;
        foreach (var (routeKind, routeId) in info.Routes)
            if (await Routed(db, routeKind, userId).AnyAsync(d => d == routeId)) return true;
        return false;
    }

    public static async Task<bool> CanUseAsync(ErbDbContext db, string kind, int id, int userId)
    {
        var scope = await ScopeAsync(db, userId);
        return await LoadAsync(db, kind, id) is { } info && scope.Allows(info.LocationId);
    }

    // ------------------------------------------------------------ lists (on top of each service's role filter)

    /// <summary>Ids of the documents of one kind that were ever sent to the user.</summary>
    public static IQueryable<int> Routed(ErbDbContext db, string kind, int userId) =>
        from t in db.WorkflowTasks
        join w in db.WorkflowInstances on t.InstanceId equals w.InstanceId
        where w.DocType == kind && t.AssignedToId == userId
        select w.DocumentId;

    public static IQueryable<PurchaseDocument> InScope(this IQueryable<PurchaseDocument> query, ErbDbContext db, LocationScope scope, string kind)
    {
        if (scope.Unlimited) return query;
        int only = scope.Only, uid = scope.UserId;
        var routed = Routed(db, kind, uid);
        return query.Where(d => d.LocationId == only || d.CreatedById == uid || routed.Contains(d.DocumentId));
    }

    public static IQueryable<GoodsReceipt> InScope(this IQueryable<GoodsReceipt> query, ErbDbContext db, LocationScope scope)
    {
        if (scope.Unlimited) return query;
        int only = scope.Only, uid = scope.UserId;
        var orders = Routed(db, "PO", uid);
        var requests = Routed(db, "PR", uid);
        return query.Where(g => g.ReceivedById == uid || orders.Contains(g.DocumentId) || requests.Contains(g.DocumentId)
            || db.PurchaseDocuments.Any(d => d.DocumentId == g.DocumentId && (d.LocationId == only || d.CreatedById == uid)));
    }

    public static IQueryable<PaymentVoucher> InScope(this IQueryable<PaymentVoucher> query, ErbDbContext db, LocationScope scope)
    {
        if (scope.Unlimited) return query;
        int only = scope.Only, uid = scope.UserId;
        var routed = Routed(db, "PV", uid);
        return query.Where(v => v.PreparedById == uid || routed.Contains(v.PVId)
            || v.LocationId == only || v.PayeeUserId == uid
            || db.PurchaseDocuments.Any(d => d.DocumentId == v.DocumentId && d.LocationId == only)
            || db.Advances.Any(a => a.AdvanceId == v.AdvanceId && (a.LocationId == only || a.RequesterId == uid)));
    }

    public static IQueryable<Advance> InScope(this IQueryable<Advance> query, ErbDbContext db, LocationScope scope)
    {
        if (scope.Unlimited) return query;
        int only = scope.Only, uid = scope.UserId;
        var routed = Routed(db, "AD", uid);
        return query.Where(a => a.LocationId == only || a.RequesterId == uid || routed.Contains(a.AdvanceId));
    }

    public static IQueryable<AdvanceSettlement> InScope(this IQueryable<AdvanceSettlement> query, ErbDbContext db, LocationScope scope)
    {
        if (scope.Unlimited) return query;
        int only = scope.Only, uid = scope.UserId;
        var routed = Routed(db, "SE", uid);
        return query.Where(s => s.CreatedById == uid || routed.Contains(s.SettlementId)
            || db.Advances.Any(a => a.AdvanceId == s.AdvanceId && a.LocationId == only));
    }

    public static IQueryable<StockIssue> InScope(this IQueryable<StockIssue> query, ErbDbContext db, LocationScope scope)
    {
        if (scope.Unlimited) return query;
        int only = scope.Only, uid = scope.UserId;
        var routed = Routed(db, "SI", uid);
        return query.Where(s => s.LocationId == only || s.RequestedById == uid || routed.Contains(s.IssueId));
    }

    /// <summary>With the rule on, approvers work at the document's location or a main office, or are administrators.</summary>
    public static async Task<List<PersonOption>> ApproversAtAsync(ErbDbContext db, List<PersonOption> people, int? locationId)
    {
        if (people.Count == 0 || !await IsOnAsync(db)) return people;
        var ids = people.Select(p => p.UserId).ToList();
        var main = await Offices.MainIdsAsync(db);
        var places = await db.Users.AsNoTracking().Where(u => ids.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.LocationId);
        return people.Where(p => p.RoleName == AdminRole
            || (places.GetValueOrDefault(p.UserId) is int at && (at == locationId || main.Contains(at)))).ToList();
    }
}

/// <summary>The location rules for pages.</summary>
public sealed class LocationAccess(IDbContextFactory<ErbDbContext> factory)
{
    public async Task<LocationScope> ScopeAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await LocationRules.ScopeAsync(db, userId);
    }
}

public sealed class MainOfficeRequirement : IAuthorizationRequirement;

/// <summary>Passes everyone the location rule does not limit.</summary>
public sealed class MainOfficeHandler(LocationAccess access) : AuthorizationHandler<MainOfficeRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, MainOfficeRequirement requirement)
    {
        if (int.TryParse(context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId)
            && (await access.ScopeAsync(userId)).Unlimited)
            context.Succeed(requirement);
    }
}
