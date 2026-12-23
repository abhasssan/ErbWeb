using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>The budget line lists and labels the document screens share.</summary>
public static class BudgetLookups
{
    /// <summary>
    /// The office whose sub-budgets a user may take money from, or null for all of them. Staff of a branch office use the
    /// sub-budgets of their office and those for every office; the main office, administrators and users without an office use all.
    /// </summary>
    public static async Task<int?> SubBudgetOfficeAsync(ErbDbContext db, int userId)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.UserId == userId)
            .Select(u => new { u.LocationId, IsAdmin = u.Role.RoleName == "Administrator" }).FirstOrDefaultAsync();
        if (user is null || user.IsAdmin || user.LocationId is not int office) return null;
        return await db.Locations.AsNoTracking().AnyAsync(l => l.LocationId == office && l.IsMainOffice) ? null : office;
    }

    /// <summary>The refusal when a document takes money from another office's sub-budget, or null.</summary>
    public static string? OtherOffice(BudgetLineOption choice, int? office, string label) =>
        office is int mine && choice.OfficeId is int theirs && theirs != mine
            ? $"{label}: sub-budget \"{choice.SubBudgetName}\" belongs to another office. Choose a line of your office's sub-budgets."
            : null;

    /// <summary>
    /// Lines of open sub-budgets, plus the lines in <paramref name="include"/> whatever the status of their sub-budget.
    /// Optionally only one currency and one project, and only the sub-budgets of one office (and those for every office):
    /// see <see cref="SubBudgetOfficeAsync"/>. The lines in <paramref name="include"/> are always there.
    /// </summary>
    public static async Task<List<BudgetLineOption>> SubBudgetLinesAsync(ErbDbContext db, List<int> include, string? currency, int? projectId,
                                                                          int excludeDocumentId = 0, int? officeId = null)
    {
        var query = from s in db.SubBudgetLines.AsNoTracking()
                    join h in db.SubBudgets.AsNoTracking() on s.SubBudgetId equals h.SubBudgetId
                    join b in db.BudgetLines.AsNoTracking() on s.BudgetLineId equals b.BudgetLineId
                    join p in db.Projects.AsNoTracking() on b.ProjectId equals p.ProjectId
                    where h.Status == SubBudgetStatus.Open || include.Contains(s.SubBudgetLineId)
                    select new { s, h, b, p.ProjectCode, p.DonorId };
        if (currency is not null) query = query.Where(x => x.b.Currency == currency);
        if (projectId is int pid) query = query.Where(x => x.b.ProjectId == pid);
        if (officeId is int office)
            query = query.Where(x => x.h.LocationId == null || x.h.LocationId == office || include.Contains(x.s.SubBudgetLineId));
        var rows = await query.ToListAsync();
        var units = await db.Units.AsNoTracking().ToDictionaryAsync(u => u.UnitId, u => u.UnitName);
        var used = await UsedUnitsAsync(db, rows.Select(x => x.b.BudgetLineId).Distinct().ToList(), excludeDocumentId);

        return rows
            .OrderBy(x => x.ProjectCode).ThenBy(x => x.h.BudgetYear).ThenBy(x => x.h.BudgetQuarter)
            .ThenBy(x => x.h.SubBudgetName).ThenBy(x => x.b.BudgetCode)
            .Select(x => new BudgetLineOption
            {
                BudgetLineId = x.b.BudgetLineId, SubBudgetLineId = x.s.SubBudgetLineId,
                SubBudgetId = x.h.SubBudgetId, SubBudgetName = x.h.SubBudgetName, OfficeId = x.h.LocationId, Status = x.h.Status,
                ProjectCode = x.ProjectCode, BudgetCode = x.b.BudgetCode, BudgetGroup = x.b.BudgetGroup,
                SubActivity = x.b.SubActivity, Activity = x.b.Activity, Description = x.b.Description, Currency = x.b.Currency.Trim(),
                ExchangeRate = x.b.ExchangeRate, DonorId = x.DonorId,
                Unit = x.b.UnitId is int u ? units.GetValueOrDefault(u) : null, UnitCost = x.b.UnitCost,
                BudgetedQty = x.b.UnitQuantity is decimal q ? q * (x.b.Duration ?? 1m) : null,
                UsedQty = used.GetValueOrDefault(x.b.BudgetLineId),
                Available = x.h.Status == SubBudgetStatus.Open ? x.s.Amount - x.s.CommittedAmount - x.s.SpentAmount : 0m
            }).ToList();
    }

    /// <summary>
    /// Units (quantity x frequency) used on each master budget line: items of requests that were submitted and not rejected or
    /// cancelled, and items of orders made without a request. Worked out each time; nothing is stored.
    /// </summary>
    public static async Task<Dictionary<int, decimal>> UsedUnitsAsync(ErbDbContext db, List<int> budgetLineIds, int excludeDocumentId = 0)
    {
        if (budgetLineIds.Count == 0) return new Dictionary<int, decimal>();
        var rows = await (from i in db.PurchaseDocumentItems.AsNoTracking()
                          join d in db.PurchaseDocuments.AsNoTracking() on i.DocumentId equals d.DocumentId
                          where budgetLineIds.Contains(i.BudgetLineId) && d.DocumentId != excludeDocumentId
                                && d.Status != "Draft" && d.Status != "Rejected" && d.Status != "Cancelled"
                                && (d.DocType == "PR" || i.SourceItemId == null)
                          select new { i.BudgetLineId, i.Quantity, i.Frequency }).ToListAsync();
        return rows.GroupBy(r => r.BudgetLineId).ToDictionary(g => g.Key, g => g.Sum(r => r.Quantity * r.Frequency));
    }

    /// <summary>
    /// What a request asks for beyond its budget lines: money beyond what is left on each sub-budget line, and units beyond
    /// the budgeted quantity (unit quantity x duration) of each master line. Null when nothing is over. Used as a warning only.
    /// </summary>
    public static async Task<string?> OverBudgetNoteAsync(ErbDbContext db, int documentId, List<PurchaseDocumentItem> items)
    {
        var subIds = items.Where(i => i.SubBudgetLineId != null).Select(i => i.SubBudgetLineId!.Value).Distinct().ToList();
        if (subIds.Count == 0) return null;
        var options = (await SubBudgetLinesAsync(db, subIds, null, null, documentId))
            .Where(o => o.SubBudgetLineId is int s && subIds.Contains(s)).ToList();
        var notes = new List<string>();
        foreach (var o in options)
        {
            var need = items.Where(i => i.SubBudgetLineId == o.SubBudgetLineId).Sum(BudgetCommitments.Estimated);
            if (need > o.Available)
                notes.Add($"{o.BudgetCode}: {need:N2} {o.Currency} asked, {Math.Max(0m, o.Available):N2} left");
        }
        foreach (var o in options.Where(o => o.BudgetedQty != null).GroupBy(o => o.BudgetLineId).Select(g => g.First()))
        {
            var units = items.Where(i => i.BudgetLineId == o.BudgetLineId && i.SubBudgetLineId != null && i.SourceItemId == null)
                             .Sum(ItemUnits.Requested);
            if (units > 0 && units > o.RemainingQty)
                notes.Add($"{o.BudgetCode}: {units:0.##} units asked, {Math.Max(0m, o.RemainingQty ?? 0m):0.##} left of {o.BudgetedQty:0.##}");
        }
        if (notes.Count == 0) return null;
        var note = "Over budget. " + string.Join("; ", notes) + ".";
        return note.Length <= 1000 ? note : note[..997] + "...";
    }

    /// <summary>Sub-budget name by sub-budget line id.</summary>
    public static async Task<Dictionary<int, string>> SubBudgetNamesAsync(ErbDbContext db, IEnumerable<int?> subBudgetLineIds)
    {
        var ids = subBudgetLineIds.Where(i => i != null).Select(i => i!.Value).Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, string>();
        return await (from s in db.SubBudgetLines.AsNoTracking()
                      join h in db.SubBudgets.AsNoTracking() on s.SubBudgetId equals h.SubBudgetId
                      where ids.Contains(s.SubBudgetLineId)
                      select new { s.SubBudgetLineId, h.SubBudgetName }).ToDictionaryAsync(x => x.SubBudgetLineId, x => x.SubBudgetName);
    }

    /// <summary>"PROJECT / CODE", followed by the sub-budget's name when there is one.</summary>
    public static string Label(string lineLabel, Dictionary<int, string> subBudgetNames, int? subBudgetLineId) =>
        subBudgetLineId is int id && subBudgetNames.TryGetValue(id, out var name) ? $"{lineLabel} [{name}]" : lineLabel;

    /// <summary>The label of each item's saved budget line, by item id.</summary>
    public static async Task<Dictionary<int, string>> ItemLabelsAsync(ErbDbContext db, List<PurchaseDocumentItem> items)
    {
        var ids = items.Select(i => i.BudgetLineId).Distinct().ToList();
        var lines = await (from b in db.BudgetLines.AsNoTracking()
                           join p in db.Projects.AsNoTracking() on b.ProjectId equals p.ProjectId
                           where ids.Contains(b.BudgetLineId)
                           select new { b.BudgetLineId, Label = p.ProjectCode + " / " + b.BudgetCode }).ToDictionaryAsync(x => x.BudgetLineId, x => x.Label);
        var names = await SubBudgetNamesAsync(db, items.Select(i => i.SubBudgetLineId));
        return items.ToDictionary(i => i.ItemId, i => Label(lines.GetValueOrDefault(i.BudgetLineId, ""), names, i.SubBudgetLineId));
    }
}
