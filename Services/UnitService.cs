using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// ---------------------------------------------------------------- models

/// <summary>A unit with the number of records that use it.</summary>
public sealed record UnitRow(UnitOfMeasure Unit, int Uses);

/// <summary>A unit name typed before the list existed, and how many records still carry it unlinked.</summary>
public sealed record UnmatchedUnit(string Text, int Items, int StockItems)
{
    public int Total => Items + StockItems;
}

// ---------------------------------------------------------------- rules

/// <summary>Which unit a saved row gets.</summary>
public static class UnitRules
{
    public readonly record struct Choice(int? UnitId, string? Text, string? Error);

    private static Choice Fail(string error) => new(null, null, error);

    /// <summary>
    /// The unit chosen for a row.
    /// An order item taken from a request keeps the request's unit.
    /// A row that keeps its unit also keeps the saved text (which may be an old spelling linked to the unit).
    /// A newly chosen unit must be active.
    /// </summary>
    /// <param name="requestedName">Used only when there is no id: the name of an active unit (the sample data tools).</param>
    public static Choice Resolve(IReadOnlyCollection<UnitOfMeasure> units, int? requestedId, string? requestedName,
                                 int? keptId, string? keptText, int? sourceId = null, string? sourceText = null)
    {
        if (sourceId is int fromRequest)
            return new Choice(fromRequest, sourceText ?? units.FirstOrDefault(u => u.UnitId == fromRequest)?.UnitName, null);

        var unit = requestedId is int id
            ? units.FirstOrDefault(u => u.UnitId == id)
            : units.FirstOrDefault(u => u.IsActive && string.Equals(u.UnitName, requestedName?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (unit is null) return Fail("choose a unit from the list.");
        if (unit.UnitId == keptId) return new Choice(unit.UnitId, keptText ?? unit.UnitName, null);
        if (!unit.IsActive) return Fail($"the unit \"{unit.UnitName}\" is inactive. Choose another one.");
        return new Choice(unit.UnitId, unit.UnitName, null);
    }
}

// ---------------------------------------------------------------- database

/// <summary>
/// The list of units. Only an administrator changes it. A unit in use cannot be renamed or deleted (so saved documents
/// do not change); it can be made inactive, which stops it being chosen for new rows.
/// </summary>
public sealed class UnitService(IDbContextFactory<ErbDbContext> factory)
{
    public const int MaxNameLength = 30;
    private const string NotAllowed = "Only an administrator can change the units.";

    public async Task<List<UnitOfMeasure>> GetAllAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Units.AsNoTracking().OrderBy(u => u.UnitName).ToListAsync();
    }

    public async Task<List<UnitRow>> GetRowsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var units = await db.Units.AsNoTracking().OrderBy(u => u.UnitName).ToListAsync();
        var items = await db.PurchaseDocumentItems.Where(i => i.UnitId != null)
            .GroupBy(i => i.UnitId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        var settlements = await db.AdvanceSettlementLines.Where(l => l.UnitId != null)
            .GroupBy(l => l.UnitId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        var stock = await db.StockItems.Where(s => s.UnitId != null)
            .GroupBy(s => s.UnitId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        var uses = items.Concat(settlements).Concat(stock).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Sum(x => x.Count));
        return units.Select(u => new UnitRow(u, uses.GetValueOrDefault(u.UnitId))).ToList();
    }

    private static async Task<bool> IsUsedAsync(ErbDbContext db, int unitId) =>
        await db.PurchaseDocumentItems.AnyAsync(i => i.UnitId == unitId)
        || await db.AdvanceSettlementLines.AnyAsync(l => l.UnitId == unitId)
        || await db.StockItems.AnyAsync(s => s.UnitId == unitId);

    public async Task<Result> SaveAsync(UnitOfMeasure e, Actor actor)
    {
        if (!actor.IsAdmin) return Result.Fail(NotAllowed);
        var name = (e.UnitName ?? "").Trim();
        if (name == "") return Result.Fail("Enter the unit name.");
        if (name.Length > MaxNameLength) return Result.Fail($"The unit name can have at most {MaxNameLength} characters.");

        await using var db = await factory.CreateDbContextAsync();
        // the database does not tell upper and lower case apart, so neither does this check
        if (await db.Units.AnyAsync(u => u.UnitName == name && u.UnitId != e.UnitId))
            return Result.Fail($"The unit \"{name}\" is already on the list.");

        if (e.UnitId == 0)
            db.Units.Add(new UnitOfMeasure { UnitName = name, IsActive = e.IsActive });
        else
        {
            var row = await db.Units.FirstOrDefaultAsync(u => u.UnitId == e.UnitId);
            if (row is null) return Result.Fail("This unit no longer exists.");
            db.Entry(row).Property(u => u.RowVersion).OriginalValue = e.RowVersion;
            if (row.UnitName != name && await IsUsedAsync(db, row.UnitId))
                return Result.Fail("This unit is in use, so it cannot be renamed. Add a new unit and make this one inactive.");
            row.UnitName = name;
            row.IsActive = e.IsActive;
        }
        return await db.TrySaveAsync();
    }

    public async Task<Result> DeleteAsync(int unitId, Actor actor)
    {
        if (!actor.IsAdmin) return Result.Fail(NotAllowed);
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.Units.FirstOrDefaultAsync(u => u.UnitId == unitId);
        if (row is null) return Result.Success();
        if (await IsUsedAsync(db, unitId)) return Result.Fail("This unit is in use, so it cannot be deleted. Make it inactive instead.");
        db.Units.Remove(row);
        return await db.TrySaveAsync();
    }

    // ============================================================ Old unit names

    public async Task<List<UnmatchedUnit>> GetUnmatchedAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var items = await db.PurchaseDocumentItems.Where(i => i.UnitId == null && i.Unit != null)
            .GroupBy(i => i.Unit!).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        var stock = await db.StockItems.Where(s => s.UnitId == null)
            .GroupBy(s => s.Unit).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();

        return items.Select(x => (Text: x.Key.Trim(), Items: x.Count, Stock: 0))
            .Concat(stock.Select(x => (Text: x.Key.Trim(), Items: 0, Stock: x.Count)))
            .Where(x => x.Text != "")
            .GroupBy(x => x.Text, StringComparer.OrdinalIgnoreCase)
            .Select(g => new UnmatchedUnit(g.Key, g.Sum(x => x.Items), g.Sum(x => x.Stock)))
            .OrderBy(u => u.Text, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Links every unlinked record with this unit name to a unit. The saved text is not changed.</summary>
    public async Task<Result> LinkAsync(string text, int unitId, Actor actor)
    {
        if (!actor.IsAdmin) return Result.Fail(NotAllowed);
        var name = text.Trim();
        if (name == "") return Result.Fail("There is no unit name to link.");

        await using var db = await factory.CreateDbContextAsync();
        if (!await db.Units.AnyAsync(u => u.UnitId == unitId)) return Result.Fail("Choose the unit.");
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.PurchaseDocumentItems.Where(i => i.UnitId == null && i.Unit != null && i.Unit.Trim() == name)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.UnitId, unitId));
        await db.StockItems.Where(s => s.UnitId == null && s.Unit.Trim() == name)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.UnitId, unitId));
        await tx.CommitAsync();
        return Result.Success();
    }
}
