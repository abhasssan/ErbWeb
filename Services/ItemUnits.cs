using ErbWeb.Data.Entities;

namespace ErbWeb.Services;

/// <summary>
/// Quantity and frequency. Total units = quantity x frequency, for example 2 vehicles x 6 = 12.
/// Orders from a request, goods receipts and payment vouchers count in total units.
/// </summary>
public static class ItemUnits
{
    private const decimal MaxQuantity = 999_999_999_999m;
    private const decimal MaxFrequency = 9_999_999.99m;      // DECIMAL(9,2)

    public static decimal Total(decimal quantity, decimal frequency) => quantity * frequency;

    /// <summary>Total units of a request or order item.</summary>
    public static decimal Requested(PurchaseDocumentItem i) => Total(i.Quantity, i.Frequency);

    /// <summary>Total units really bought on a direct purchase; 0 when the item was not bought.</summary>
    public static decimal Bought(PurchaseDocumentItem i) => Total(i.ActualQuantity ?? 0m, i.ActualFrequency ?? 1m);

    /// <summary>The units to be received and paid: ordered on a purchase order, bought on a direct purchase.</summary>
    public static decimal Ordered(PurchaseDocument doc, PurchaseDocumentItem i) => doc.DocType == "PO" ? Requested(i) : Bought(i);

    /// <summary>Returns what is wrong with a quantity and frequency, or null. The database has the same limits.</summary>
    public static string? Check(decimal quantity, decimal frequency)
    {
        if (quantity <= 0) return "the quantity must be more than zero.";
        if (frequency <= 0) return "the frequency must be more than zero.";
        if (quantity > MaxQuantity) return "the quantity is too large.";
        if (frequency > MaxFrequency) return "the frequency is too large.";
        if (Math.Round(quantity, 3) != quantity) return "use at most 3 decimals in the quantity.";
        if (Math.Round(frequency, 2) != frequency) return "use at most 2 decimals in the frequency.";
        if (quantity * frequency > MaxQuantity) return "quantity x frequency is too large.";
        if (Math.Round(quantity * frequency, 3) != quantity * frequency) return "quantity x frequency must have at most 3 decimals.";
        return null;
    }

    /// <summary>The warning when orders add up to more units than the request asked for, else null.</summary>
    public static string? OverRequest(string? request, string description, string? unit, decimal requested, decimal otherOrders, decimal thisOrder)
    {
        var over = otherOrders + thisOrder - requested;
        if (over <= 0 || thisOrder <= 0) return null;
        var others = otherOrders > 0 ? $" and other orders have {otherOrders:0.###}" : "";
        return $"{request} \"{description}\": the request asked for {requested:0.###} {unit}; this order has {thisOrder:0.###}{others}, " +
               $"so {over:0.###} more than requested.";
    }

    /// <summary>The warning when a receipt takes an item beyond the units ordered, else null.</summary>
    public static string? OverReceipt(ReceiptItemRow item, decimal accepted)
    {
        var over = item.ReceivedElsewhere + accepted - item.Ordered;
        if (over <= 0 || accepted <= 0) return null;
        var before = item.ReceivedElsewhere > 0 ? $" and other confirmed receipts have {item.ReceivedElsewhere:0.###}" : "";
        return $"Item {item.LineNumber} \"{item.Description}\": ordered {item.Ordered:0.###} {item.Unit}; this receipt accepts " +
               $"{accepted:0.###}{before}, so {over:0.###} more than ordered.";
    }

    /// <summary>The warning when an item's confirmed receipts add up to more than was ordered, else null.</summary>
    public static string? OverReceived(PurchaseDocument doc, PurchaseDocumentItem item)
    {
        var ordered = Ordered(doc, item);
        var over = (item.ReceivedQuantity ?? 0m) - ordered;
        return over <= 0 ? null
            : $"Item {item.LineNumber} \"{item.ItemDescription}\": received {item.ReceivedQuantity:0.###} {item.Unit}, " +
              $"ordered {ordered:0.###}, so {over:0.###} more than ordered.";
    }

    /// <summary>"2 Vehicle x 6 = 12", or "5 Piece" when the frequency is 1.</summary>
    public static string Describe(decimal quantity, decimal frequency, string? unit)
    {
        var first = string.IsNullOrWhiteSpace(unit) ? $"{quantity:0.###}" : $"{quantity:0.###} {unit}";
        return frequency == 1m ? first : $"{first} × {frequency:0.##} = {Total(quantity, frequency):0.###}";
    }

    /// <summary>
    /// Writes the units that are left of a request item as quantity and frequency: the same quantity for fewer times
    /// when that works out exactly, else fewer items for the same frequency, else the total with frequency 1.
    /// </summary>
    public static (decimal Quantity, decimal Frequency) Split(decimal quantity, decimal frequency, decimal left)
    {
        if (left == Total(quantity, frequency)) return (quantity, frequency);
        if (quantity > 0 && Fits(quantity, left / quantity, left)) return (quantity, left / quantity);
        if (frequency > 0 && Fits(left / frequency, frequency, left)) return (left / frequency, frequency);
        return (left, 1m);

        static bool Fits(decimal q, decimal f, decimal total) => Check(q, f) is null && q * f == total;
    }
}
