using System.Globalization;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>
/// Assets bought on a voucher (alter_25). The person preparing a request or order marks an item as a fixed asset and chooses
/// its category and owner. When the voucher is paid, each unit of such an item becomes one asset in the register, with the
/// cost, supplier, project, budget line, office and voucher filled in; someone then adds the serial number and custodian.
/// The journal entry of the voucher debits the category's asset account for organisation-owned assets (AccountingService).
/// </summary>
public static class VoucherAssets
{
    /// <summary>More units than this on one line make a single asset for the whole line (e.g. 500 chairs).</summary>
    public const int MaxAssetsPerLine = 200;

    public const string Organisation = "Organisation";
    public const string Donor = "Donor";
    public static readonly string[] Owners = [Organisation, Donor];

    /// <summary>
    /// Adds the assets of a voucher being paid to the context (the caller saves). Lines that already have assets are skipped,
    /// so running it twice adds nothing. <paramref name="officeId"/>: the office of the order, where the assets will be.
    /// </summary>
    public static async Task<int> AddForPaymentAsync(ErbDbContext db, PaymentVoucher pv, IReadOnlyList<PaymentVoucherLine> lines,
                                                     int? officeId, int userId)
    {
        var itemIds = lines.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).Distinct().ToList();
        if (itemIds.Count == 0) return 0;
        var items = await db.PurchaseDocumentItems.AsNoTracking()
            .Where(i => itemIds.Contains(i.ItemId) && i.AssetCategoryId != null)
            .ToDictionaryAsync(i => i.ItemId);
        if (items.Count == 0) return 0;

        var lineIds = lines.Select(l => l.PVLineId).ToList();
        var done = (await db.FixedAssets.AsNoTracking().Where(a => a.PVLineId != null && lineIds.Contains(a.PVLineId.Value))
            .Select(a => a.PVLineId!.Value).Distinct().ToListAsync()).ToHashSet();
        var categories = await db.AssetCategories.AsNoTracking().ToDictionaryAsync(c => c.CategoryId);
        var budgetIds = lines.Select(l => l.BudgetLineId).Distinct().ToList();
        var projects = await db.BudgetLines.AsNoTracking().Where(b => budgetIds.Contains(b.BudgetLineId))
            .ToDictionaryAsync(b => b.BudgetLineId, b => b.ProjectId);

        var purchaseDate = pv.PaymentDate ?? pv.PVDate;
        var (prefix, next) = await TagStartAsync(db, purchaseDate.Year);
        var added = 0;

        foreach (var line in lines.OrderBy(l => l.PVLineId))
        {
            if (line.ItemId is not int itemId || !items.TryGetValue(itemId, out var item) || done.Contains(line.PVLineId)) continue;
            if (line.Amount <= 0) continue;
            var category = categories[item.AssetCategoryId!.Value];

            var count = Count(line, item);
            var each = Math.Round(line.Amount / count, 2, MidpointRounding.AwayFromZero);
            var name = item.ItemDescription.Trim();
            if (name.Length > 200) name = name[..200];

            for (var k = 1; k <= count; k++)
            {
                var cost = k < count ? each : line.Amount - each * (count - 1);   // the last unit takes the rounding
                db.FixedAssets.Add(new FixedAsset
                {
                    AssetTag = prefix + (next++).ToString("D4", CultureInfo.InvariantCulture),
                    AssetName = name,
                    CategoryId = category.CategoryId,
                    PurchaseDate = purchaseDate,
                    Cost = cost,
                    Currency = pv.Currency.Trim(),
                    ExchangeRate = line.ExchangeRate,
                    SalvageValue = 0m,
                    UsefulLifeMonths = category.DefaultUsefulLifeMonths,
                    SupplierId = pv.SupplierId,
                    ProjectId = projects.GetValueOrDefault(line.BudgetLineId),
                    BudgetLineId = line.BudgetLineId,
                    PVId = pv.PVId,
                    PVLineId = line.PVLineId,
                    LocationId = officeId,
                    OwnershipType = item.AssetOwnership ?? Organisation,
                    Condition = "New",
                    Status = "Active",
                    Notes = $"Made from payment voucher {pv.PVNumber}" + (count > 1 ? $", unit {k} of {count}" : "")
                            + ". Add the serial number and the custodian.",
                    CreatedById = userId,
                    CreatedAt = DateTime.Now
                });
                added++;
            }
        }
        return added;
    }

    /// <summary>One asset per unit paid, when the units are a whole number up to <see cref="MaxAssetsPerLine"/>; else one asset.</summary>
    public static int Count(PaymentVoucherLine line, PurchaseDocumentItem item)
    {
        var units = line.PaidQuantity
                    ?? (item.ActualQuantity is decimal bought ? ItemUnits.Total(bought, item.ActualFrequency ?? 1m) : ItemUnits.Requested(item));
        return units >= 1 && units <= MaxAssetsPerLine && units == Math.Floor(units) ? (int)units : 1;
    }

    /// <summary>The tag prefix of the year and the next free number (FA-2026-0001, ...).</summary>
    private static async Task<(string Prefix, int Next)> TagStartAsync(ErbDbContext db, int year)
    {
        var prefix = $"FA-{year}-";
        var tags = await db.FixedAssets.AsNoTracking().Where(a => a.AssetTag.StartsWith(prefix)).Select(a => a.AssetTag).ToListAsync();
        var max = tags.Select(t => int.TryParse(t.AsSpan(prefix.Length), out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return (prefix, max + 1);
    }

    /// <summary>The text of an item's asset choice, for documents: "Fixed asset: Vehicles (organisation)".</summary>
    public static string? Describe(int? categoryId, string? ownership, IReadOnlyDictionary<int, string> categoryNames) =>
        categoryId is int id
            ? $"Fixed asset: {categoryNames.GetValueOrDefault(id, "?")} ({(ownership == Donor ? "donor-owned" : "organisation")})"
            : null;
}
