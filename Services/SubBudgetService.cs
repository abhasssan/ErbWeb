using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// ---------------------------------------------------------------- models

/// <summary>Totals of a sub-budget in one currency.</summary>
public sealed record SubBudgetTotal(string Currency, decimal Amount, decimal Committed, decimal Spent);

public sealed class SubBudgetListRow
{
    public int SubBudgetId { get; set; }
    public string Name { get; set; } = "";
    public int ProjectId { get; set; }
    public string ProjectCode { get; set; } = "";
    public int Year { get; set; }
    public int Quarter { get; set; }
    public string Status { get; set; } = "";
    public int Lines { get; set; }
    public List<SubBudgetTotal> Totals { get; set; } = new();
}

/// <summary>A line of a sub-budget, or a master budget line that can be pulled into one.</summary>
public sealed class SubBudgetLineEdit
{
    /// <summary>0 for a line that has just been pulled from the master budget.</summary>
    public int SubBudgetLineId { get; set; }
    public int BudgetLineId { get; set; }
    public decimal Amount { get; set; }

    // shown on the screen, never saved
    public string BudgetCode { get; set; } = "";
    public string? BudgetGroup { get; set; }
    public string? SubActivity { get; set; }
    public string? Activity { get; set; }
    public string? Detail => !string.IsNullOrWhiteSpace(SubActivity) ? SubActivity : Activity;
    public string? Description { get; set; }
    public string? Unit { get; set; }
    public decimal? UnitQuantity { get; set; }
    public decimal? Duration { get; set; }
    public decimal? UnitCost { get; set; }
    public string? Location { get; set; }
    public string? FundCode { get; set; }
    public string Currency { get; set; } = "";
    public decimal MasterApproved { get; set; }
    /// <summary>The most this sub-budget can hold on the line: what is not taken by other sub-budgets and earlier documents.</summary>
    public decimal CanAllocate { get; set; }
    public decimal Committed { get; set; }
    public decimal Spent { get; set; }
}

public sealed class SubBudgetEdit
{
    public int SubBudgetId { get; set; }
    public int ProjectId { get; set; }
    public string Name { get; set; } = "";
    public int Year { get; set; }
    public int Quarter { get; set; }
    public string? Notes { get; set; }
    /// <summary>The office whose staff use it; null = every office.</summary>
    public int? LocationId { get; set; }
    public string Status { get; set; } = SubBudgetStatus.Draft;
    public byte[]? RowVersion { get; set; }
    public List<SubBudgetLineEdit> Lines { get; set; } = new();
}

/// <summary>
/// Sub-budgets: a named part of a project's master budget for one quarter. The user pulls lines from the master
/// budget and enters a partial amount for each. Purchase requests, orders, payment voucher charges and advance
/// settlements take their money from the lines of open sub-budgets.
///   Draft  : being prepared; its amounts are already reserved on the master budget; not offered on documents.
///   Open   : offered on documents.
///   Closed : no new money can be taken; what was not committed or spent is free to allocate again.
/// </summary>
public sealed class SubBudgetService(IDbContextFactory<ErbDbContext> factory, PageAccess pages)
{
    /// <summary>Edit on Sub-budgets, ticked on the Roles page.</summary>
    private async Task<bool> CanEditAsync(Actor actor) => await pages.EditBlockedAsync(actor.UserId, AppPages.SubBudgets) is null;
    private async Task<Result?> BlockedAsync(Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await LocationRules.SetupBlockedAsync(db, actor.UserId);
    }

    private const string NotAllowed = "Only an administrator or the finance officer can change sub-budgets.";
    private const string Gone = "This sub-budget no longer exists.";

    // ============================================================ Reads

    public async Task<List<SubBudgetListRow>> GetListAsync(int projectId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var query = from h in db.SubBudgets.AsNoTracking()
                    join p in db.Projects.AsNoTracking() on h.ProjectId equals p.ProjectId
                    select new { h, p.ProjectCode };
        if (projectId > 0) query = query.Where(x => x.h.ProjectId == projectId);
        var headers = await query.ToListAsync();
        var ids = headers.Select(x => x.h.SubBudgetId).ToList();
        var lines = await (from s in db.SubBudgetLines.AsNoTracking()
                           join b in db.BudgetLines.AsNoTracking() on s.BudgetLineId equals b.BudgetLineId
                           where ids.Contains(s.SubBudgetId)
                           select new { s.SubBudgetId, b.Currency, s.Amount, s.CommittedAmount, s.SpentAmount }).ToListAsync();
        var bySub = lines.ToLookup(l => l.SubBudgetId);

        return headers
            .OrderBy(x => x.ProjectCode).ThenByDescending(x => x.h.BudgetYear).ThenByDescending(x => x.h.BudgetQuarter).ThenBy(x => x.h.SubBudgetName)
            .Select(x => new SubBudgetListRow
            {
                SubBudgetId = x.h.SubBudgetId, Name = x.h.SubBudgetName, ProjectId = x.h.ProjectId, ProjectCode = x.ProjectCode,
                Year = x.h.BudgetYear, Quarter = x.h.BudgetQuarter, Status = x.h.Status, Lines = bySub[x.h.SubBudgetId].Count(),
                Totals = bySub[x.h.SubBudgetId].GroupBy(l => l.Currency.Trim()).OrderBy(g => g.Key)
                    .Select(g => new SubBudgetTotal(g.Key, g.Sum(l => l.Amount), g.Sum(l => l.CommittedAmount), g.Sum(l => l.SpentAmount))).ToList()
            }).ToList();
    }

    /// <summary>The project's master budget, as lines that can be pulled into the sub-budget (0 for a new one).</summary>
    public async Task<List<SubBudgetLineEdit>> GetMasterLinesAsync(int projectId, int subBudgetId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var masters = await db.BudgetLines.AsNoTracking().Where(b => b.ProjectId == projectId).OrderBy(b => b.BudgetCode).ToListAsync();
        var positions = await MasterBudget.PositionsAsync(db, masters, subBudgetId);
        var (units, locations) = await NamesAsync(db);
        return masters.Select(m => ToEdit(m, positions[m.BudgetLineId], units, locations)).ToList();
    }

    /// <summary>The unit and location names shown on the lines.</summary>
    private static async Task<(Dictionary<int, string> Units, Dictionary<int, string> Locations)> NamesAsync(ErbDbContext db) =>
        (await db.Units.AsNoTracking().ToDictionaryAsync(u => u.UnitId, u => u.UnitName),
         await db.Locations.AsNoTracking().ToDictionaryAsync(l => l.LocationId, l => l.LocationName));

    private static SubBudgetLineEdit ToEdit(BudgetLine m, MasterPosition position, Dictionary<int, string> units, Dictionary<int, string> locations) => new()
    {
        BudgetLineId = m.BudgetLineId, BudgetCode = m.BudgetCode, BudgetGroup = m.BudgetGroup, SubActivity = m.SubActivity,
        Activity = m.Activity, Description = m.Description, UnitQuantity = m.UnitQuantity, Duration = m.Duration, UnitCost = m.UnitCost,
        Unit = m.UnitId is int unitId ? units.GetValueOrDefault(unitId) : null,
        Location = m.LocationId is int locationId ? locations.GetValueOrDefault(locationId) : null, FundCode = m.FundCode,
        Currency = m.Currency.Trim(), MasterApproved = m.ApprovedAmount, CanAllocate = Math.Max(0m, position.NotAllocated)
    };

    public async Task<SubBudgetEdit?> GetEditAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var header = await db.SubBudgets.AsNoTracking().FirstOrDefaultAsync(h => h.SubBudgetId == id);
        if (header is null) return null;
        var subLines = await db.SubBudgetLines.AsNoTracking().Where(s => s.SubBudgetId == id).ToListAsync();
        var masterIds = subLines.Select(s => s.BudgetLineId).ToList();
        var masters = await db.BudgetLines.AsNoTracking().Where(b => masterIds.Contains(b.BudgetLineId)).ToDictionaryAsync(b => b.BudgetLineId);
        var positions = await MasterBudget.PositionsAsync(db, masters.Values.ToList(), id);
        var (units, locations) = await NamesAsync(db);

        return new SubBudgetEdit
        {
            SubBudgetId = id, ProjectId = header.ProjectId, Name = header.SubBudgetName, Year = header.BudgetYear,
            Quarter = header.BudgetQuarter, Notes = header.Notes, LocationId = header.LocationId, Status = header.Status, RowVersion = header.RowVersion,
            Lines = subLines.Select(s =>
            {
                var line = ToEdit(masters[s.BudgetLineId], positions[s.BudgetLineId], units, locations);
                line.SubBudgetLineId = s.SubBudgetLineId;
                line.Amount = s.Amount;
                line.Committed = s.CommittedAmount;
                line.Spent = s.SpentAmount;
                return line;
            }).OrderBy(l => l.BudgetCode).ToList()
        };
    }

    // ============================================================ Save

    public async Task<(Result Result, int SubBudgetId)> SaveAsync(SubBudgetEdit e, Actor actor)
    {
        if (!await CanEditAsync(actor)) return (Result.Fail(NotAllowed), 0);
        if (await BlockedAsync(actor) is { } blocked) return (blocked, 0);
        var name = (e.Name ?? "").Trim();
        if (name.Length == 0) return (Result.Fail("Enter the name of the sub-budget."), 0);
        if (name.Length > 150) return (Result.Fail("The name is too long (150 characters at most)."), 0);
        if (e.ProjectId <= 0) return (Result.Fail("Choose the project."), 0);
        if (e.Year is < 2000 or > 2100) return (Result.Fail("Enter the year (2000 to 2100)."), 0);
        if (e.Quarter is < 1 or > 4) return (Result.Fail("Choose the quarter."), 0);
        if ((e.Notes?.Trim().Length ?? 0) > 1000) return (Result.Fail("The notes are too long (1000 characters at most)."), 0);
        if (e.Lines.GroupBy(l => l.BudgetLineId).Any(g => g.Count() > 1)) return (Result.Fail("A budget line appears twice."), 0);
        foreach (var l in e.Lines)
        {
            if (l.Amount < 0) return (Result.Fail($"Line {l.BudgetCode}: the amount cannot be negative."), 0);
            if (l.SubBudgetLineId == 0 && l.Amount == 0) return (Result.Fail($"Line {l.BudgetCode}: enter an amount, or remove the line."), 0);
            if (Math.Round(l.Amount, 2) != l.Amount) return (Result.Fail($"Line {l.BudgetCode}: use at most two decimals."), 0);
        }
        if (e.SubBudgetId != 0 && e.RowVersion is null) return (Result.Fail("Reload the page and try again."), 0);

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        if (!await db.Projects.AnyAsync(p => p.ProjectId == e.ProjectId)) return (Result.Fail("The project no longer exists."), 0);
        if (e.LocationId is int office && !await db.Locations.AnyAsync(l => l.LocationId == office)) return (Result.Fail("The office no longer exists."), 0);
        if (await db.SubBudgets.AnyAsync(h => h.ProjectId == e.ProjectId && h.SubBudgetName == name && h.SubBudgetId != e.SubBudgetId))
            return (Result.Fail($"This project already has a sub-budget named \"{name}\"."), 0);

        SubBudget header;
        var isNew = e.SubBudgetId == 0;
        if (isNew)
            header = new SubBudget { ProjectId = e.ProjectId, Status = SubBudgetStatus.Draft, CreatedById = actor.UserId, CreatedAt = DateTime.Now };
        else
        {
            var existing = await db.SubBudgets.FirstOrDefaultAsync(h => h.SubBudgetId == e.SubBudgetId);
            if (existing is null) return (Result.Fail(Gone), 0);
            if (existing.Status == SubBudgetStatus.Closed) return (Result.Fail("A closed sub-budget cannot be edited. Reopen it first."), 0);
            if (existing.ProjectId != e.ProjectId) return (Result.Fail("The project of a sub-budget cannot change."), 0);
            if (existing.Status == SubBudgetStatus.Open && e.Lines.Count == 0) return (Result.Fail("An open sub-budget needs at least one line."), 0);
            header = existing;
            db.Entry(header).Property(h => h.RowVersion).OriginalValue = e.RowVersion!;
        }

        var current = isNew ? new List<SubBudgetLine>() : await db.SubBudgetLines.Where(s => s.SubBudgetId == e.SubBudgetId).ToListAsync();
        var masterIds = e.Lines.Select(l => l.BudgetLineId).Union(current.Select(c => c.BudgetLineId)).ToList();
        // read the master lines before the positions, and write them below: two people allocating at the same time cannot both succeed
        var masters = await db.BudgetLines.Where(b => masterIds.Contains(b.BudgetLineId)).ToDictionaryAsync(b => b.BudgetLineId);
        var positions = await MasterBudget.PositionsAsync(db, masters.Values.ToList(), e.SubBudgetId);

        foreach (var l in e.Lines)
        {
            if (!masters.TryGetValue(l.BudgetLineId, out var master) || master.ProjectId != e.ProjectId)
                return (Result.Fail($"Line {l.BudgetCode} is not in this project's master budget."), 0);
            var old = current.FirstOrDefault(c => c.BudgetLineId == l.BudgetLineId);
            var used = (old?.CommittedAmount ?? 0m) + (old?.SpentAmount ?? 0m);
            var raised = old is null || l.Amount > old.Amount;
            if (old is not null && l.Amount < old.Amount && l.Amount < used)
                return (Result.Fail($"Line {master.BudgetCode}: the amount cannot be lower than what is already committed and spent ({used:N2})."), 0);
            var room = Math.Max(0m, positions[l.BudgetLineId].NotAllocated);
            if (raised && l.Amount > room)
                return (Result.Fail($"Line {master.BudgetCode}: {l.Amount:N2} is more than what is left on the master budget ({room:N2} {master.Currency.Trim()})."), 0);
        }

        var removed = current.Where(c => e.Lines.All(l => l.BudgetLineId != c.BudgetLineId)).ToList();
        foreach (var r in removed)
        {
            var code = masters[r.BudgetLineId].BudgetCode;
            if (r.CommittedAmount + r.SpentAmount > 0 || await IsUsedAsync(db, r.SubBudgetLineId))
                return (Result.Fail($"Line {code} is on documents, so it cannot be removed. Lower its amount instead."), 0);
        }

        header.SubBudgetName = name;
        header.BudgetYear = e.Year;
        header.BudgetQuarter = e.Quarter;
        header.Notes = string.IsNullOrWhiteSpace(e.Notes) ? null : e.Notes.Trim();
        header.LocationId = e.LocationId;
        header.UpdatedAt = DateTime.Now;
        if (isNew) db.SubBudgets.Add(header);
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);

        db.SubBudgetLines.RemoveRange(removed);
        foreach (var l in e.Lines)
        {
            var row = current.FirstOrDefault(c => c.BudgetLineId == l.BudgetLineId);
            if (row is null)
                db.SubBudgetLines.Add(new SubBudgetLine
                {
                    SubBudgetId = header.SubBudgetId, ProjectId = header.ProjectId, BudgetLineId = l.BudgetLineId, Amount = l.Amount
                });
            else row.Amount = l.Amount;
        }
        Touch(db, masters.Values);
        saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);

        await tx.CommitAsync();
        return (Result.Success(), header.SubBudgetId);
    }

    /// <summary>Writes the rows although no figure changed, so their RowVersion moves and concurrent work on them is refused.</summary>
    private static void Touch(ErbDbContext db, IEnumerable<BudgetLine> masters)
    {
        foreach (var m in masters) db.Entry(m).Property(b => b.ApprovedAmount).IsModified = true;
    }

    private static async Task<bool> IsUsedAsync(ErbDbContext db, int subBudgetLineId) =>
        await db.PurchaseDocumentItems.AnyAsync(i => i.SubBudgetLineId == subBudgetLineId)
        || await db.PaymentVoucherLines.AnyAsync(l => l.SubBudgetLineId == subBudgetLineId)
        || await db.AdvanceSettlementLines.AnyAsync(l => l.SubBudgetLineId == subBudgetLineId);

    // ============================================================ Open, close, reopen, delete

    public async Task<Result> OpenAsync(int id, byte[]? rowVersion, Actor actor)
    {
        if (!await CanEditAsync(actor)) return Result.Fail(NotAllowed);
        if (await BlockedAsync(actor) is { } blocked) return blocked;
        if (rowVersion is null) return Result.Fail("Reload the page and try again.");
        await using var db = await factory.CreateDbContextAsync();
        var header = await db.SubBudgets.FirstOrDefaultAsync(h => h.SubBudgetId == id);
        if (header is null) return Result.Fail(Gone);
        if (header.Status != SubBudgetStatus.Draft) return Result.Fail("Only a draft can be opened.");
        if (!await db.SubBudgetLines.AnyAsync(s => s.SubBudgetId == id && s.Amount > 0))
            return Result.Fail("Pull lines from the master budget and enter their amounts first.");
        db.Entry(header).Property(h => h.RowVersion).OriginalValue = rowVersion;
        header.Status = SubBudgetStatus.Open;
        header.UpdatedAt = DateTime.Now;
        return await db.TrySaveAsync();
    }

    /// <summary>
    /// Closes an open sub-budget. Refused while documents still wait for money from it (in approval, or settlements and
    /// extra voucher charges not yet booked), because they could no longer be completed. Commitments already made stay
    /// and can still be paid.
    /// </summary>
    public async Task<Result> CloseAsync(int id, byte[]? rowVersion, Actor actor)
    {
        if (!await CanEditAsync(actor)) return Result.Fail(NotAllowed);
        if (await BlockedAsync(actor) is { } blocked) return blocked;
        if (rowVersion is null) return Result.Fail("Reload the page and try again.");
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var header = await db.SubBudgets.FirstOrDefaultAsync(h => h.SubBudgetId == id);
        if (header is null) return Result.Fail(Gone);
        if (header.Status != SubBudgetStatus.Open) return Result.Fail("Only an open sub-budget can be closed.");

        var lines = await db.SubBudgetLines.Where(s => s.SubBudgetId == id).ToListAsync();
        var waiting = await WaitingDocumentsAsync(db, lines.Select(l => l.SubBudgetLineId).ToList());
        if (waiting.Count > 0)
            return Result.Fail($"These documents still need money from this sub-budget: {string.Join(", ", waiting)}. Finish, return or cancel them first.");

        db.Entry(header).Property(h => h.RowVersion).OriginalValue = rowVersion;
        header.Status = SubBudgetStatus.Closed;
        header.UpdatedAt = DateTime.Now;
        // write the lines too, so an approval running at the same moment is refused and has to be repeated
        foreach (var l in lines) db.Entry(l).Property(s => s.Amount).IsModified = true;
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        await tx.CommitAsync();
        return Result.Success();
    }

    private static async Task<List<string>> WaitingDocumentsAsync(ErbDbContext db, List<int> subLineIds)
    {
        // requests in approval, and purchase orders in approval (they stay Draft while someone else holds them)
        var documents = await (from i in db.PurchaseDocumentItems.AsNoTracking()
                               join d in db.PurchaseDocuments.AsNoTracking() on i.DocumentId equals d.DocumentId
                               where i.SubBudgetLineId != null && subLineIds.Contains(i.SubBudgetLineId.Value)
                                     && ((d.DocType == "PR" && d.Status == "Submitted")
                                         || (d.DocType == "PO" && d.Status == "Draft" && d.CurrentHolderId != null && d.CurrentHolderId != d.CreatedById))
                               select d.DocNumber).Distinct().ToListAsync();
        var settlements = await (from l in db.AdvanceSettlementLines.AsNoTracking()
                                 join s in db.AdvanceSettlements.AsNoTracking() on l.SettlementId equals s.SettlementId
                                 where l.SubBudgetLineId != null && subLineIds.Contains(l.SubBudgetLineId.Value)
                                       && (s.Status == "Submitted" || s.Status == "Approved")
                                 select s.SettlementNumber).Distinct().ToListAsync();
        var vouchers = await (from l in db.PaymentVoucherLines.AsNoTracking()
                              join v in db.PaymentVouchers.AsNoTracking() on l.PVId equals v.PVId
                              where l.ItemId == null && l.SubBudgetLineId != null && subLineIds.Contains(l.SubBudgetLineId.Value)
                                    && (v.Status == "InApproval" || v.Status == "Approved")
                              select v.PVNumber).Distinct().ToListAsync();
        return documents.Concat(settlements).Concat(vouchers).ToList();
    }

    /// <summary>
    /// Opens a closed sub-budget again. A line gets its earlier amount back as far as the master budget still has room;
    /// where part of it has since been given to other sub-budgets, the amount is lowered. The message says which lines.
    /// </summary>
    public async Task<(Result Result, List<string> Lowered)> ReopenAsync(int id, byte[]? rowVersion, Actor actor)
    {
        var lowered = new List<string>();
        if (!await CanEditAsync(actor)) return (Result.Fail(NotAllowed), lowered);
        if (await BlockedAsync(actor) is { } blocked) return (blocked, lowered);
        if (rowVersion is null) return (Result.Fail("Reload the page and try again."), lowered);
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var header = await db.SubBudgets.FirstOrDefaultAsync(h => h.SubBudgetId == id);
        if (header is null) return (Result.Fail(Gone), lowered);
        if (header.Status != SubBudgetStatus.Closed) return (Result.Fail("Only a closed sub-budget can be reopened."), lowered);

        var lines = await db.SubBudgetLines.Where(s => s.SubBudgetId == id).ToListAsync();
        var masterIds = lines.Select(l => l.BudgetLineId).ToList();
        var masters = await db.BudgetLines.Where(b => masterIds.Contains(b.BudgetLineId)).ToDictionaryAsync(b => b.BudgetLineId);
        var positions = await MasterBudget.PositionsAsync(db, masters.Values.ToList(), id);
        foreach (var l in lines)
        {
            var used = l.CommittedAmount + l.SpentAmount;
            var most = Math.Max(used, positions[l.BudgetLineId].NotAllocated);
            if (l.Amount > most)
            {
                lowered.Add($"{masters[l.BudgetLineId].BudgetCode} from {l.Amount:N2} to {most:N2}");
                l.Amount = most;
            }
        }

        db.Entry(header).Property(h => h.RowVersion).OriginalValue = rowVersion;
        header.Status = SubBudgetStatus.Open;
        header.UpdatedAt = DateTime.Now;
        Touch(db, masters.Values);
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, lowered);
        await tx.CommitAsync();
        return (Result.Success(), lowered);
    }

    /// <summary>Only a draft can be deleted: it has never been offered on a document.</summary>
    public async Task<Result> DeleteAsync(int id, Actor actor)
    {
        if (!await CanEditAsync(actor)) return Result.Fail(NotAllowed);
        if (await BlockedAsync(actor) is { } blocked) return blocked;
        await using var db = await factory.CreateDbContextAsync();
        var header = await db.SubBudgets.FirstOrDefaultAsync(h => h.SubBudgetId == id);
        if (header is null) return Result.Success();
        if (header.Status != SubBudgetStatus.Draft) return Result.Fail("Only a draft can be deleted. Close the sub-budget instead.");
        db.SubBudgets.Remove(header);   // its lines are removed by the database
        return await db.TrySaveAsync();
    }
}
