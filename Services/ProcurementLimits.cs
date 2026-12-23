using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>
/// Amount limits per procurement method (alter_23). A method may have a lowest and a highest purchase order total,
/// in the base currency (Accounting settings); either may be empty. The highest amount itself is allowed.
/// An order in another currency is converted with the exchange rates of its budget lines (base-currency units for
/// 1 unit of the order's currency). A total outside the limits is a warning only: nothing is blocked.
/// </summary>
public static class ProcurementLimits
{
    /// <summary>The method's limits in words, e.g. "up to 5,000.00 USD"; null when it has none.</summary>
    public static string? RangeText(decimal? min, decimal? max, string baseCurrency) => (min, max) switch
    {
        (null, null) => null,
        (decimal lo, null) => $"{lo:N2} {baseCurrency} or more",
        (null, decimal hi) => $"up to {hi:N2} {baseCurrency}",
        (decimal lo, decimal hi) => $"from {lo:N2} to {hi:N2} {baseCurrency}"
    };

    public static string? RangeText(ProcurementMethod m, string baseCurrency) => RangeText(m.MinAmount, m.MaxAmount, baseCurrency);

    /// <summary>
    /// The warning for an order of <paramref name="total"/> in <paramref name="currency"/> under method <paramref name="m"/>,
    /// or null when it is within the limits, the method has no limits, or there is nothing to compare yet.
    /// <paramref name="rateToBase"/>: base-currency units for 1 unit of <paramref name="currency"/>; ignored when they are the same.
    /// </summary>
    public static string? Check(ProcurementMethod? m, decimal total, string? currency, decimal? rateToBase, string baseCurrency)
    {
        if (m is null || (m.MinAmount is null && m.MaxAmount is null)) return null;
        currency = (currency ?? "").Trim();
        baseCurrency = baseCurrency.Trim();
        if (currency.Length == 0 || total <= 0m) return null;   // no items on a budget line yet

        var range = RangeText(m, baseCurrency);
        decimal totalBase;
        string amount;
        if (string.Equals(currency, baseCurrency, StringComparison.OrdinalIgnoreCase))
        {
            totalBase = total;
            amount = $"{total:N2} {baseCurrency}";
        }
        else
        {
            if (rateToBase is not decimal rate || rate <= 0m)
                return $"The total of this order ({total:N2} {currency}) cannot be compared with the limits of the method \"{m.MethodName}\" " +
                       $"({range}): its budget lines have no exchange rate to {baseCurrency}.";
            totalBase = Math.Round(total * rate, 2, MidpointRounding.AwayFromZero);
            amount = $"{total:N2} {currency} (about {totalBase:N2} {baseCurrency} at the budget lines' exchange rate)";
        }

        if (m.MinAmount is decimal min && totalBase < min)
            return $"The total of this order, {amount}, is below the limit of the procurement method \"{m.MethodName}\" ({range}). " +
                   "Check that this is the right method.";
        if (m.MaxAmount is decimal max && totalBase > max)
            return $"The total of this order, {amount}, is above the limit of the procurement method \"{m.MethodName}\" ({range}). " +
                   "A method for larger amounts is normally needed.";
        return null;
    }

    /// <summary>
    /// The exchange rate of an order's lines to the base currency: the rates of its budget lines, weighted by the line totals.
    /// Null when no line has a budget line.
    /// </summary>
    public static decimal? WeightedRate(IEnumerable<(decimal Amount, decimal? Rate)> lines)
    {
        var known = lines.Where(l => l.Rate is > 0m).ToList();
        if (known.Count == 0) return null;
        var weight = known.Sum(l => Math.Abs(l.Amount));
        if (weight == 0m) return known[0].Rate;
        return known.Sum(l => Math.Abs(l.Amount) * l.Rate!.Value) / weight;
    }

    public static async Task<string> BaseCurrencyAsync(ErbDbContext db)
    {
        var value = await db.AccountingSettings.AsNoTracking().Select(s => s.BaseCurrency).FirstOrDefaultAsync();
        return string.IsNullOrWhiteSpace(value) ? "USD" : value.Trim();
    }

    /// <summary>The warning for a saved purchase order, from what is in the database now; null for anything else.</summary>
    public static async Task<string?> WarningAsync(ErbDbContext db, int documentId)
    {
        var doc = await db.PurchaseDocuments.AsNoTracking()
            .Where(d => d.DocumentId == documentId && d.DocType == "PO")
            .Select(d => new { d.Currency, Total = d.TotalAmount ?? d.TotalEstimatedAmount })
            .FirstOrDefaultAsync();
        if (doc is null) return null;
        var method = await (from p in db.ProcurementDetails.AsNoTracking()
                            join m in db.ProcurementMethods.AsNoTracking() on p.MethodId equals m.MethodId
                            where p.DocumentId == documentId
                            select m).FirstOrDefaultAsync();
        if (method is null || (method.MinAmount is null && method.MaxAmount is null)) return null;

        var lines = await (from i in db.PurchaseDocumentItems.AsNoTracking()
                           join b in db.BudgetLines.AsNoTracking() on i.BudgetLineId equals b.BudgetLineId
                           where i.DocumentId == documentId
                           select new { i.Quantity, i.Frequency, Price = i.AgreedUnitPrice ?? i.EstimatedUnitPrice, b.ExchangeRate })
                          .ToListAsync();
        var rate = WeightedRate(lines.Select(l => (Money.Line(ItemUnits.Total(l.Quantity, l.Frequency), l.Price), (decimal?)l.ExchangeRate)));
        return Check(method, doc.Total, doc.Currency, rate, await BaseCurrencyAsync(db));
    }
}
