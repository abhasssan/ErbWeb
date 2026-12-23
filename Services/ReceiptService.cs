using System.Globalization;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>An order that goods can be received against.</summary>
public sealed record ReceivableDoc(int DocumentId, string DocNumber, string SourceType, string? Supplier, string Status);

/// <summary>
/// One item of an order. Quantities are total units (quantity x frequency): ordered (bought, on a direct purchase),
/// received on other confirmed receipts, and still outstanding (negative when more was received than ordered).
/// </summary>
/// <param name="OrderedAs">How the ordered units are made up, for example "2 Vehicle × 6 = 12".</param>
public sealed record ReceiptItemRow(int ItemId, int LineNumber, string Description, string? Unit, string OrderedAs,
                                    decimal Ordered, decimal ReceivedElsewhere, decimal Outstanding);

public sealed class GrLineEdit
{
    public int ItemId { get; set; }
    public decimal Accepted { get; set; }
    public decimal Rejected { get; set; }
    public string? Remarks { get; set; }
}

public sealed class GrEdit
{
    public int GRId { get; set; }
    public int DocumentId { get; set; }
    public DateOnly ReceiptDate { get; set; }
    public string? DeliveryNoteNumber { get; set; }
    public int? LocationId { get; set; }
    public string? Notes { get; set; }
    public byte[]? RowVersion { get; set; }
    public List<GrLineEdit> Lines { get; set; } = new();
}

public sealed record ReceiptListRow(int GRId, string GRNumber, string DocNumber, string? Supplier, DateOnly ReceiptDate,
                                    string ReceivedBy, string Status, int LineCount);

public sealed class ReceiptDetail
{
    public GoodsReceipt Receipt { get; set; } = null!;
    public List<GoodsReceiptLine> Lines { get; set; } = new();
    public string DocNumber { get; set; } = "";
    public string? Supplier { get; set; }
    public string ReceivedBy { get; set; } = "";
    /// <summary>Items of the order; "received elsewhere" leaves out this receipt.</summary>
    public List<ReceiptItemRow> Items { get; set; } = new();
    /// <summary>Items received beyond what was ordered. Shown to the reader; nothing is blocked.</summary>
    public List<string> QuantityWarnings { get; set; } = new();
}

/// <summary>
/// Goods receipts (أمر استلام). The receiver signs (confirms) the receipt; confirming adds the accepted
/// quantities to the items' ReceivedQuantity and moves a PO to PartiallyDelivered or Delivered.
/// </summary>
public sealed class ReceiptService(IDbContextFactory<ErbDbContext> factory, FileStore files)
{
    public const int MaxFilesPerReceipt = 10;

    // ============================================================ Reading

    /// <summary>POs that are issued (or partly delivered) and direct-purchase PRs that have been purchased.</summary>
    public async Task<List<ReceivableDoc>> GetReceivableDocumentsAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var docs = await db.PurchaseDocuments.AsNoTracking()
            .Where(d => (d.DocType == "PO" && (d.Status == "Issued" || d.Status == "PartiallyDelivered"))
                        || (d.DocType == "PR" && d.PayableType == "DP" && d.Status == "Purchased"))
            .OrderByDescending(d => d.DocumentId)
            .Select(d => new { d.DocumentId, d.DocNumber, d.PayableType, d.SupplierId, d.Status, d.LocationId })
            .ToListAsync();
        var scope = await LocationRules.ScopeAsync(db, userId);
        docs = docs.Where(d => scope.Allows(d.LocationId)).ToList();
        var suppliers = await db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.SupplierId, s => s.SupplierName);
        return docs.Select(d => new ReceivableDoc(d.DocumentId, d.DocNumber, (d.PayableType ?? "").Trim(),
                d.SupplierId is int s && suppliers.TryGetValue(s, out var n) ? n : null, d.Status)).ToList();
    }

    public async Task<List<ReceiptItemRow>> GetItemRowsAsync(int documentId, int userId, int excludeReceiptId = 0)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await OrderAllowedAsync(db, documentId, userId) ? await ItemRowsAsync(db, documentId, excludeReceiptId) : new();
    }

    private static async Task<List<ReceiptItemRow>> ItemRowsAsync(ErbDbContext db, int documentId, int excludeReceiptId)
    {
        var doc = await db.PurchaseDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.DocumentId == documentId);
        if (doc is null) return new();
        var items = await db.PurchaseDocumentItems.AsNoTracking()
            .Where(i => i.DocumentId == documentId).OrderBy(i => i.LineNumber).ToListAsync();
        var ids = items.Select(i => i.ItemId).ToList();
        var received = await (from l in db.GoodsReceiptLines
                              join g in db.GoodsReceipts on l.GRId equals g.GRId
                              where g.Status == "Confirmed" && g.GRId != excludeReceiptId && ids.Contains(l.ItemId)
                              group l by l.ItemId into grp
                              select new { ItemId = grp.Key, Qty = grp.Sum(x => x.AcceptedQuantity) })
                             .ToDictionaryAsync(x => x.ItemId, x => x.Qty);
        return items.Select(i =>
        {
            var before = received.TryGetValue(i.ItemId, out var q) ? q : 0m;
            var ordered = ItemUnits.Ordered(doc, i);
            var orderedAs = doc.DocType == "PO" ? ItemUnits.Describe(i.Quantity, i.Frequency, i.Unit)
                : i.ActualQuantity is decimal bought ? ItemUnits.Describe(bought, i.ActualFrequency ?? 1m, i.Unit)
                : "not bought";
            return new ReceiptItemRow(i.ItemId, i.LineNumber, i.ItemDescription, i.Unit, orderedAs, ordered, before, ordered - before);
        }).ToList();
    }

    public async Task<List<ReceiptListRow>> GetReceiptsAsync(string? status, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        IQueryable<GoodsReceipt> query = db.GoodsReceipts.AsNoTracking();
        if (!string.IsNullOrEmpty(status)) query = query.Where(g => g.Status == status);
        query = query.InScope(db, await LocationRules.ScopeAsync(db, userId));

        var rows = await query.OrderByDescending(g => g.GRId)
            .Select(g => new
            {
                g.GRId, g.GRNumber, g.DocumentId, g.SupplierId, g.ReceiptDate, g.ReceivedById, g.Status,
                Lines = db.GoodsReceiptLines.Count(l => l.GRId == g.GRId)
            })
            .Take(500)
            .ToListAsync();

        var docIds = rows.Select(r => r.DocumentId).Distinct().ToList();
        var docNumbers = await db.PurchaseDocuments.AsNoTracking().Where(d => docIds.Contains(d.DocumentId))
            .ToDictionaryAsync(d => d.DocumentId, d => d.DocNumber);
        var suppliers = await db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.SupplierId, s => s.SupplierName);
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);

        return rows.Select(r => new ReceiptListRow(r.GRId, r.GRNumber,
            docNumbers.TryGetValue(r.DocumentId, out var dn) ? dn : "",
            r.SupplierId is int s && suppliers.TryGetValue(s, out var sn) ? sn : null,
            r.ReceiptDate, users.TryGetValue(r.ReceivedById, out var un) ? un : "", r.Status, r.Lines)).ToList();
    }

    public async Task<ReceiptDetail?> GetReceiptAsync(int grId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var receipt = await db.GoodsReceipts.AsNoTracking().FirstOrDefaultAsync(g => g.GRId == grId);
        if (receipt is null || !await LocationRules.CanViewAsync(db, "GR", grId, userId)) return null;

        var detail = new ReceiptDetail
        {
            Receipt = receipt,
            Lines = await db.GoodsReceiptLines.AsNoTracking().Where(l => l.GRId == grId).OrderBy(l => l.GRLineId).ToListAsync(),
            DocNumber = await db.PurchaseDocuments.AsNoTracking().Where(d => d.DocumentId == receipt.DocumentId)
                .Select(d => d.DocNumber).FirstOrDefaultAsync() ?? "",
            ReceivedBy = await db.Users.AsNoTracking().Where(u => u.UserId == receipt.ReceivedById)
                .Select(u => u.FullName).FirstOrDefaultAsync() ?? "",
            Items = await ItemRowsAsync(db, receipt.DocumentId, grId)
        };
        if (receipt.Status != "Cancelled")
            detail.QuantityWarnings = detail.Items
                .Select(i => ItemUnits.OverReceipt(i, detail.Lines.Where(l => l.ItemId == i.ItemId).Sum(l => l.AcceptedQuantity)))
                .OfType<string>().ToList();
        if (receipt.SupplierId is int supplierId)
            detail.Supplier = await db.Suppliers.AsNoTracking().Where(s => s.SupplierId == supplierId)
                .Select(s => s.SupplierName).FirstOrDefaultAsync();
        return detail;
    }

    // ============================================================ Draft: save and delete

    public async Task<(Result Result, int GRId)> SaveDraftAsync(GrEdit input, int userId, bool isManager)
    {
        if (input.ReceiptDate == default) return (Result.Fail("Enter the receipt date."), 0);
        if (input.ReceiptDate > DateOnly.FromDateTime(DateTime.Today.AddDays(1)))
            return (Result.Fail("The receipt date cannot be in the future."), 0);
        var lines = input.Lines.Where(l => l.Accepted != 0 || l.Rejected != 0).ToList();
        if (lines.Count == 0) return (Result.Fail("Enter the quantity received for at least one item."), 0);
        if (lines.GroupBy(l => l.ItemId).Any(g => g.Count() > 1)) return (Result.Fail("An item appears twice."), 0);

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        // the order must be open for receiving
        var doc = await db.PurchaseDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.DocumentId == input.DocumentId);
        if (doc is null) return (Result.Fail("The order no longer exists."), 0);
        if (!IsReceivable(doc)) return (Result.Fail("This order is not open for receiving."), 0);
        if (input.ReceiptDate < doc.DocDate)
            return (Result.Fail($"The receipt date cannot be before the date of {doc.DocNumber} ({doc.DocDate:yyyy-MM-dd})."), 0);
        if (!await OrderAllowedAsync(db, doc.DocumentId, userId)) return (Result.Fail(LocationRules.Refused), 0);

        var rows = await ItemRowsAsync(db, input.DocumentId, input.GRId);
        var error = ValidateLines(lines, rows);
        if (error is not null) return (Result.Fail(error), 0);

        GoodsReceipt entity;
        if (input.GRId == 0)
        {
            entity = new GoodsReceipt
            {
                DocumentId = doc.DocumentId,
                SourceType = (doc.PayableType ?? "PO").Trim(),
                SupplierId = doc.SupplierId,
                ReceivedById = userId,
                Status = "Draft"
            };
        }
        else
        {
            var existing = await db.GoodsReceipts.FirstOrDefaultAsync(g => g.GRId == input.GRId);
            if (existing is null) return (Result.Fail("This receipt no longer exists."), 0);
            if (existing.Status != "Draft") return (Result.Fail("Only a draft can be edited."), 0);
            if (existing.ReceivedById != userId && !isManager) return (Result.Fail("Only the person who started this receipt can edit it."), 0);
            if (existing.DocumentId != input.DocumentId) return (Result.Fail("The order of a receipt cannot change."), 0);
            entity = existing;
            db.Entry(entity).Property(g => g.RowVersion).OriginalValue = input.RowVersion!;
            entity.UpdatedAt = DateTime.Now;
        }
        entity.ReceiptDate = input.ReceiptDate;
        entity.DeliveryNoteNumber = Clean(input.DeliveryNoteNumber);
        entity.LocationId = input.LocationId;
        entity.Notes = Clean(input.Notes);

        // number: highest existing + 1; a clash with another user saving at the same moment is retried
        if (input.GRId == 0)
        {
            var prefix = $"GR-{DateTime.Now.Year}-";
            var numbers = await db.GoodsReceipts.AsNoTracking().Where(g => g.GRNumber.StartsWith(prefix)).Select(g => g.GRNumber).ToListAsync();
            var max = numbers.Select(n => int.TryParse(n.AsSpan(prefix.Length), out var v) ? v : 0).DefaultIfEmpty(0).Max();
            entity.GRNumber = prefix + (max + 1).ToString("D4", CultureInfo.InvariantCulture);
            db.GoodsReceipts.Add(entity);
        }
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);

        // replace the lines in two steps so the unique (receipt, item) key never clashes
        if (input.GRId != 0)
        {
            db.GoodsReceiptLines.RemoveRange(await db.GoodsReceiptLines.Where(l => l.GRId == entity.GRId).ToListAsync());
            saved = await db.TrySaveAsync();
            if (!saved.Ok) return (saved, 0);
        }
        db.GoodsReceiptLines.AddRange(lines.Select(l => new GoodsReceiptLine
        {
            GRId = entity.GRId,
            DocumentId = entity.DocumentId,
            ItemId = l.ItemId,
            AcceptedQuantity = l.Accepted,
            RejectedQuantity = l.Rejected,
            Remarks = Clean(l.Remarks)
        }));
        saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);

        await tx.CommitAsync();
        return (Result.Success(), entity.GRId);
    }

    public async Task<Result> DeleteDraftAsync(int grId, int userId, bool isManager)
    {
        await using var db = await factory.CreateDbContextAsync();
        var entity = await db.GoodsReceipts.FirstOrDefaultAsync(g => g.GRId == grId);
        if (entity is null) return Result.Success();
        if (entity.Status != "Draft") return Result.Fail("Only a draft can be deleted. Cancel a confirmed receipt instead.");
        if (entity.ReceivedById != userId && !isManager) return Result.Fail("Only the person who started this receipt can delete it.");

        var attachments = await db.Attachments.Where(a => a.GRId == grId).ToListAsync();
        db.Attachments.RemoveRange(attachments);
        db.GoodsReceipts.Remove(entity);   // its lines are removed by the database
        var result = await db.TrySaveAsync();
        if (result.Ok) foreach (var a in attachments) await files.DeleteAsync(a.FilePath);
        return result;
    }

    // ============================================================ Confirm (the receiver's signature) and cancel

    /// <summary>The receiver signs: the receipt is confirmed and the order's received quantities are updated.</summary>
    public async Task<Result> ConfirmAsync(int grId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var receipt = await db.GoodsReceipts.FirstOrDefaultAsync(g => g.GRId == grId);
        if (receipt is null) return Result.Fail("This receipt no longer exists.");
        if (!await LocationRules.CanUseAsync(db, "GR", grId, userId)) return Result.Fail(LocationRules.Refused);
        if (receipt.Status != "Draft") return Result.Fail("This receipt is already confirmed or cancelled.");
        if (receipt.ReceivedById != userId) return Result.Fail("Only the person who received the goods can sign this receipt.");

        var signature = await db.Users.AsNoTracking().Where(u => u.UserId == userId).Select(u => u.SignatureImage).FirstOrDefaultAsync();
        if (signature is not { Length: > 0 }) return Result.Fail("You have no signature image. Ask an administrator to add it on the Users page.");

        var doc = await db.PurchaseDocuments.FirstOrDefaultAsync(d => d.DocumentId == receipt.DocumentId);
        if (doc is null || !IsReceivable(doc)) return Result.Fail("The order is no longer open for receiving.");

        var lines = await db.GoodsReceiptLines.AsNoTracking().Where(l => l.GRId == grId).ToListAsync();
        if (lines.Count == 0) return Result.Fail("The receipt has no lines.");

        var rows = await ItemRowsAsync(db, receipt.DocumentId, grId);
        var error = ValidateLines(lines.Select(l => new GrLineEdit { ItemId = l.ItemId, Accepted = l.AcceptedQuantity, Rejected = l.RejectedQuantity }).ToList(), rows);
        if (error is not null) return Result.Fail(error);

        var now = DateTime.Now;
        receipt.Status = "Confirmed";
        receipt.ConfirmedAt = now;
        receipt.ReceiverSignature = signature;
        receipt.UpdatedAt = now;

        await ApplyReceivedQuantitiesAsync(db, doc, rows, lines.ToDictionary(l => l.ItemId, l => l.AcceptedQuantity));
        await PaymentRules.RefreshStatusAsync(db, doc);   // delivered and already paid in full: the order is complete
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        await tx.CommitAsync();
        return saved;
    }

    /// <summary>Cancels a confirmed receipt and takes its quantities back off the order.</summary>
    public async Task<Result> CancelConfirmedAsync(int grId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var receipt = await db.GoodsReceipts.FirstOrDefaultAsync(g => g.GRId == grId);
        if (receipt is null) return Result.Fail("This receipt no longer exists.");
        if (!await LocationRules.CanUseAsync(db, "GR", grId, userId)) return Result.Fail(LocationRules.Refused);
        if (receipt.Status != "Confirmed") return Result.Fail("Only a confirmed receipt can be cancelled.");

        var doc = await db.PurchaseDocuments.FirstOrDefaultAsync(d => d.DocumentId == receipt.DocumentId);
        if (doc is null) return Result.Fail("The order no longer exists.");
        if (doc.DocType == "PO" && doc.Status is not ("Issued" or "PartiallyDelivered" or "Delivered"))
            return Result.Fail("The order is already invoiced, paid or closed, so this receipt cannot be cancelled.");

        var rows = await ItemRowsAsync(db, receipt.DocumentId, grId);   // without this receipt
        receipt.Status = "Cancelled";
        receipt.UpdatedAt = DateTime.Now;
        await ApplyReceivedQuantitiesAsync(db, doc, rows, new Dictionary<int, decimal>());
        await PaymentRules.RefreshStatusAsync(db, doc);
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        await tx.CommitAsync();
        return saved;
    }

    /// <summary>Sets ReceivedQuantity on every item (confirmed receipts plus this one) and updates the PO status.</summary>
    private static async Task ApplyReceivedQuantitiesAsync(ErbDbContext db, PurchaseDocument doc, List<ReceiptItemRow> rows,
                                                           Dictionary<int, decimal> thisReceipt)
    {
        var items = await db.PurchaseDocumentItems.Where(i => i.DocumentId == doc.DocumentId).ToListAsync();
        foreach (var item in items)
        {
            var row = rows.FirstOrDefault(r => r.ItemId == item.ItemId);
            var total = (row?.ReceivedElsewhere ?? 0m) + (thisReceipt.TryGetValue(item.ItemId, out var q) ? q : 0m);
            item.ReceivedQuantity = total > 0 ? total : null;
        }

        if (doc.DocType == "PO")
        {
            var any = items.Any(i => (i.ReceivedQuantity ?? 0m) > 0);
            var all = items.All(i => (i.ReceivedQuantity ?? 0m) >= ItemUnits.Requested(i));
            doc.Status = all ? "Delivered" : any ? "PartiallyDelivered" : "Issued";
            doc.UpdatedAt = DateTime.Now;
        }
    }

    // ============================================================ Delivery note photos

    public async Task<List<Attachment>> GetAttachmentsAsync(int grId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!await LocationRules.CanViewAsync(db, "GR", grId, userId)) return new();
        return await db.Attachments.AsNoTracking().Where(a => a.GRId == grId).OrderBy(a => a.AttachmentId).ToListAsync();
    }

    public async Task<Result> AddAttachmentAsync(int grId, IBrowserFile file, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var receipt = await db.GoodsReceipts.AsNoTracking().FirstOrDefaultAsync(g => g.GRId == grId);
        if (receipt is null || receipt.Status == "Cancelled") return Result.Fail("This receipt is not open for new files.");
        if (!await LocationRules.CanViewAsync(db, "GR", grId, userId)) return Result.Fail(LocationRules.Refused);
        if (await db.Attachments.CountAsync(a => a.GRId == grId) >= MaxFilesPerReceipt)
            return Result.Fail($"A receipt can have at most {MaxFilesPerReceipt} files.");

        var (saved, path) = await files.SaveAsync($"receipts/{grId}", file);
        if (!saved.Ok) return saved;

        var fileName = Path.GetFileName(file.Name);
        db.Attachments.Add(new Attachment
        {
            GRId = grId,
            AttachmentType = "DeliveryNote",
            FileName = fileName.Length > 260 ? fileName[^260..] : fileName,
            FilePath = path!,
            UploadedById = userId
        });
        var result = await db.TrySaveAsync();
        if (!result.Ok) await files.DeleteAsync(path!);
        return result;
    }

    public async Task<Result> DeleteAttachmentAsync(int attachmentId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.Attachments.FirstOrDefaultAsync(a => a.AttachmentId == attachmentId && a.GRId != null);
        if (row is null) return Result.Success();
        if (!await LocationRules.CanViewAsync(db, "GR", row.GRId!.Value, userId)) return Result.Fail(LocationRules.Refused);
        var path = row.FilePath;
        db.Attachments.Remove(row);
        var result = await db.TrySaveAsync();
        if (result.Ok) await files.DeleteAsync(path);
        return result;
    }

    // ============================================================ Helpers

    private static async Task<bool> OrderAllowedAsync(ErbDbContext db, int documentId, int userId)
    {
        var order = await db.PurchaseDocuments.AsNoTracking().Where(d => d.DocumentId == documentId).Select(d => new { d.LocationId }).FirstOrDefaultAsync();
        return order is not null && (await LocationRules.ScopeAsync(db, userId)).Allows(order.LocationId);
    }

    private static bool IsReceivable(PurchaseDocument d) =>
        (d.DocType == "PO" && (d.Status == "Issued" || d.Status == "PartiallyDelivered"))
        || (d.DocType == "PR" && d.PayableType == "DP" && d.Status == "Purchased");

    /// <summary>
    /// Each line must be for an item of the order. Receiving more than is outstanding is allowed; the screen shows a warning.
    /// </summary>
    private static string? ValidateLines(List<GrLineEdit> lines, List<ReceiptItemRow> rows)
    {
        foreach (var l in lines)
        {
            var row = rows.FirstOrDefault(r => r.ItemId == l.ItemId);
            if (row is null) return "A line is for an item that is not on this order.";
            var name = $"Item {row.LineNumber} ({row.Description})";
            if (l.Accepted < 0 || l.Rejected < 0) return $"{name}: quantities cannot be negative.";
            if (l.Accepted + l.Rejected <= 0) return $"{name}: enter a quantity.";
        }
        return null;
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
