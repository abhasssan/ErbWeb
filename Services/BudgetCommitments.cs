using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

public static class Money
{
    /// <summary>Line total rounded to 2 decimals, the way it is shown and stored.</summary>
    public static decimal Line(decimal quantity, decimal price) =>
        Math.Round(quantity * price, 2, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Where an amount sits: a line of the project's master budget and the sub-budget line it was taken from.
/// SubBudgetLineId is empty only on documents made before sub-budgets existed.
/// </summary>
public readonly record struct BudgetKey(int BudgetLineId, int? SubBudgetLineId);

public static class SubBudgetStatus
{
    public const string Draft = "Draft";
    public const string Open = "Open";
    public const string Closed = "Closed";
}

/// <summary>How much of one master budget line is taken.</summary>
/// <param name="InSubBudgets">Reserved by sub-budgets: the full amount of a draft or open one, only what was used of a closed one.</param>
/// <param name="UsedOutside">Committed and spent by documents that have no sub-budget (made before sub-budgets).</param>
public readonly record struct MasterPosition(decimal Approved, decimal InSubBudgets, decimal UsedOutside)
{
    /// <summary>What can still be put into sub-budgets.</summary>
    public decimal NotAllocated => Approved - InSubBudgets - UsedOutside;
}

public static class MasterBudget
{
    /// <summary>What one sub-budget line takes from its master line.</summary>
    public static decimal Reserved(string status, decimal amount, decimal committed, decimal spent) =>
        status == SubBudgetStatus.Closed ? committed + spent : Math.Max(amount, committed + spent);

    /// <summary>
    /// The position of each master line as saved in the database. With <paramref name="excludeSubBudgetId"/> that
    /// sub-budget's own reservation is left out (what it can use itself).
    /// </summary>
    public static async Task<Dictionary<int, MasterPosition>> PositionsAsync(ErbDbContext db, IReadOnlyCollection<BudgetLine> masters,
                                                                              int excludeSubBudgetId = 0)
    {
        var ids = masters.Select(m => m.BudgetLineId).ToList();
        var rows = await (from s in db.SubBudgetLines.AsNoTracking()
                          join h in db.SubBudgets.AsNoTracking() on s.SubBudgetId equals h.SubBudgetId
                          where ids.Contains(s.BudgetLineId)
                          select new { s.BudgetLineId, s.SubBudgetId, s.Amount, s.CommittedAmount, s.SpentAmount, h.Status }).ToListAsync();
        var byLine = rows.ToLookup(r => r.BudgetLineId);
        return masters.ToDictionary(m => m.BudgetLineId, m =>
        {
            var used = byLine[m.BudgetLineId].Sum(r => r.CommittedAmount + r.SpentAmount);
            var reserved = byLine[m.BudgetLineId].Where(r => r.SubBudgetId != excludeSubBudgetId)
                .Sum(r => Reserved(r.Status, r.Amount, r.CommittedAmount, r.SpentAmount));
            return new MasterPosition(m.ApprovedAmount, reserved, Math.Max(0m, m.CommittedAmount + m.SpentAmount - used));
        });
    }
}

/// <summary>
/// Budget rules for purchase requests and orders. Amounts are in the budget line's own currency.
/// Money is taken from a sub-budget line, and the same amount is recorded on its master budget line, so the
/// master line's Committed and Spent always include everything used through its sub-budgets.
///   PR approved            : Committed += estimated value of the PR items
///   PO issued              : the PR's commitment for the ordered quantities is released, then the agreed value is committed
///   PR recorded as bought  : the estimate is replaced by the actual value
///   Cancelled              : the commitment held by the document is released again
///   PV paid                : Spent up, Committed down (payment voucher service)
/// </summary>
public static class BudgetCommitments
{
    /// <summary>PO statuses in which the order has been placed, so its quantities count as ordered.</summary>
    public static readonly string[] OrderedPoStatuses = ["Issued", "PartiallyDelivered", "Delivered", "Invoiced", "Paid", "Closed"];

    /// <summary>PO statuses in which the order still holds a commitment.</summary>
    public static readonly string[] CommittedPoStatuses = ["Issued", "PartiallyDelivered", "Delivered", "Invoiced"];

    // an item is worth quantity x frequency x unit price, rounded once
    public static decimal Estimated(PurchaseDocumentItem i) => Money.Line(ItemUnits.Requested(i), i.EstimatedUnitPrice);
    public static decimal Agreed(PurchaseDocumentItem i) => Money.Line(ItemUnits.Requested(i), i.AgreedUnitPrice ?? i.EstimatedUnitPrice);
    public static decimal Actual(PurchaseDocumentItem i) =>
        i.ActualQuantity is not null && i.ActualUnitPrice is decimal p ? Money.Line(ItemUnits.Bought(i), p) : 0m;

    public static BudgetKey KeyOf(PurchaseDocumentItem i) => new(i.BudgetLineId, i.SubBudgetLineId);

    public static Dictionary<BudgetKey, decimal> SumByLine(IEnumerable<PurchaseDocumentItem> items, Func<PurchaseDocumentItem, decimal> amount) =>
        items.GroupBy(KeyOf).ToDictionary(g => g.Key, g => g.Sum(amount));

    /// <summary>What the document holds on the budget right now, by budget line.</summary>
    public static Dictionary<BudgetKey, decimal> HeldBy(PurchaseDocument doc, IEnumerable<PurchaseDocumentItem> items)
    {
        if (doc.DocType == "PR")
        {
            if (doc.Status == "Approved") return SumByLine(items, Estimated);
            if (doc.Status == "Purchased") return SumByLine(items, Actual);
        }
        else if (CommittedPoStatuses.Contains(doc.Status))
            return SumByLine(items, Agreed);
        return new Dictionary<BudgetKey, decimal>();
    }

    /// <summary>
    /// How much of the source PRs' commitment a PO takes over when it is issued, by budget line.
    /// For each PO item that comes from a PR item: the ordered units, quantity x frequency (at most what the PR item still
    /// has un-ordered after the other issued POs), times the PR's estimated price.
    /// </summary>
    public static async Task<Dictionary<BudgetKey, decimal>> PrPortionAsync(ErbDbContext db, int poId, List<PurchaseDocumentItem> poItems)
    {
        var result = new Dictionary<BudgetKey, decimal>();
        var sourceIds = poItems.Where(i => i.SourceItemId != null).Select(i => i.SourceItemId!.Value).Distinct().ToList();
        if (sourceIds.Count == 0) return result;

        var sources = await db.PurchaseDocumentItems.AsNoTracking().Where(i => sourceIds.Contains(i.ItemId)).ToListAsync();
        var sourceDocIds = sources.Select(s => s.DocumentId).Distinct().ToList();
        var approvedPrIds = await db.PurchaseDocuments.AsNoTracking()
            .Where(d => sourceDocIds.Contains(d.DocumentId) && d.DocType == "PR" && d.Status == "Approved")
            .Select(d => d.DocumentId).ToListAsync();

        var orderedElsewhere = await (from pi in db.PurchaseDocumentItems.AsNoTracking()
                                      join pd in db.PurchaseDocuments.AsNoTracking() on pi.DocumentId equals pd.DocumentId
                                      where pi.SourceItemId != null && sourceIds.Contains(pi.SourceItemId.Value)
                                            && pd.DocumentId != poId && OrderedPoStatuses.Contains(pd.Status)
                                      select new { Source = pi.SourceItemId!.Value, pi.Quantity, pi.Frequency }).ToListAsync();
        var ordered = orderedElsewhere.GroupBy(x => x.Source).ToDictionary(g => g.Key, g => g.Sum(x => ItemUnits.Total(x.Quantity, x.Frequency)));

        foreach (var item in poItems.Where(i => i.SourceItemId != null))
        {
            var src = sources.FirstOrDefault(s => s.ItemId == item.SourceItemId);
            if (src is null || !approvedPrIds.Contains(src.DocumentId)) continue;
            var already = ordered.GetValueOrDefault(src.ItemId);
            var take = Math.Min(ItemUnits.Requested(item), Math.Max(0m, ItemUnits.Requested(src) - already));
            if (take <= 0) continue;
            ordered[src.ItemId] = already + take;
            var key = KeyOf(src);
            result[key] = result.GetValueOrDefault(key) + Money.Line(take, src.EstimatedUnitPrice);
        }
        return result;
    }

    /// <summary>
    /// Releases <paramref name="release"/> and commits <paramref name="add"/> on the sub-budget lines and their master lines.
    /// With <paramref name="check"/> the change is refused when:
    ///   - a sub-budget line would go over its amount;
    ///   - more money would be taken from a sub-budget that is not open (replacing or lowering a commitment is allowed);
    ///   - a document without a sub-budget needs more than the part of the master line that is not allocated;
    ///   - a master line would go over its approved amount.
    /// With <paramref name="apply"/> false nothing is changed (a check only). Returns an error message or null.
    /// New spending that was never committed (settlement expenses, extra voucher charges) is checked the same way.
    /// </summary>
    public static async Task<string?> ApplyAsync(ErbDbContext db, Dictionary<BudgetKey, decimal> add, Dictionary<BudgetKey, decimal> release,
                                                 bool check, bool apply)
    {
        var keys = add.Keys.Union(release.Keys).ToList();
        if (keys.Count == 0) return null;

        // the master lines are read first: their RowVersion then protects the figures read after them
        var ids = keys.Select(k => k.BudgetLineId).Distinct().ToList();
        var lines = await db.BudgetLines.Where(b => ids.Contains(b.BudgetLineId)).ToDictionaryAsync(b => b.BudgetLineId);
        if (lines.Count != ids.Count) return "A budget line of this document no longer exists.";

        var subIds = keys.Where(k => k.SubBudgetLineId != null).Select(k => k.SubBudgetLineId!.Value).Distinct().ToList();
        var subLines = await db.SubBudgetLines.Where(s => subIds.Contains(s.SubBudgetLineId)).ToDictionaryAsync(s => s.SubBudgetLineId);
        if (subLines.Count != subIds.Count) return "A sub-budget line of this document no longer exists.";
        var headerIds = subLines.Values.Select(s => s.SubBudgetId).Distinct().ToList();
        var headers = await db.SubBudgets.AsNoTracking().Where(h => headerIds.Contains(h.SubBudgetId)).ToDictionaryAsync(h => h.SubBudgetId);
        if (keys.Any(k => k.SubBudgetLineId is int s && subLines[s].BudgetLineId != k.BudgetLineId))
            return "A sub-budget line does not match its budget line. Edit the document and choose the budget line again.";

        if (check)
        {
            var positions = await MasterBudget.PositionsAsync(db, lines.Values.ToList());
            foreach (var key in keys)
            {
                var addAmount = add.GetValueOrDefault(key);
                if (addAmount <= 0) continue;
                var released = release.GetValueOrDefault(key);
                var line = lines[key.BudgetLineId];
                var currency = line.Currency.Trim();
                if (key.SubBudgetLineId is int subId)
                {
                    var sub = subLines[subId];
                    var header = headers[sub.SubBudgetId];
                    if (header.Status != SubBudgetStatus.Open)
                    {
                        if (addAmount > released)
                            return $"Sub-budget \"{header.SubBudgetName}\" is {(header.Status == SubBudgetStatus.Closed ? "closed" : "not open yet")}, " +
                                   $"so no more money can be taken from it (line {line.BudgetCode}).";
                        continue;
                    }
                    var left = sub.Amount - sub.SpentAmount - Math.Max(0m, sub.CommittedAmount - released);
                    if (addAmount > left)
                        return $"Sub-budget \"{header.SubBudgetName}\", line {line.BudgetCode}: only {left:N2} {currency} available, but {addAmount:N2} is needed.";
                }
                else if (addAmount > released && addAmount - released > positions[key.BudgetLineId].NotAllocated)
                {
                    return $"This document has no sub-budget. Budget line {line.BudgetCode} has only {Math.Max(0m, positions[key.BudgetLineId].NotAllocated):N2} {currency} " +
                           $"outside the sub-budgets, but {addAmount - released:N2} more is needed.";
                }
            }
        }

        foreach (var id in ids)
        {
            var line = lines[id];
            var addAmount = add.Where(x => x.Key.BudgetLineId == id).Sum(x => x.Value);
            var released = release.Where(x => x.Key.BudgetLineId == id).Sum(x => x.Value);
            var afterRelease = Math.Max(0m, line.CommittedAmount - released);
            if (check && addAmount > 0)
            {
                var available = line.ApprovedAmount - line.SpentAmount - afterRelease;
                if (addAmount > available)
                    return $"Budget line {line.BudgetCode} has only {available:N2} {line.Currency.Trim()} available, but {addAmount:N2} is needed.";
            }
        }

        if (!apply) return null;
        foreach (var id in ids)
        {
            var addAmount = add.Where(x => x.Key.BudgetLineId == id).Sum(x => x.Value);
            var released = release.Where(x => x.Key.BudgetLineId == id).Sum(x => x.Value);
            lines[id].CommittedAmount = Math.Max(0m, lines[id].CommittedAmount - released) + addAmount;
        }
        foreach (var key in keys.Where(k => k.SubBudgetLineId != null))
        {
            var sub = subLines[key.SubBudgetLineId!.Value];
            sub.CommittedAmount = Math.Max(0m, sub.CommittedAmount - release.GetValueOrDefault(key)) + add.GetValueOrDefault(key);
        }
        return null;
    }
}
