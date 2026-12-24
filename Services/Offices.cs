using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Offices on journal lines, and whose cash was used.
//
//   - Every journal line has an office. Blank means the main office.
//   - The books are one set, kept by the main office. Branch finance officers only read their own office's lines.
//   - A branch cash box is a cash account linked to the branch in Accounting settings (one per currency).
//     The main office's cash is the Cash row with no office. A branch never falls back to the main office's cash.

/// <summary>An office in a list. Id is <see cref="Offices.AllOffices"/>, <see cref="Offices.MainOffice"/> or a location id.</summary>
public sealed record OfficeOption(int Id, string Name);

/// <summary>The office an office report shows to a user.</summary>
/// <param name="Allowed">The user's role may read office reports.</param>
/// <param name="Office">All offices, the main office, a location id, or <see cref="Offices.Nothing"/>.</param>
/// <param name="Fixed">The user is limited to this office and sees posted entries only.</param>
public sealed record OfficeView(bool Allowed, int Office, bool Fixed, string Name);

public static class Offices
{
    public const int AllOffices = 0;
    /// <summary>Matches no line.</summary>
    public const int Nothing = -1;
    public const int MainOffice = -2;
    public const string MainName = "Main office";
    public static readonly string[] ReportRoles = [LocationRules.AdminRole, "Finance Officer"];

    public static async Task<List<int>> MainIdsAsync(ErbDbContext db) =>
        await db.Locations.AsNoTracking().Where(l => l.IsMainOffice).Select(l => l.LocationId).ToListAsync();

    public static async Task<Dictionary<int, string>> NamesAsync(ErbDbContext db) =>
        await db.Locations.AsNoTracking().ToDictionaryAsync(l => l.LocationId, l => l.LocationName);

    /// <summary>How an office is saved: a location id for a branch, blank for the main office.</summary>
    public static int? Stored(int? locationId, ICollection<int> mainIds) =>
        locationId is int id && id > 0 && !mainIds.Contains(id) ? id : null;

    public static string NameOf(int? locationId, IReadOnlyDictionary<int, string> names, ICollection<int> mainIds) =>
        Stored(locationId, mainIds) is int id ? names.GetValueOrDefault(id, "Unknown office") : MainName;

    /// <summary>The locations that are not the main office.</summary>
    public static async Task<List<OfficeOption>> BranchesAsync(ErbDbContext db) =>
        (await db.Locations.AsNoTracking().Where(l => !l.IsMainOffice).OrderBy(l => l.LocationName)
            .Select(l => new { l.LocationId, l.LocationName }).ToListAsync())
        .Select(l => new OfficeOption(l.LocationId, l.LocationName)).ToList();

    /// <summary>
    /// Which office the user's reports show. Only finance officers and administrators read them. A user limited to a
    /// location always gets that location, whatever was asked for.
    /// </summary>
    public static async Task<OfficeView> ViewAsync(ErbDbContext db, int userId, int requested)
    {
        var scope = await LocationRules.ScopeAsync(db, userId);
        if (!ReportRoles.Contains(scope.RoleName)) return new OfficeView(false, Nothing, true, "");
        var names = await NamesAsync(db);
        if (!scope.Unlimited)
            return new OfficeView(true, scope.Only, true, names.GetValueOrDefault(scope.Only, "your office"));
        var name = requested == AllOffices ? "All offices" : requested == MainOffice ? MainName : names.GetValueOrDefault(requested, "");
        return new OfficeView(true, requested, false, name);
    }

    /// <summary>The journal lines of one office. The main office also owns the lines with no office.</summary>
    public static IQueryable<JournalEntryLine> ForOffice(this IQueryable<JournalEntryLine> lines, int office, List<int> mainIds) =>
        office switch
        {
            AllOffices => lines,
            MainOffice => lines.Where(l => l.LocationId == null || mainIds.Contains(l.LocationId.Value)),
            _ => lines.Where(l => l.LocationId == office)
        };
}

/// <summary>Whose cash can be chosen for a payment or a refund in one currency.</summary>
public sealed record CashChoices(List<OfficeOption> Options, int Default, bool Fixed);

/// <summary>Which account a payment or a refund goes through.</summary>
public static class CashBoxes
{
    public const string Method = "Cash";
    public const string NotYours = "You can only use your own office's cash.";

    /// <summary>
    /// The account of a payment method and currency. Cash uses the cash box of the office (blank = main office);
    /// bank transfer, cheque and mobile money use the shared account.
    /// </summary>
    public static async Task<PaymentAccount?> AccountAsync(ErbDbContext db, string method, string currency, int? cashLocationId)
    {
        var office = method == Method ? cashLocationId : null;
        var query = db.PaymentAccounts.AsNoTracking().Where(a => a.PaymentMethod == method && a.Currency == currency);
        query = office is int id ? query.Where(a => a.LocationId == id) : query.Where(a => a.LocationId == null);
        return await query.FirstOrDefaultAsync();
    }

    public static async Task<string> MissingAsync(ErbDbContext db, string method, string currency, int? cashLocationId)
    {
        if (method == Method && cashLocationId is int id)
        {
            var name = await db.Locations.AsNoTracking().Where(l => l.LocationId == id).Select(l => l.LocationName).FirstOrDefaultAsync();
            return $"No cash account is set for {name} in {currency}. The main office adds it under Accounting settings.";
        }
        return $"No cash or bank account is set for {method} in {currency}. Add it under Accounting settings first.";
    }

    /// <summary>
    /// Checks a payment or refund and gives the cash office to save with it (blank = main office, and always blank
    /// when it is not cash). A user limited to a location uses that location's cash only.
    /// </summary>
    public static async Task<(int? CashLocationId, string? Error)> ResolveAsync(ErbDbContext db, int userId, string method,
                                                                              string currency, int? requested)
    {
        int? office = null;
        if (method == Method)
        {
            var scope = await LocationRules.ScopeAsync(db, userId);
            office = Offices.Stored(requested, await Offices.MainIdsAsync(db));
            if (!scope.Unlimited && (scope.LocationId is null || office != scope.LocationId))
                return (null, scope.LocationId is null ? LocationRules.NoLocation : NotYours);
        }
        return await AccountAsync(db, method, currency, office) is null
            ? (null, await MissingAsync(db, method, currency, office))
            : (office, null);
    }

    /// <summary>
    /// The choices for "whose cash". The default is the user's own office. Without a location limit, a branch user
    /// whose office has no cash box in the currency starts at the main office.
    /// </summary>
    public static async Task<CashChoices> ChoicesAsync(ErbDbContext db, int userId, string currency)
    {
        var scope = await LocationRules.ScopeAsync(db, userId);
        var names = await Offices.NamesAsync(db);
        var own = Offices.Stored(scope.LocationId, await Offices.MainIdsAsync(db));
        if (!scope.Unlimited)
        {
            var only = new List<OfficeOption>();
            if (own is int mine) only.Add(new OfficeOption(mine, names.GetValueOrDefault(mine, "")));
            return new CashChoices(only, own ?? Offices.Nothing, true);
        }
        var boxes = await db.PaymentAccounts.AsNoTracking()
            .Where(a => a.PaymentMethod == Method && a.Currency == currency && a.LocationId != null)
            .Select(a => a.LocationId!.Value).ToListAsync();
        var list = new List<OfficeOption> { new(Offices.MainOffice, Offices.MainName) };
        list.AddRange(boxes.Select(id => new OfficeOption(id, names.GetValueOrDefault(id, ""))).OrderBy(o => o.Name));
        return new CashChoices(list, own is int o && boxes.Contains(o) ? o : Offices.MainOffice, false);
    }
}
