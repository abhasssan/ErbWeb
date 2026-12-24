using System.Globalization;
using System.Text;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// ---------------------------------------------------------------- models

public static class StockCategories
{
    public const string Drug = "Drug";
    public const string NonMedical = "NonMedical";
    public static readonly string[] All = [Drug, NonMedical];
    public static string Name(string c) => c == Drug ? "Drug" : "Non-medical";
}

/// <summary>Who is acting on the stock. Store keepers (and administrators) receive, adjust and hand out items.</summary>
public readonly record struct StockActor(int UserId, bool IsAdmin, bool IsStoreKeeper, bool IsManager)
{
    public bool CanManageStock => IsAdmin || IsStoreKeeper;
    /// <summary>Sees every issue request and the stock reports.</summary>
    public bool SeesAll => IsAdmin || IsStoreKeeper || IsManager;
}

public sealed class StockReceiptLineEdit
{
    public int? StockItemId { get; set; }
    public string? BatchNumber { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public decimal Quantity { get; set; }
}

public sealed class StockReceiptEdit
{
    public int? LocationId { get; set; }
    public DateOnly MovementDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public List<StockReceiptLineEdit> Lines { get; set; } = [new()];
}

public sealed class StockAdjustEdit
{
    public int? StockItemId { get; set; }
    public int? LocationId { get; set; }
    public string? BatchNumber { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    /// <summary>Positive adds to the store, negative takes out (damaged, expired, count correction).</summary>
    public decimal Quantity { get; set; }
    public DateOnly MovementDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string? Reason { get; set; }
}

/// <summary>Stock on hand of one batch of one item in one store.</summary>
public sealed class StockBatchRow
{
    public int StockItemId { get; set; }
    public string ItemCode { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Category { get; set; } = "";
    public string Unit { get; set; } = "";
    public int LocationId { get; set; }
    public string Location { get; set; } = "";
    public string? BatchNumber { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public decimal Quantity { get; set; }
    public bool IsExpired(DateOnly today) => ExpiryDate is DateOnly e && e < today;
}

/// <summary>Stock on hand of one item (all batches), in one store or in all stores.</summary>
public sealed class StockItemBalance
{
    public StockItem Item { get; set; } = null!;
    public decimal OnHand { get; set; }
    public decimal Usable { get; set; }
    public decimal Expired { get; set; }
    public DateOnly? NextExpiry { get; set; }
    public bool IsLow => Item.IsActive && Usable <= Item.ReorderLevel;
}

public sealed class StockIssueLineEdit
{
    public int IssueLineId { get; set; }
    public int? StockItemId { get; set; }
    public decimal Quantity { get; set; }
    public decimal? IssuedQuantity { get; set; }
    public string? Notes { get; set; }
}

public sealed class StockIssueEdit
{
    public int IssueId { get; set; }
    public int? LocationId { get; set; }
    public int? ProjectId { get; set; }
    public DateOnly RequestDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string Purpose { get; set; } = "";
    public string Priority { get; set; } = "Normal";
    public List<StockIssueLineEdit> Lines { get; set; } = [new()];
    public byte[]? RowVersion { get; set; }
}

public sealed class StockIssueListRow
{
    public int IssueId { get; set; }
    public string IssueNumber { get; set; } = "";
    public DateOnly RequestDate { get; set; }
    public string Requester { get; set; } = "";
    public string Store { get; set; } = "";
    public string? Project { get; set; }
    public int LineCount { get; set; }
    public string Priority { get; set; } = "";
    public string Status { get; set; } = "";
    public string? Holder { get; set; }
}

public sealed class StockIssueLineView
{
    public int IssueLineId { get; set; }
    public int LineNumber { get; set; }
    public int StockItemId { get; set; }
    public string ItemCode { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal? IssuedQuantity { get; set; }
    public string? Notes { get; set; }
    /// <summary>Usable (not expired) stock of the item in the issue's store right now.</summary>
    public decimal Available { get; set; }
    /// <summary>The batches handed out, once issued: "B123 (exp 2027-01-31): 20".</summary>
    public List<string> Batches { get; set; } = new();
}

public sealed class StockIssueDetail
{
    public StockIssue Issue { get; set; } = null!;
    public string Requester { get; set; } = "";
    public string Store { get; set; } = "";
    public string? Project { get; set; }
    public string? Holder { get; set; }
    public string? IssuedBy { get; set; }
    public List<StockIssueLineView> Lines { get; set; } = new();
    public int? PendingTaskId { get; set; }
    public int? PendingAssigneeId { get; set; }

    public bool Editable { get; set; }
    public bool CanSubmit { get; set; }
    public bool CanDelete { get; set; }
    public bool CanCancel { get; set; }
    /// <summary>Approved, and the viewer is a store keeper other than the requester.</summary>
    public bool CanIssue { get; set; }
}

public sealed record StockReportFilter(DateOnly From, DateOnly To, int? LocationId, string? Category, int? StockItemId, int ExpiryDays = 90);

public sealed class StockSummaryRow
{
    public int StockItemId { get; set; }
    public string ItemCode { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Category { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal Opening { get; set; }
    public decimal Received { get; set; }
    public decimal Issued { get; set; }
    public decimal Adjusted { get; set; }
    public decimal Closing => Opening + Received - Issued + Adjusted;
    public decimal ReorderLevel { get; set; }
}

public sealed class StockCardRow
{
    public int MovementId { get; set; }
    public DateOnly Date { get; set; }
    public string ItemCode { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Location { get; set; } = "";
    public string Type { get; set; } = "";
    public string? BatchNumber { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public decimal Quantity { get; set; }
    /// <summary>Running balance of the item (in the chosen store, or all stores); only when one item is chosen.</summary>
    public decimal? Balance { get; set; }
    public string? Reference { get; set; }
    public int? IssueId { get; set; }
    public string? Notes { get; set; }
    public string By { get; set; } = "";
}

public sealed class StockByProjectRow
{
    public string Project { get; set; } = "";
    public string ItemCode { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal Issued { get; set; }
    public int Issues { get; set; }
}

public sealed class StockReport
{
    public List<StockSummaryRow> Summary { get; set; } = new();
    public List<StockCardRow> Card { get; set; } = new();
    public List<StockBatchRow> Expiring { get; set; } = new();
    public List<StockItemBalance> Low { get; set; } = new();
    public List<StockByProjectRow> ByProject { get; set; } = new();
}

/// <summary>
/// Simple stock management for drugs and non-medical items.
///   - Store keepers keep the item list, receive stock and make adjustments (with a reason).
///   - Anyone can ask for items from a store (stock issue, workflow type SI). A Project Manager approves it in the inbox.
///   - After approval a store keeper hands the items out: drugs leave the earliest-expiring batch first and expired
///     batches are never handed out.
/// Stock on hand is the sum of StockMovements. Every change takes an application lock, so two people cannot hand out
/// the same stock at the same time.
/// </summary>
public sealed class StockService(IDbContextFactory<ErbDbContext> factory, WorkflowService workflow, PageAccess pages)
{
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private static Task LockStockAsync(ErbDbContext db) =>
        db.Database.ExecuteSqlRawAsync("EXEC sp_getapplock @Resource = N'ErbStock', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000");

    /// <summary>The store to read: a limited user always gets their own, whatever was asked for.</summary>
    private static async Task<int?> StoreAsync(ErbDbContext db, int? requested, int userId)
    {
        var scope = await LocationRules.ScopeAsync(db, userId);
        return scope.Unlimited ? requested : scope.Only;
    }

    private static bool ValidQuantity(decimal q) => Math.Round(q, 3) == q && Math.Abs(q) <= 999_999_999m;

    // ============================================================ Items

    public async Task<List<StockItem>> GetItemsAsync(bool activeOnly = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var query = db.StockItems.AsNoTracking();
        if (activeOnly) query = query.Where(i => i.IsActive);
        return await query.OrderBy(i => i.Category).ThenBy(i => i.ItemName).ToListAsync();
    }

    public async Task<Result> SaveItemAsync(StockItem e, StockActor actor)
    {
        if (await pages.EditBlockedAsync(actor.UserId, AppPages.StockItems) is { } denied) return denied;
        var code = Clean(e.ItemCode);
        var name = Clean(e.ItemName);
        if (code is null || code.Length > 30) return Result.Fail("Enter an item code (at most 30 characters).");
        if (name is null || name.Length > 200) return Result.Fail("Enter the item name (at most 200 characters).");
        if (!StockCategories.All.Contains(e.Category)) return Result.Fail("Choose Drug or Non-medical.");
        if (e.ReorderLevel < 0 || !ValidQuantity(e.ReorderLevel)) return Result.Fail("The reorder level must be zero or more, with at most 3 decimals.");
        if (e.Notes?.Length > 500) return Result.Fail("The notes are too long (at most 500 characters).");

        await using var db = await factory.CreateDbContextAsync();
        StockItem row;
        if (e.StockItemId == 0)
        {
            row = new StockItem();
            db.StockItems.Add(row);
        }
        else
        {
            row = await db.StockItems.FirstOrDefaultAsync(i => i.StockItemId == e.StockItemId) ?? new StockItem();
            if (row.StockItemId == 0) return Result.Fail("This item no longer exists.");
            if (row.Category != e.Category && await db.StockMovements.AnyAsync(m => m.StockItemId == row.StockItemId))
                return Result.Fail("The item already has stock movements, so its category cannot change.");
            db.Entry(row).Property(i => i.RowVersion).OriginalValue = e.RowVersion;
        }
        // a chosen unit, or (the sample data tools) the name of an active unit
        var units = await db.Units.AsNoTracking().ToListAsync();
        var unit = UnitRules.Resolve(units, e.UnitId, e.Unit, row.UnitId, row.Unit);
        if (unit.Error is not null) return Result.Fail("Unit: " + unit.Error);

        row.ItemCode = code;
        row.ItemName = name;
        row.UnitId = unit.UnitId;
        row.Unit = unit.Text!;
        row.Category = e.Category;
        row.ReorderLevel = e.ReorderLevel;
        row.IsActive = e.IsActive;
        row.Notes = Clean(e.Notes);
        return await db.TrySaveAsync();
    }

    public async Task<Result> DeleteItemAsync(int id, StockActor actor)
    {
        if (await pages.EditBlockedAsync(actor.UserId, AppPages.StockItems) is { } denied) return denied;
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.StockItems.FirstOrDefaultAsync(i => i.StockItemId == id);
        if (row is null) return Result.Success();
        if (await db.StockMovements.AnyAsync(m => m.StockItemId == id) || await db.StockIssueLines.AnyAsync(l => l.StockItemId == id))
            return Result.Fail("This item has been used, so it cannot be deleted. Mark it inactive instead.");
        db.StockItems.Remove(row);
        return await db.TrySaveAsync();
    }

    // ============================================================ Stock on hand

    /// <summary>Stock on hand by batch (only batches with stock), optionally for one store / item.</summary>
    public async Task<List<StockBatchRow>> GetBatchesAsync(int userId, int? locationId = null, int? stockItemId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await BatchesAsync(db, await StoreAsync(db, locationId, userId), stockItemId);
    }

    private static async Task<List<StockBatchRow>> BatchesAsync(ErbDbContext db, int? locationId, int? stockItemId, DateOnly? asOf = null)
    {
        var moves = db.StockMovements.AsNoTracking();
        if (locationId is int l) moves = moves.Where(m => m.LocationId == l);
        if (stockItemId is int i) moves = moves.Where(m => m.StockItemId == i);
        if (asOf is DateOnly d) moves = moves.Where(m => m.MovementDate <= d);
        var grouped = await moves
            .GroupBy(m => new { m.StockItemId, m.LocationId, m.BatchNumber })
            .Select(g => new { g.Key.StockItemId, g.Key.LocationId, g.Key.BatchNumber, Expiry = g.Max(m => m.ExpiryDate), Qty = g.Sum(m => m.Quantity) })
            .Where(g => g.Qty != 0)
            .ToListAsync();

        var items = await db.StockItems.AsNoTracking().ToDictionaryAsync(x => x.StockItemId);
        var locations = await db.Locations.AsNoTracking().ToDictionaryAsync(x => x.LocationId, x => x.LocationName);
        return grouped.Select(g =>
        {
            var item = items[g.StockItemId];
            return new StockBatchRow
            {
                StockItemId = g.StockItemId, ItemCode = item.ItemCode, ItemName = item.ItemName, Category = item.Category, Unit = item.Unit,
                LocationId = g.LocationId, Location = locations.GetValueOrDefault(g.LocationId, ""),
                BatchNumber = g.BatchNumber, ExpiryDate = g.Expiry, Quantity = g.Qty
            };
        }).OrderBy(r => r.ItemName).ThenBy(r => r.Location).ThenBy(r => r.ExpiryDate ?? DateOnly.MaxValue).ThenBy(r => r.BatchNumber).ToList();
    }

    /// <summary>Stock on hand per item: every active item (and inactive ones that still have stock).</summary>
    public async Task<List<StockItemBalance>> GetBalancesAsync(int? locationId, string? category, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await BalancesAsync(db, await StoreAsync(db, locationId, userId), category);
    }

    private static async Task<List<StockItemBalance>> BalancesAsync(ErbDbContext db, int? locationId, string? category)
    {
        var today = Today;
        var batches = await BatchesAsync(db, locationId, null);
        var byItem = batches.ToLookup(b => b.StockItemId);
        var items = await db.StockItems.AsNoTracking().ToListAsync();
        return items
            .Where(i => category is null || i.Category == category)
            .Select(i =>
            {
                var rows = byItem[i.StockItemId].ToList();
                return new StockItemBalance
                {
                    Item = i,
                    OnHand = rows.Sum(r => r.Quantity),
                    Expired = rows.Where(r => r.IsExpired(today)).Sum(r => r.Quantity),
                    Usable = rows.Where(r => !r.IsExpired(today)).Sum(r => r.Quantity),
                    NextExpiry = rows.Where(r => !r.IsExpired(today) && r.Quantity > 0).Select(r => r.ExpiryDate).Where(e => e != null).Min()
                };
            })
            .Where(b => b.Item.IsActive || b.OnHand != 0)
            .OrderBy(b => b.Item.Category).ThenBy(b => b.Item.ItemName).ToList();
    }

    // ============================================================ Receive and adjust

    public async Task<Result> ReceiveAsync(StockReceiptEdit e, StockActor actor)
    {
        if (await pages.EditBlockedAsync(actor.UserId, AppPages.StockOnHand) is { } denied) return denied;
        if (e.LocationId is null) return Result.Fail("Choose the store.");
        if (e.MovementDate == default || e.MovementDate > Today) return Result.Fail("Enter the date received (not in the future).");
        var reference = Clean(e.Reference);
        var notes = Clean(e.Notes);
        if (reference?.Length > 100) return Result.Fail("The reference is too long (at most 100 characters).");
        if (notes?.Length > 500) return Result.Fail("The notes are too long (at most 500 characters).");
        var lines = e.Lines.Where(l => l.StockItemId is not null || l.Quantity != 0).ToList();
        if (lines.Count == 0) return Result.Fail("Add at least one item.");

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockStockAsync(db);
        if (!await db.Locations.AnyAsync(l => l.LocationId == e.LocationId)) return Result.Fail("The store no longer exists.");
        if (!(await LocationRules.ScopeAsync(db, actor.UserId)).Allows(e.LocationId)) return Result.Fail(LocationRules.Refused);
        var items = await db.StockItems.AsNoTracking().ToDictionaryAsync(i => i.StockItemId);

        for (var n = 0; n < lines.Count; n++)
        {
            var line = lines[n];
            var label = $"Line {n + 1}";
            if (line.StockItemId is not int itemId || !items.TryGetValue(itemId, out var item)) return Result.Fail($"{label}: choose the item.");
            if (!item.IsActive) return Result.Fail($"{label}: {item.ItemName} is inactive.");
            if (line.Quantity <= 0 || !ValidQuantity(line.Quantity)) return Result.Fail($"{label}: enter a quantity greater than zero (at most 3 decimals).");
            var batch = Clean(line.BatchNumber);
            if (batch?.Length > 50) return Result.Fail($"{label}: the batch number is too long (at most 50 characters).");
            if (item.Category == StockCategories.Drug)
            {
                if (batch is null) return Result.Fail($"{label}: {item.ItemName} is a drug. Enter its batch number.");
                if (line.ExpiryDate is null) return Result.Fail($"{label}: {item.ItemName} is a drug. Enter its expiry date.");
            }
            if (line.ExpiryDate is DateOnly exp && exp <= e.MovementDate)
                return Result.Fail($"{label}: {item.ItemName} has already expired ({exp:yyyy-MM-dd}). Expired stock cannot be received.");
            var error = await BatchExpiryConflictAsync(db, itemId, batch, line.ExpiryDate);
            if (error is not null) return Result.Fail($"{label}: {error}");

            db.StockMovements.Add(new StockMovement
            {
                StockItemId = itemId, LocationId = e.LocationId.Value, BatchNumber = batch, ExpiryDate = line.ExpiryDate,
                MovementType = "Receipt", Quantity = line.Quantity, MovementDate = e.MovementDate,
                Reference = reference, Notes = notes, CreatedById = actor.UserId, CreatedAt = DateTime.Now
            });
        }
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        await tx.CommitAsync();
        return saved;
    }

    /// <summary>A batch number belongs to one expiry date: receiving the same batch again with another date is refused.</summary>
    private static async Task<string?> BatchExpiryConflictAsync(ErbDbContext db, int itemId, string? batch, DateOnly? expiry)
    {
        if (batch is null) return null;
        var known = await db.StockMovements.AsNoTracking()
            .Where(m => m.StockItemId == itemId && m.BatchNumber == batch && m.ExpiryDate != null)
            .Select(m => m.ExpiryDate).FirstOrDefaultAsync();
        return known is DateOnly k && expiry is DateOnly x && k != x
            ? $"batch {batch} is already recorded with expiry {k:yyyy-MM-dd}. Check the batch number or the date."
            : null;
    }

    public async Task<Result> AdjustAsync(StockAdjustEdit e, StockActor actor)
    {
        if (await pages.EditBlockedAsync(actor.UserId, AppPages.StockOnHand) is { } denied) return denied;
        if (e.StockItemId is null) return Result.Fail("Choose the item.");
        if (e.LocationId is null) return Result.Fail("Choose the store.");
        if (e.Quantity == 0 || !ValidQuantity(e.Quantity)) return Result.Fail("Enter the quantity to add (+) or take out (-), at most 3 decimals.");
        if (e.MovementDate == default || e.MovementDate > Today) return Result.Fail("Enter the date (not in the future).");
        var reason = Clean(e.Reason);
        if (reason is null) return Result.Fail("Write the reason for the adjustment (damaged, expired, count correction ...).");
        if (reason.Length > 500) return Result.Fail("The reason is too long (at most 500 characters).");
        var batch = Clean(e.BatchNumber);

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockStockAsync(db);
        var item = await db.StockItems.AsNoTracking().FirstOrDefaultAsync(i => i.StockItemId == e.StockItemId);
        if (item is null) return Result.Fail("The item no longer exists.");
        if (!await db.Locations.AnyAsync(l => l.LocationId == e.LocationId)) return Result.Fail("The store no longer exists.");
        if (!(await LocationRules.ScopeAsync(db, actor.UserId)).Allows(e.LocationId)) return Result.Fail(LocationRules.Refused);

        var existing = (await BatchesAsync(db, e.LocationId, item.StockItemId)).FirstOrDefault(b => b.BatchNumber == batch);
        var expiry = existing?.ExpiryDate ?? e.ExpiryDate;
        if (e.Quantity < 0)
        {
            var have = existing?.Quantity ?? 0m;
            if (-e.Quantity > have)
                return Result.Fail($"Only {have:0.###} {item.Unit} of {item.ItemName}{(batch is null ? "" : $" batch {batch}")} is in this store.");
        }
        else if (item.Category == StockCategories.Drug && (batch is null || expiry is null))
        {
            return Result.Fail($"{item.ItemName} is a drug: enter the batch number and its expiry date.");
        }
        var conflict = await BatchExpiryConflictAsync(db, item.StockItemId, batch, expiry);
        if (conflict is not null) return Result.Fail(conflict);

        db.StockMovements.Add(new StockMovement
        {
            StockItemId = item.StockItemId, LocationId = e.LocationId.Value, BatchNumber = batch, ExpiryDate = expiry,
            MovementType = "Adjustment", Quantity = e.Quantity, MovementDate = e.MovementDate,
            Notes = reason, CreatedById = actor.UserId, CreatedAt = DateTime.Now
        });
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        await tx.CommitAsync();
        return saved;
    }

    // ============================================================ Issue requests: lists and detail

    private static IQueryable<int> RoutedTo(ErbDbContext db, int userId) =>
        from t in db.WorkflowTasks
        join w in db.WorkflowInstances on t.InstanceId equals w.InstanceId
        where w.DocType == "SI" && t.AssignedToId == userId
        select w.DocumentId;

    public async Task<List<StockIssueListRow>> GetIssuesAsync(string? status, bool onlyMine, StockActor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        IQueryable<StockIssue> query = db.StockIssues.AsNoTracking();
        if (!string.IsNullOrEmpty(status)) query = query.Where(x => x.Status == status);
        var uid = actor.UserId;
        if (onlyMine) query = query.Where(x => x.RequestedById == uid);
        else if (!actor.SeesAll)
        {
            var routed = RoutedTo(db, uid);
            query = query.Where(x => x.RequestedById == uid || routed.Contains(x.IssueId));
        }
        query = query.InScope(db, await LocationRules.ScopeAsync(db, uid));
        var rows = await query.OrderByDescending(x => x.IssueId).Take(500).ToListAsync();
        var ids = rows.Select(r => r.IssueId).ToList();
        var counts = await db.StockIssueLines.AsNoTracking().Where(l => ids.Contains(l.IssueId))
            .GroupBy(l => l.IssueId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var stores = await db.Locations.AsNoTracking().ToDictionaryAsync(l => l.LocationId, l => l.LocationName);
        var projects = await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.ProjectId, p => p.ProjectCode);
        return rows.Select(r => new StockIssueListRow
        {
            IssueId = r.IssueId, IssueNumber = r.IssueNumber, RequestDate = r.RequestDate,
            Requester = users.GetValueOrDefault(r.RequestedById, ""), Store = stores.GetValueOrDefault(r.LocationId, ""),
            Project = r.ProjectId is int p ? projects.GetValueOrDefault(p) : null, LineCount = counts.GetValueOrDefault(r.IssueId),
            Priority = r.Priority, Status = r.Status, Holder = r.CurrentHolderId is int h ? users.GetValueOrDefault(h) : null
        }).ToList();
    }

    public async Task<StockIssueDetail?> GetIssueAsync(int id, StockActor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        var si = await db.StockIssues.AsNoTracking().FirstOrDefaultAsync(x => x.IssueId == id);
        if (si is null || !await LocationRules.CanViewAsync(db, "SI", id, actor.UserId)) return null;
        var here = await LocationRules.CanUseAsync(db, "SI", id, actor.UserId);
        if (!actor.SeesAll && si.RequestedById != actor.UserId && !await RoutedTo(db, actor.UserId).AnyAsync(d => d == id))
            return null;

        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var detail = new StockIssueDetail
        {
            Issue = si,
            Requester = users.GetValueOrDefault(si.RequestedById, ""),
            Store = await db.Locations.AsNoTracking().Where(l => l.LocationId == si.LocationId).Select(l => l.LocationName).FirstOrDefaultAsync() ?? "",
            Holder = si.CurrentHolderId is int h ? users.GetValueOrDefault(h) : null,
            IssuedBy = si.IssuedById is int b ? users.GetValueOrDefault(b) : null
        };
        if (si.ProjectId is int pid)
            detail.Project = await db.Projects.AsNoTracking().Where(p => p.ProjectId == pid).Select(p => p.ProjectCode + " - " + p.ProjectName).FirstOrDefaultAsync();

        var lines = await db.StockIssueLines.AsNoTracking().Where(l => l.IssueId == id).OrderBy(l => l.LineNumber).ToListAsync();
        var items = await db.StockItems.AsNoTracking().ToDictionaryAsync(i => i.StockItemId);
        var batches = await BatchesAsync(db, si.LocationId, null);
        var today = Today;
        var handedOut = await db.StockMovements.AsNoTracking().Where(m => m.IssueId == id).ToListAsync();
        detail.Lines = lines.Select(l =>
        {
            var item = items[l.StockItemId];
            return new StockIssueLineView
            {
                IssueLineId = l.IssueLineId, LineNumber = l.LineNumber, StockItemId = l.StockItemId,
                ItemCode = item.ItemCode, ItemName = item.ItemName, Unit = item.Unit,
                Quantity = l.Quantity, IssuedQuantity = l.IssuedQuantity, Notes = l.Notes,
                Available = batches.Where(x => x.StockItemId == l.StockItemId && !x.IsExpired(today)).Sum(x => x.Quantity),
                Batches = handedOut.Where(m => m.StockItemId == l.StockItemId)
                    .Select(m => $"{m.BatchNumber ?? "no batch"}{(m.ExpiryDate is DateOnly e ? $" (exp {e:yyyy-MM-dd})" : "")}: {-m.Quantity:0.###}").ToList()
            };
        }).ToList();

        var task = await (from t in db.WorkflowTasks.AsNoTracking()
                          join w in db.WorkflowInstances.AsNoTracking() on t.InstanceId equals w.InstanceId
                          where w.DocType == "SI" && w.DocumentId == id && w.Status == "InProgress" && t.Status == "Pending"
                          select new { t.TaskId, t.AssignedToId }).FirstOrDefaultAsync();
        detail.PendingTaskId = task?.TaskId;
        detail.PendingAssigneeId = task?.AssignedToId;

        var owner = si.RequestedById == actor.UserId;
        var editableState = si.Status is "Draft" or "Returned";
        var hasRoute = await db.WorkflowInstances.AnyAsync(w => w.DocType == "SI" && w.DocumentId == id);
        detail.Editable = (owner || actor.IsAdmin) && editableState;
        detail.CanSubmit = owner && editableState;
        detail.CanDelete = (owner || actor.IsAdmin) && si.Status == "Draft" && !hasRoute;
        detail.CanCancel = (owner || (actor.CanManageStock && here)) && si.Status is "Draft" or "Returned" or "Submitted" or "Approved";
        detail.CanIssue = here && actor.CanManageStock && si.Status == "Approved" && (!owner || actor.IsAdmin);
        return detail;
    }

    public async Task<StockIssueEdit?> GetIssueEditAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var si = await db.StockIssues.AsNoTracking().FirstOrDefaultAsync(x => x.IssueId == id);
        if (si is null) return null;
        var lines = await db.StockIssueLines.AsNoTracking().Where(l => l.IssueId == id).OrderBy(l => l.LineNumber).ToListAsync();
        return new StockIssueEdit
        {
            IssueId = si.IssueId, LocationId = si.LocationId, ProjectId = si.ProjectId, RequestDate = si.RequestDate,
            Purpose = si.Purpose, Priority = si.Priority, RowVersion = si.RowVersion,
            Lines = lines.Select(l => new StockIssueLineEdit { IssueLineId = l.IssueLineId, StockItemId = l.StockItemId, Quantity = l.Quantity, Notes = l.Notes }).ToList()
        };
    }

    // ============================================================ Issue requests: save, submit, cancel

    private static async Task<string> NextNumberAsync(ErbDbContext db, int year)
    {
        var prefix = $"SI-{year}-";
        var numbers = await db.StockIssues.AsNoTracking().Where(a => a.IssueNumber.StartsWith(prefix)).Select(a => a.IssueNumber).ToListAsync();
        var max = numbers.Select(n => int.TryParse(n.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0)
            .DefaultIfEmpty(0).Max();
        return prefix + (max + 1).ToString("D4", CultureInfo.InvariantCulture);
    }

    public async Task<(Result Result, int IssueId)> SaveIssueAsync(StockIssueEdit e, StockActor actor)
    {
        var purpose = Clean(e.Purpose);
        if (e.LocationId is null) return (Result.Fail("Choose the store the items are taken from."), 0);
        if (purpose is null) return (Result.Fail("Write what the items are for."), 0);
        if (purpose.Length > 1000) return (Result.Fail("The purpose is too long (at most 1000 characters)."), 0);
        if (e.RequestDate == default) return (Result.Fail("Enter the date."), 0);
        if (e.Priority is not ("Normal" or "Urgent")) return (Result.Fail("Choose the priority."), 0);
        if (e.IssueId != 0 && e.RowVersion is null) return (Result.Fail("Reload the page and try again."), 0);

        var lines = e.Lines.Where(l => l.StockItemId is not null || l.Quantity != 0 || !string.IsNullOrWhiteSpace(l.Notes)).ToList();
        if (lines.Count == 0) return (Result.Fail("Add at least one item."), 0);
        if (lines.Count > 100) return (Result.Fail("At most 100 items in one request."), 0);

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var items = await db.StockItems.AsNoTracking().ToDictionaryAsync(i => i.StockItemId);
        for (var n = 0; n < lines.Count; n++)
        {
            var l = lines[n];
            if (l.StockItemId is not int itemId || !items.TryGetValue(itemId, out var item)) return (Result.Fail($"Line {n + 1}: choose the item."), 0);
            if (!item.IsActive) return (Result.Fail($"Line {n + 1}: {item.ItemName} is inactive."), 0);
            if (l.Quantity <= 0 || !ValidQuantity(l.Quantity)) return (Result.Fail($"Line {n + 1}: enter a quantity greater than zero (at most 3 decimals)."), 0);
            if (l.Notes?.Trim().Length > 300) return (Result.Fail($"Line {n + 1}: the note is too long (at most 300 characters)."), 0);
        }
        var duplicate = lines.GroupBy(l => l.StockItemId).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null) return (Result.Fail($"{items[duplicate.Key!.Value].ItemName} is listed twice. Put the total on one line."), 0);
        if (!await db.Locations.AnyAsync(l => l.LocationId == e.LocationId)) return (Result.Fail("The store no longer exists."), 0);
        if (e.ProjectId is int pid && !await db.Projects.AnyAsync(p => p.ProjectId == pid)) return (Result.Fail("The project no longer exists."), 0);

        StockIssue si;
        var isNew = e.IssueId == 0;
        if (isNew)
        {
            si = new StockIssue { RequestedById = actor.UserId, Status = "Draft", CreatedAt = DateTime.Now };
        }
        else
        {
            var existing = await db.StockIssues.FirstOrDefaultAsync(x => x.IssueId == e.IssueId);
            if (existing is null) return (Result.Fail("This request no longer exists."), 0);
            if (!(actor.IsAdmin || existing.RequestedById == actor.UserId)) return (Result.Fail("Only the person who made the request (or an administrator) can edit it."), 0);
            if (existing.Status is not ("Draft" or "Returned")) return (Result.Fail($"A {existing.Status} request cannot be edited."), 0);
            si = existing;
            db.Entry(si).Property(x => x.RowVersion).OriginalValue = e.RowVersion!;
            si.UpdatedAt = DateTime.Now;
        }
        // a limited user asks from their own store; an earlier request keeps its store
        if (!(await LocationRules.ScopeAsync(db, actor.UserId)).Allows(e.LocationId) && (isNew || si.LocationId != e.LocationId))
            return (Result.Fail(LocationRules.Refused), 0);
        si.LocationId = e.LocationId.Value;
        si.ProjectId = e.ProjectId;
        si.RequestDate = e.RequestDate;
        si.Purpose = purpose;
        si.Priority = e.Priority;

        if (isNew)
        {
            db.StockIssues.Add(si);
            for (var attempt = 0; ; attempt++)
            {
                si.IssueNumber = await NextNumberAsync(db, DateTime.Now.Year);
                var created = await db.TrySaveAsync();
                if (created.Ok) break;
                if (attempt == 4) return (created, 0);
            }
        }
        else
        {
            // lines are replaced as a whole (simple, and nothing refers to them before the items are handed out)
            db.StockIssueLines.RemoveRange(await db.StockIssueLines.Where(l => l.IssueId == si.IssueId).ToListAsync());
            var saved = await db.TrySaveAsync();
            if (!saved.Ok) return (saved, 0);
        }

        for (var n = 0; n < lines.Count; n++)
            db.StockIssueLines.Add(new StockIssueLine
            {
                IssueId = si.IssueId, LineNumber = n + 1, StockItemId = lines[n].StockItemId!.Value,
                Quantity = lines[n].Quantity, Notes = Clean(lines[n].Notes)
            });
        var linesSaved = await db.TrySaveAsync();
        if (!linesSaved.Ok) return (linesSaved, 0);
        await tx.CommitAsync();
        return (Result.Success(), si.IssueId);
    }

    public async Task<Result> SubmitIssueAsync(int id, StockActor actor, int? nextUserId)
    {
        await using (var db = await factory.CreateDbContextAsync())
        {
            var si = await db.StockIssues.AsNoTracking().FirstOrDefaultAsync(x => x.IssueId == id);
            if (si is null) return Result.Fail("The request no longer exists.");
            if (si.RequestedById != actor.UserId) return Result.Fail("Only the person who made the request can submit it.");
            if (si.Status is not ("Draft" or "Returned")) return Result.Fail($"A {si.Status} request cannot be submitted.");
            if (!await db.StockIssueLines.AnyAsync(l => l.IssueId == id)) return Result.Fail("Add at least one item.");
        }
        return await workflow.SubmitAsync("SI", id, actor.UserId, nextUserId);
    }

    public async Task<Result> DeleteIssueAsync(int id, StockActor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        var si = await db.StockIssues.FirstOrDefaultAsync(x => x.IssueId == id);
        if (si is null) return Result.Success();
        if (!(actor.IsAdmin || si.RequestedById == actor.UserId)) return Result.Fail("Only the person who made the request (or an administrator) can delete it.");
        if (si.Status != "Draft") return Result.Fail("Only a draft can be deleted. Cancel the request instead.");
        if (await db.WorkflowInstances.AnyAsync(w => w.DocType == "SI" && w.DocumentId == id))
            return Result.Fail("This request has been through approval, so it cannot be deleted. Cancel it instead.");
        db.StockIssues.Remove(si);   // lines go with it (ON DELETE CASCADE)
        return await db.TrySaveAsync();
    }

    public async Task<Result> CancelIssueAsync(int id, StockActor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var si = await db.StockIssues.FirstOrDefaultAsync(x => x.IssueId == id);
        if (si is null) return Result.Fail("The request no longer exists.");
        if (!(actor.CanManageStock || si.RequestedById == actor.UserId)) return Result.Fail("Only the requester or a store keeper can cancel the request.");
        if (si.RequestedById != actor.UserId && !await LocationRules.CanUseAsync(db, "SI", id, actor.UserId)) return Result.Fail(LocationRules.Refused);
        if (si.Status is not ("Draft" or "Returned" or "Submitted" or "Approved")) return Result.Fail($"A {si.Status} request cannot be cancelled.");

        var now = DateTime.Now;
        var running = await db.WorkflowInstances.FirstOrDefaultAsync(w => w.DocType == "SI" && w.DocumentId == id && w.Status == "InProgress");
        if (running is not null)
        {
            foreach (var t in await db.WorkflowTasks.Where(t => t.InstanceId == running.InstanceId && t.Status == "Pending").ToListAsync())
            { t.Status = "Skipped"; t.CompletedAt = now; }
            running.Status = "Cancelled"; running.CompletedAt = now; running.CurrentStepOrder = null;
            db.Set<WorkflowHistory>().Add(new WorkflowHistory { InstanceId = running.InstanceId, Action = "Cancelled", FromUserId = actor.UserId, ActionAt = now, Note = "Stock issue cancelled." });
        }
        si.Status = "Cancelled";
        si.CurrentHolderId = null;
        si.UpdatedAt = now;
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        await tx.CommitAsync();
        return result;
    }

    // ============================================================ Hand out (issue) the approved items

    /// <summary>
    /// The store keeper hands out an approved request. <paramref name="issued"/> gives the quantity handed out per line
    /// (at most the approved quantity; 0 = not given). Stock leaves the earliest-expiring batches first; expired batches are skipped.
    /// </summary>
    public async Task<Result> IssueAsync(int id, Dictionary<int, decimal> issued, StockActor actor)
    {
        if (!actor.CanManageStock) return Result.Fail("Only a store keeper can hand out items.");
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockStockAsync(db);

        var si = await db.StockIssues.FirstOrDefaultAsync(x => x.IssueId == id);
        if (si is null) return Result.Fail("The request no longer exists.");
        if (!await LocationRules.CanUseAsync(db, "SI", id, actor.UserId)) return Result.Fail(LocationRules.Refused);
        if (si.Status != "Approved") return Result.Fail($"Only an approved request can be handed out (this one is {si.Status}).");
        if (si.RequestedById == actor.UserId && !actor.IsAdmin) return Result.Fail("You made this request, so another store keeper has to hand it out.");

        var lines = await db.StockIssueLines.Where(l => l.IssueId == id).OrderBy(l => l.LineNumber).ToListAsync();
        var items = await db.StockItems.AsNoTracking().ToDictionaryAsync(i => i.StockItemId);
        var batches = await BatchesAsync(db, si.LocationId, null);
        var today = Today;
        var now = DateTime.Now;
        var total = 0m;

        foreach (var line in lines)
        {
            var item = items[line.StockItemId];
            var qty = issued.TryGetValue(line.IssueLineId, out var q) ? q : line.Quantity;
            if (qty < 0 || !ValidQuantity(qty)) return Result.Fail($"{item.ItemName}: enter a quantity of zero or more (at most 3 decimals).");
            if (qty > line.Quantity) return Result.Fail($"{item.ItemName}: at most the approved {line.Quantity:0.###} {item.Unit} can be handed out.");
            line.IssuedQuantity = qty;
            if (qty == 0) continue;

            var usable = batches.Where(b => b.StockItemId == line.StockItemId && b.Quantity > 0 && !b.IsExpired(today))
                .OrderBy(b => b.ExpiryDate ?? DateOnly.MaxValue).ThenBy(b => b.BatchNumber).ToList();
            var available = usable.Sum(b => b.Quantity);
            if (qty > available)
                return Result.Fail($"{item.ItemName}: only {available:0.###} {item.Unit} usable in {(await db.Locations.Where(l => l.LocationId == si.LocationId).Select(l => l.LocationName).FirstAsync())}" +
                                   " (expired stock is not handed out). Lower the quantity.");

            var left = qty;
            foreach (var b in usable)
            {
                if (left <= 0) break;
                var take = Math.Min(left, b.Quantity);
                db.StockMovements.Add(new StockMovement
                {
                    StockItemId = line.StockItemId, LocationId = si.LocationId, BatchNumber = b.BatchNumber, ExpiryDate = b.ExpiryDate,
                    MovementType = "Issue", Quantity = -take, MovementDate = today, IssueId = si.IssueId,
                    Reference = si.IssueNumber, CreatedById = actor.UserId, CreatedAt = now
                });
                b.Quantity -= take;
                left -= take;
            }
            total += qty;
        }
        if (total == 0) return Result.Fail("Nothing to hand out. Enter the quantities given, or cancel the request.");

        si.Status = "Issued";
        si.IssuedById = actor.UserId;
        si.IssuedAt = now;
        si.CurrentHolderId = null;
        si.UpdatedAt = now;
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        await tx.CommitAsync();
        return result;
    }

    // ============================================================ Report

    public async Task<StockReport> GetReportAsync(StockReportFilter f, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        f = f with { LocationId = await StoreAsync(db, f.LocationId, userId) };
        var report = new StockReport();
        var items = await db.StockItems.AsNoTracking().ToDictionaryAsync(i => i.StockItemId);
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var locations = await db.Locations.AsNoTracking().ToDictionaryAsync(l => l.LocationId, l => l.LocationName);
        var itemIds = items.Values.Where(i => (f.Category is null || i.Category == f.Category) && (f.StockItemId is null || i.StockItemId == f.StockItemId))
            .Select(i => i.StockItemId).ToList();

        var moves = db.StockMovements.AsNoTracking().Where(m => itemIds.Contains(m.StockItemId) && m.MovementDate <= f.To);
        if (f.LocationId is int loc) moves = moves.Where(m => m.LocationId == loc);
        var all = await moves.ToListAsync();

        // summary: opening / in / out / adjusted / closing per item
        report.Summary = itemIds.Select(id =>
        {
            var item = items[id];
            var rows = all.Where(m => m.StockItemId == id).ToList();
            var inPeriod = rows.Where(m => m.MovementDate >= f.From).ToList();
            return new StockSummaryRow
            {
                StockItemId = id, ItemCode = item.ItemCode, ItemName = item.ItemName, Category = item.Category, Unit = item.Unit,
                ReorderLevel = item.ReorderLevel,
                Opening = rows.Where(m => m.MovementDate < f.From).Sum(m => m.Quantity),
                Received = inPeriod.Where(m => m.MovementType == "Receipt").Sum(m => m.Quantity),
                Issued = -inPeriod.Where(m => m.MovementType == "Issue").Sum(m => m.Quantity),
                Adjusted = inPeriod.Where(m => m.MovementType == "Adjustment").Sum(m => m.Quantity)
            };
        })
        .Where(r => items[r.StockItemId].IsActive || r.Opening != 0 || r.Received != 0 || r.Issued != 0 || r.Adjusted != 0)
        .OrderBy(r => r.Category).ThenBy(r => r.ItemName).ToList();

        // stock card: movements in the period, with a running balance when one item is chosen
        var running = f.StockItemId is null ? (decimal?)null : all.Where(m => m.MovementDate < f.From).Sum(m => m.Quantity);
        report.Card = all.Where(m => m.MovementDate >= f.From).OrderBy(m => m.MovementDate).ThenBy(m => m.MovementId).Select(m =>
        {
            if (running is not null) running += m.Quantity;
            return new StockCardRow
            {
                MovementId = m.MovementId, Date = m.MovementDate, ItemCode = items[m.StockItemId].ItemCode, ItemName = items[m.StockItemId].ItemName,
                Location = locations.GetValueOrDefault(m.LocationId, ""), Type = m.MovementType, BatchNumber = m.BatchNumber, ExpiryDate = m.ExpiryDate,
                Quantity = m.Quantity, Balance = running, Reference = m.Reference, IssueId = m.IssueId, Notes = m.Notes,
                By = users.GetValueOrDefault(m.CreatedById, "")
            };
        }).ToList();

        // expiring (and expired) batches still in stock today
        var limit = Today.AddDays(f.ExpiryDays);
        report.Expiring = (await BatchesAsync(db, f.LocationId, f.StockItemId))
            .Where(b => itemIds.Contains(b.StockItemId) && b.Quantity > 0 && b.ExpiryDate is DateOnly e && e <= limit)
            .OrderBy(b => b.ExpiryDate).ToList();

        // low stock today
        report.Low = (await BalancesAsync(db, f.LocationId, f.Category))
            .Where(b => b.IsLow && itemIds.Contains(b.Item.StockItemId)).ToList();

        // what each project took in the period
        var issueIds = all.Where(m => m.MovementType == "Issue" && m.MovementDate >= f.From && m.IssueId != null).Select(m => m.IssueId!.Value).Distinct().ToList();
        var issueProjects = await db.StockIssues.AsNoTracking().Where(s => issueIds.Contains(s.IssueId))
            .ToDictionaryAsync(s => s.IssueId, s => s.ProjectId);
        var projects = await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.ProjectId, p => p.ProjectCode);
        report.ByProject = all.Where(m => m.MovementType == "Issue" && m.MovementDate >= f.From && m.IssueId != null)
            .GroupBy(m => new { Project = issueProjects.GetValueOrDefault(m.IssueId!.Value), m.StockItemId })
            .Select(g => new StockByProjectRow
            {
                Project = g.Key.Project is int p ? projects.GetValueOrDefault(p, "") : "(no project)",
                ItemCode = items[g.Key.StockItemId].ItemCode, ItemName = items[g.Key.StockItemId].ItemName, Unit = items[g.Key.StockItemId].Unit,
                Issued = -g.Sum(m => m.Quantity), Issues = g.Select(m => m.IssueId).Distinct().Count()
            })
            .OrderBy(r => r.Project).ThenBy(r => r.ItemName).ToList();
        return report;
    }

    /// <summary>CSV of one part of the report: summary, card, expiry, low or project.</summary>
    public async Task<byte[]> BuildCsvAsync(string kind, StockReportFilter f, int userId)
    {
        var r = await GetReportAsync(f, userId);
        var sb = new StringBuilder();
        static string C(object? v)
        {
            var s = v switch
            {
                null => "",
                decimal d => d.ToString("0.###", CultureInfo.InvariantCulture),
                DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                _ => v.ToString() ?? ""
            };
            if (s.Length > 0 && "=+-@\t\r".Contains(s[0]) && v is not decimal) s = "'" + s;   // keep Excel from running formulas
            return s.Contains(',') || s.Contains('"') || s.Contains('\n') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
        void Row(params object?[] values) => sb.AppendLine(string.Join(",", values.Select(C)));

        switch (kind)
        {
            case "card":
                Row("Date", "Item code", "Item", "Store", "Type", "Batch", "Expiry", "Quantity", "Balance", "Reference", "Notes", "By");
                foreach (var x in r.Card) Row(x.Date, x.ItemCode, x.ItemName, x.Location, x.Type, x.BatchNumber, x.ExpiryDate, x.Quantity, x.Balance, x.Reference, x.Notes, x.By);
                break;
            case "expiry":
                Row("Item code", "Item", "Store", "Batch", "Expiry", "Quantity", "Unit", "Expired");
                foreach (var x in r.Expiring) Row(x.ItemCode, x.ItemName, x.Location, x.BatchNumber, x.ExpiryDate, x.Quantity, x.Unit, x.IsExpired(Today) ? "Yes" : "No");
                break;
            case "low":
                Row("Item code", "Item", "Category", "Unit", "Usable", "Reorder level");
                foreach (var x in r.Low) Row(x.Item.ItemCode, x.Item.ItemName, StockCategories.Name(x.Item.Category), x.Item.Unit, x.Usable, x.Item.ReorderLevel);
                break;
            case "project":
                Row("Project", "Item code", "Item", "Unit", "Issued", "Requests");
                foreach (var x in r.ByProject) Row(x.Project, x.ItemCode, x.ItemName, x.Unit, x.Issued, x.Issues);
                break;
            default:
                Row("Item code", "Item", "Category", "Unit", "Opening", "Received", "Issued", "Adjusted", "Closing", "Reorder level");
                foreach (var x in r.Summary) Row(x.ItemCode, x.ItemName, StockCategories.Name(x.Category), x.Unit, x.Opening, x.Received, x.Issued, x.Adjusted, x.Closing, x.ReorderLevel);
                break;
        }
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }
}
