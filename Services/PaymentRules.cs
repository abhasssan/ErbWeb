using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>What can be paid on an order and when an order counts as paid. Shared by vouchers and goods receipts.</summary>
public static class PaymentRules
{
    /// <summary>Voucher statuses that use up the payable amount of an item (a draft does not).</summary>
    public static readonly string[] CountedStatuses = ["InApproval", "Approved", "Paid", "Closed"];

    public static readonly string[] PaidStatuses = ["Paid", "Closed"];

    /// <summary>PO statuses a voucher can be made for.</summary>
    public static readonly string[] PayablePoStatuses = ["Issued", "PartiallyDelivered", "Delivered", "Invoiced"];

    /// <summary>Most that can be paid for an item: agreed value on a PO, actual value on a direct purchase.</summary>
    public static decimal Payable(PurchaseDocument doc, PurchaseDocumentItem item) =>
        doc.DocType == "PO" ? BudgetCommitments.Agreed(item) : BudgetCommitments.Actual(item);

    /// <summary>Price used to value goods received: agreed price on a PO, actual price on a direct purchase.</summary>
    public static decimal UnitPrice(PurchaseDocument doc, PurchaseDocumentItem item) =>
        doc.DocType == "PO" ? item.AgreedUnitPrice ?? item.EstimatedUnitPrice : item.ActualUnitPrice ?? 0m;

    public static bool IsPayable(PurchaseDocument doc) =>
        (doc.DocType == "PO" && PayablePoStatuses.Contains(doc.Status))
        || (doc.DocType == "PR" && doc.PayableType == "DP" && doc.Status == "Purchased");

    /// <summary>Amount already claimed by other vouchers, by item. <paramref name="statuses"/> chooses which vouchers count.</summary>
    public static async Task<Dictionary<int, decimal>> ClaimedByItemAsync(ErbDbContext db, int documentId, int excludePvId, string[] statuses)
    {
        var rows = await (from l in db.PaymentVoucherLines.AsNoTracking()
                          join v in db.PaymentVouchers.AsNoTracking() on l.PVId equals v.PVId
                          where l.DocumentId == documentId && l.ItemId != null && v.PVId != excludePvId && statuses.Contains(v.Status)
                          select new { ItemId = l.ItemId!.Value, l.Amount }).ToListAsync();
        return rows.GroupBy(r => r.ItemId).ToDictionary(g => g.Key, g => g.Sum(r => r.Amount));
    }

    /// <summary>
    /// After a payment or a receipt: a PO that is delivered and fully paid becomes Paid; a direct purchase that is
    /// fully paid and fully received becomes Closed. Works on the tracked entities, so unsaved changes count.
    /// </summary>
    public static async Task RefreshStatusAsync(ErbDbContext db, PurchaseDocument doc)
    {
        var items = await db.PurchaseDocumentItems.Where(i => i.DocumentId == doc.DocumentId).ToListAsync();
        var paid = await ClaimedByItemAsync(db, doc.DocumentId, 0, PaidStatuses);
        var payable = items.Where(i => Payable(doc, i) > 0).ToList();
        if (payable.Count == 0 || payable.Any(i => paid.GetValueOrDefault(i.ItemId) < Payable(doc, i))) return;

        if (doc.DocType == "PO" && doc.Status is "Delivered" or "Invoiced")
        {
            doc.Status = "Paid";
            doc.UpdatedAt = DateTime.Now;
        }
        else if (doc.DocType == "PR" && doc.Status == "Purchased"
                 && payable.All(i => (i.ReceivedQuantity ?? 0m) >= ItemUnits.Bought(i)))
        {
            doc.Status = "Closed";
            doc.UpdatedAt = DateTime.Now;
        }
    }
}
