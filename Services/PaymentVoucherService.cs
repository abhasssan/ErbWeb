using System.Globalization;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// ---------------------------------------------------------------- edit models

public sealed class PvLineEdit
{
    /// <summary>The order item being paid; empty for another charge (tax, freight).</summary>
    public int? ItemId { get; set; }
    public int? BudgetLineId { get; set; }
    public int? SubBudgetLineId { get; set; }
    public string? Description { get; set; }
    public decimal? PaidQuantity { get; set; }
    public decimal Amount { get; set; }

    // shown on the screen, never saved
    public int LineNumber { get; set; }
    public string BudgetLabel { get; set; } = "";
    public string? Unit { get; set; }
    /// <summary>Ordered and received are in total units (quantity x frequency).</summary>
    public decimal Ordered { get; set; }
    public decimal Received { get; set; }
    public decimal Payable { get; set; }
    public decimal ClaimedElsewhere { get; set; }
    public decimal UnitPrice { get; set; }
}

public sealed class PvEdit
{
    public int PVId { get; set; }
    public int DocumentId { get; set; }
    public string SourceType { get; set; } = "PO";
    public string DocNumber { get; set; } = "";
    public string Currency { get; set; } = "";
    public int? SupplierId { get; set; }
    public string? Supplier { get; set; }
    public string? InvoiceNumber { get; set; }
    public DateOnly? InvoiceDate { get; set; }
    public DateOnly PVDate { get; set; }
    public string? PaymentMethod { get; set; }
    public string? BankAccount { get; set; }
    public decimal TaxWithheld { get; set; }
    public string? Description { get; set; }
    /// <summary>The donor; empty = taken from the order, the advance or the budget lines when saved (alter_24).</summary>
    public int? DonorId { get; set; }
    public byte[]? RowVersion { get; set; }
    public List<PvLineEdit> Lines { get; set; } = new();
    /// <summary>Budget lines (with their sub-budgets) of the order, for other charges.</summary>
    public List<BudgetLineOption> BudgetChoices { get; set; } = new();
    /// <summary>Advance vouchers only: the advance being paid. It has no lines; the amount is the advance's.</summary>
    public int? AdvanceId { get; set; }
    public string? AdvanceNumber { get; set; }
    public decimal AdvanceAmount { get; set; }

    // direct vouchers (SourceType DV): a payment that is not a purchase, made straight from budget lines
    /// <summary>"Supplier", "Employee" or "Other".</summary>
    public string PayeeType { get; set; } = PaymentVoucherService.PayeeEmployee;
    public int? PayeeUserId { get; set; }
    public string? PayeeName { get; set; }
    /// <summary>ID or phone of an "Other" payee.</summary>
    public string? PayeeReference { get; set; }
    /// <summary>The office of a direct voucher.</summary>
    public int? LocationId { get; set; }
    public bool IsDirect => SourceType == PaymentVoucherService.DirectType;
}

/// <summary>Someone a direct voucher can pay: an employee (a user of the system).</summary>
public sealed record PayeeOption(int Id, string Name);

public sealed record PayableAdvance(int AdvanceId, string AdvanceNumber, string Requester, string Currency, decimal Amount, string Purpose);

public sealed record PayableDoc(int DocumentId, string DocNumber, string SourceType, string? Supplier, string Currency, string Status, decimal Remaining);

public sealed class PvListRow
{
    public int PVId { get; set; }
    public string PVNumber { get; set; } = "";
    public DateOnly PVDate { get; set; }
    public string? DocNumber { get; set; }
    public string SourceType { get; set; } = "";
    public string? Payee { get; set; }
    public string Currency { get; set; } = "";
    public decimal Gross { get; set; }
    public decimal Net { get; set; }
    public string Status { get; set; } = "";
    public string PreparedBy { get; set; } = "";
    public string? Holder { get; set; }
    public DateOnly? PaymentDate { get; set; }
}

public sealed class PvLineView
{
    public int LineNumber { get; set; }
    public string Item { get; set; } = "";
    public string BudgetLabel { get; set; } = "";
    public string? Description { get; set; }
    public decimal? PaidQuantity { get; set; }
    public decimal Amount { get; set; }
    public decimal ExchangeRate { get; set; }
    public decimal AmountBase { get; set; }
}

public sealed class PvDetail
{
    public PaymentVoucher Voucher { get; set; } = null!;
    public string PreparedBy { get; set; } = "";
    public string? Holder { get; set; }
    public string? DocNumber { get; set; }
    public string? DocKind { get; set; }
    /// <summary>Who is paid: the supplier, the employee or the other payee's name.</summary>
    public string? Supplier { get; set; }
    /// <summary>The supplier's group, when the payee is a supplier.</summary>
    public string? SupplierGroup { get; set; }
    /// <summary>"Supplier", "Employee" or "Other".</summary>
    public string? PayeeType { get; set; }
    public string? PayeeReference { get; set; }
    /// <summary>The office of a direct voucher.</summary>
    public string? OfficeName { get; set; }
    /// <summary>The donor's name (alter_24); the logo is loaded by the document header.</summary>
    public string? DonorName { get; set; }
    public List<PvLineView> Lines { get; set; } = new();
    /// <summary>Items on this voucher that were received beyond what was ordered. Nothing is blocked.</summary>
    public List<string> QuantityWarnings { get; set; } = new();
    public int? PendingTaskId { get; set; }
    public int? PendingAssigneeId { get; set; }
    public int? JournalEntryId { get; set; }
    public string? JournalEntryNumber { get; set; }
    public string? JournalEntryStatus { get; set; }

    public bool Editable { get; set; }
    public bool CanSubmit { get; set; }
    public bool CanDelete { get; set; }
    public bool CanCancel { get; set; }
    public bool CanAttach { get; set; }
    public bool CanPay { get; set; }
    public bool CanCreateJournalEntry { get; set; }
    /// <summary>Journal entry pages are for the main office.</summary>
    public bool CanOpenJournal { get; set; }
    /// <summary>Whose cash can pay, when the user can record the payment.</summary>
    public CashChoices? Cash { get; set; }
    /// <summary>For a cash payment: whose cash paid.</summary>
    public string? CashOfficeName { get; set; }
}

/// <summary>
/// Payment vouchers for a purchase order or a direct purchase: lines from the order items, approval through the
/// workflow, then payment (Spent goes up, Committed goes down). The journal entry is made from the paid voucher.
/// Advance vouchers come with the advances screens.
/// </summary>
public sealed class PaymentVoucherService(IDbContextFactory<ErbDbContext> factory, WorkflowService workflow)
{
    public static readonly string[] Methods = ["BankTransfer", "Cheque", "Cash", "MobileMoney"];

    /// <summary>SourceType of a direct payment voucher: a payment that is not a purchase, made straight from budget lines.</summary>
    public const string DirectType = "DV";
    public const string PayeeSupplier = "Supplier", PayeeEmployee = "Employee", PayeeOther = "Other";
    public static readonly string[] PayeeTypes = [PayeeEmployee, PayeeSupplier, PayeeOther];

    /// <summary>What a direct voucher takes from each budget line: committed at final approval, spent when paid.</summary>
    public static Dictionary<BudgetKey, decimal> DirectAmounts(IEnumerable<PaymentVoucherLine> lines) =>
        lines.GroupBy(l => new BudgetKey(l.BudgetLineId, l.SubBudgetLineId)).ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));

    /// <summary>The name of who a voucher pays: its supplier, the employee or the other payee.</summary>
    private static async Task<string?> PayeeNameAsync(ErbDbContext db, PaymentVoucher pv)
    {
        if (pv.SupplierId is int s) return await db.Suppliers.AsNoTracking().Where(x => x.SupplierId == s).Select(x => x.SupplierName).FirstOrDefaultAsync();
        if (pv.PayeeUserId is int u) return await db.Users.AsNoTracking().Where(x => x.UserId == u).Select(x => x.FullName).FirstOrDefaultAsync();
        return pv.PayeeName;
    }

    // ============================================================ Lists and lookups

    /// <summary>Administrator, Finance Officer and Procurement Officer see every voucher; anyone else only their own or ones routed to them.</summary>
    private static bool SeesAll(Actor actor) => actor.IsAdmin || actor.IsFinance || actor.IsProcurement;

    public async Task<List<PvListRow>> GetListAsync(string? status, bool onlyMine, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        IQueryable<PaymentVoucher> query = db.PaymentVouchers.AsNoTracking();
        if (!string.IsNullOrEmpty(status)) query = query.Where(v => v.Status == status);
        if (onlyMine || !SeesAll(actor))
        {
            var uid = actor.UserId;
            var routed = from t in db.WorkflowTasks
                         join w in db.WorkflowInstances on t.InstanceId equals w.InstanceId
                         where w.DocType == "PV" && t.AssignedToId == uid
                         select w.DocumentId;
            query = onlyMine && SeesAll(actor)
                ? query.Where(v => v.PreparedById == uid)
                : query.Where(v => v.PreparedById == uid || routed.Contains(v.PVId));
        }
        query = query.InScope(db, await LocationRules.ScopeAsync(db, actor.UserId));
        var rows = await query.OrderByDescending(v => v.PVId).Take(500).ToListAsync();

        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var suppliers = await db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.SupplierId, s => s.SupplierName);
        var docIds = rows.Where(r => r.DocumentId != null).Select(r => r.DocumentId!.Value).Distinct().ToList();
        var docs = await db.PurchaseDocuments.AsNoTracking().Where(d => docIds.Contains(d.DocumentId)).ToDictionaryAsync(d => d.DocumentId, d => d.DocNumber);
        var advanceIds = rows.Where(r => r.AdvanceId != null).Select(r => r.AdvanceId!.Value).Distinct().ToList();
        var advances = await db.Advances.AsNoTracking().Where(a => advanceIds.Contains(a.AdvanceId)).ToDictionaryAsync(a => a.AdvanceId, a => a.AdvanceNumber);

        return rows.Select(r => new PvListRow
        {
            PVId = r.PVId, PVNumber = r.PVNumber, PVDate = r.PVDate, SourceType = r.SourceType.Trim(),
            DocNumber = r.DocumentId is int d ? docs.GetValueOrDefault(d) : r.AdvanceId is int a ? advances.GetValueOrDefault(a) : null,
            Payee = r.SupplierId is int s ? suppliers.GetValueOrDefault(s)
                  : r.PayeeUserId is int pu ? users.GetValueOrDefault(pu)
                  : r.PayeeName,
            Currency = r.Currency.Trim(), Gross = r.GrossAmount, Net = r.NetAmount ?? 0, Status = r.Status,
            PreparedBy = users.GetValueOrDefault(r.PreparedById, ""),
            Holder = r.CurrentHolderId is int h ? users.GetValueOrDefault(h) : null,
            PaymentDate = r.PaymentDate
        }).ToList();
    }

    /// <summary>Orders that can still be paid, with what is left to pay.</summary>
    public async Task<List<PayableDoc>> GetPayableDocsAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await LocationRules.ScopeAsync(db, userId);
        var open = db.PurchaseDocuments.AsNoTracking()
            .Where(d => (d.DocType == "PO" && PaymentRules.PayablePoStatuses.Contains(d.Status))
                        || (d.DocType == "PR" && d.PayableType == "DP" && d.Status == "Purchased"));
        if (!scope.Unlimited)
        {
            var mine = scope.Only;
            open = open.Where(d => d.LocationId == mine);
        }
        var docs = await open.OrderByDescending(d => d.DocumentId).Take(300).ToListAsync();
        if (docs.Count == 0) return new();

        var ids = docs.Select(d => d.DocumentId).ToList();
        var items = await db.PurchaseDocumentItems.AsNoTracking().Where(i => ids.Contains(i.DocumentId)).ToListAsync();
        var claimed = await (from l in db.PaymentVoucherLines.AsNoTracking()
                             join v in db.PaymentVouchers.AsNoTracking() on l.PVId equals v.PVId
                             where l.ItemId != null && l.DocumentId != null && ids.Contains(l.DocumentId.Value) && PaymentRules.CountedStatuses.Contains(v.Status)
                             select new { ItemId = l.ItemId!.Value, l.Amount }).ToListAsync();
        var claimedBy = claimed.GroupBy(c => c.ItemId).ToDictionary(g => g.Key, g => g.Sum(c => c.Amount));
        var suppliers = await db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.SupplierId, s => s.SupplierName);

        var result = new List<PayableDoc>();
        foreach (var d in docs)
        {
            var mine = items.Where(i => i.DocumentId == d.DocumentId).ToList();
            var remaining = mine.Sum(i => Math.Max(0m, PaymentRules.Payable(d, i) - claimedBy.GetValueOrDefault(i.ItemId)));
            if (remaining <= 0) continue;
            var supplierId = d.SupplierId ?? mine.Select(i => i.ActualSupplierId).FirstOrDefault(x => x != null);
            result.Add(new PayableDoc(d.DocumentId, d.DocNumber, d.DocType == "PO" ? "PO" : "DP",
                supplierId is int s ? suppliers.GetValueOrDefault(s) : null, d.Currency.Trim(), d.Status, remaining));
        }
        return result;
    }

    /// <summary>Approved advances without a live voucher. The signed-in person's own advances are left out: nobody pays themselves.</summary>
    public async Task<List<PayableAdvance>> GetPayableAdvancesAsync(int excludeRequesterId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var taken = db.PaymentVouchers.Where(v => v.AdvanceId != null && v.Status != "Rejected" && v.Status != "Cancelled").Select(v => v.AdvanceId!.Value);
        // the same user: nobody pays their own advance, and only their location's advances are offered
        var scope = await LocationRules.ScopeAsync(db, excludeRequesterId);
        var open = db.Advances.AsNoTracking();
        if (!scope.Unlimited)
        {
            var mine = scope.Only;
            open = open.Where(a => a.LocationId == mine);
        }
        var rows = await (from a in open
                          join u in db.Users.AsNoTracking() on a.RequesterId equals u.UserId
                          where a.Status == "Approved" && a.RequesterId != excludeRequesterId && !taken.Contains(a.AdvanceId)
                          orderby a.AdvanceId descending
                          select new { a.AdvanceId, a.AdvanceNumber, u.FullName, a.Currency, a.Amount, a.Purpose }).Take(300).ToListAsync();
        return rows.Select(r => new PayableAdvance(r.AdvanceId, r.AdvanceNumber, r.FullName, r.Currency.Trim(), r.Amount, r.Purpose)).ToList();
    }

    public async Task<PvEdit?> NewAdvanceEditAsync(int advanceId, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        var ad = await db.Advances.AsNoTracking().FirstOrDefaultAsync(a => a.AdvanceId == advanceId);
        if (ad is null || ad.Status != "Approved" || ad.RequesterId == actor.UserId) return null;
        if (!await LocationRules.CanUseAsync(db, "AD", advanceId, actor.UserId)) return null;
        if (await db.PaymentVouchers.AnyAsync(v => v.AdvanceId == advanceId && v.Status != "Rejected" && v.Status != "Cancelled")) return null;
        var payee = await db.Users.AsNoTracking().Where(u => u.UserId == ad.RequesterId).Select(u => u.FullName).FirstOrDefaultAsync();
        return new PvEdit
        {
            SourceType = "AD", AdvanceId = advanceId, AdvanceNumber = ad.AdvanceNumber, AdvanceAmount = ad.Amount,
            Currency = ad.Currency.Trim(), Supplier = payee, PVDate = DateOnly.FromDateTime(DateTime.Today),
            // the description is required: it starts as the advance's purpose
            Description = ad.Purpose.Length > 1000 ? ad.Purpose[..1000] : ad.Purpose,
            DonorId = ad.ProjectId is int projectId
                ? await db.Projects.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => p.DonorId).FirstOrDefaultAsync()
                : null
        };
    }

    /// <summary>A new direct voucher: one empty line, in the preparer's office.</summary>
    public async Task<PvEdit?> NewDirectEditAsync(Actor actor)
    {
        if (!actor.CanPrepareVoucher) return null;
        await using var db = await factory.CreateDbContextAsync();
        var scope = await LocationRules.ScopeAsync(db, actor.UserId);
        return new PvEdit
        {
            SourceType = DirectType, PVDate = DateOnly.FromDateTime(DateTime.Today), LocationId = scope.LocationId,
            Lines = new() { new PvLineEdit { LineNumber = 1 } }
        };
    }

    /// <summary>The employees a direct voucher can pay: active users. The person preparing it is left out: nobody pays themselves.</summary>
    public async Task<List<PayeeOption>> GetEmployeesAsync(int excludeUserId, int? includeId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.AsNoTracking()
            .Where(u => (u.IsActive && u.UserId != excludeUserId) || u.UserId == includeId)
            .OrderBy(u => u.FullName).Select(u => new PayeeOption(u.UserId, u.FullName)).ToListAsync();
    }

    // ============================================================ Edit model

    private sealed record Source(PurchaseDocument Doc, List<PurchaseDocumentItem> Items, int? SupplierId, string? SupplierName);

    private static async Task<Source?> LoadSourceAsync(ErbDbContext db, int documentId)
    {
        var doc = await db.PurchaseDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.DocumentId == documentId);
        if (doc is null) return null;
        var items = await db.PurchaseDocumentItems.AsNoTracking().Where(i => i.DocumentId == documentId).OrderBy(i => i.LineNumber).ToListAsync();
        var supplierId = doc.SupplierId ?? items.Select(i => i.ActualSupplierId).FirstOrDefault(x => x != null);
        var name = supplierId is int s
            ? await db.Suppliers.AsNoTracking().Where(x => x.SupplierId == s).Select(x => x.SupplierName).FirstOrDefaultAsync()
            : null;
        return new Source(doc, items, supplierId, name);
    }

    /// <summary>The places the order takes money from: each budget line with its sub-budget (none on old orders).</summary>
    private static async Task<List<BudgetLineOption>> OrderChoicesAsync(ErbDbContext db, List<PurchaseDocumentItem> items)
    {
        var keys = items.Select(BudgetCommitments.KeyOf).Distinct().ToList();
        var subIds = keys.Where(k => k.SubBudgetLineId != null).Select(k => k.SubBudgetLineId!.Value).ToList();
        var all = await BudgetLookups.SubBudgetLinesAsync(db, subIds, null, null);
        var choices = all.Where(c => subIds.Contains(c.SubBudgetLineId!.Value)).ToList();

        var oldIds = keys.Where(k => k.SubBudgetLineId == null).Select(k => k.BudgetLineId).ToList();
        if (oldIds.Count > 0)
        {
            var rows = await (from b in db.BudgetLines.AsNoTracking()
                              join p in db.Projects.AsNoTracking() on b.ProjectId equals p.ProjectId
                              where oldIds.Contains(b.BudgetLineId)
                              select new { b.BudgetLineId, p.ProjectCode, b.BudgetCode, b.Description, b.SubActivity, b.Currency }).ToListAsync();
            choices.AddRange(rows.Select(r => new BudgetLineOption
            {
                BudgetLineId = r.BudgetLineId, ProjectCode = r.ProjectCode, BudgetCode = r.BudgetCode, Description = r.Description,
                SubActivity = r.SubActivity, Currency = r.Currency.Trim()
            }));
        }
        return choices;
    }

    private static async Task<List<PvLineEdit>> ItemLinesAsync(ErbDbContext db, Source src, int excludePvId, List<BudgetLineOption> budgets)
    {
        var claimed = await PaymentRules.ClaimedByItemAsync(db, src.Doc.DocumentId, excludePvId, PaymentRules.CountedStatuses);
        var lines = new List<PvLineEdit>();
        foreach (var item in src.Items)
        {
            var payable = PaymentRules.Payable(src.Doc, item);
            if (payable <= 0) continue;   // an item that was not bought on a direct purchase
            var price = PaymentRules.UnitPrice(src.Doc, item);
            lines.Add(new PvLineEdit
            {
                ItemId = item.ItemId, BudgetLineId = item.BudgetLineId, SubBudgetLineId = item.SubBudgetLineId, Description = item.ItemDescription,
                LineNumber = item.LineNumber,
                BudgetLabel = budgets.FirstOrDefault(b => b.BudgetLineId == item.BudgetLineId && b.SubBudgetLineId == item.SubBudgetLineId) is { } b
                    ? $"{b.ProjectCode} / {b.BudgetCode}" + (b.SubBudgetName is null ? "" : $" [{b.SubBudgetName}]") : "",
                Ordered = ItemUnits.Ordered(src.Doc, item),
                Unit = item.Unit,
                Received = item.ReceivedQuantity ?? 0m,
                Payable = payable, ClaimedElsewhere = claimed.GetValueOrDefault(item.ItemId), UnitPrice = price
            });
        }
        return lines;
    }

    /// <summary>A new voucher for an order; each line starts with what is still unpaid.</summary>
    public async Task<PvEdit?> NewEditAsync(int documentId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var src = await LoadSourceAsync(db, documentId);
        if (src is null || !PaymentRules.IsPayable(src.Doc)) return null;
        if (!(await LocationRules.ScopeAsync(db, userId)).Allows(src.Doc.LocationId)) return null;
        var budgets = await OrderChoicesAsync(db, src.Items);
        var lines = await ItemLinesAsync(db, src, 0, budgets);
        foreach (var l in lines) l.Amount = Math.Max(0m, l.Payable - l.ClaimedElsewhere);
        lines = lines.Where(l => l.Amount > 0).ToList();
        if (lines.Count == 0) return null;
        return new PvEdit
        {
            DocumentId = documentId, SourceType = src.Doc.DocType == "PO" ? "PO" : "DP", DocNumber = src.Doc.DocNumber,
            Currency = src.Doc.Currency.Trim(), SupplierId = src.SupplierId, Supplier = src.SupplierName,
            PVDate = DateOnly.FromDateTime(DateTime.Today), Lines = lines, BudgetChoices = budgets, DonorId = src.Doc.DonorId
        };
    }

    public async Task<PvEdit?> GetEditAsync(int pvId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var pv = await db.PaymentVouchers.AsNoTracking().FirstOrDefaultAsync(v => v.PVId == pvId);
        if (pv is null) return null;
        if (pv.SourceType.Trim() == "AD" && pv.AdvanceId is int advanceId)
        {
            var ad = await db.Advances.AsNoTracking().FirstOrDefaultAsync(a => a.AdvanceId == advanceId);
            if (ad is null) return null;
            var payee = await db.Users.AsNoTracking().Where(u => u.UserId == ad.RequesterId).Select(u => u.FullName).FirstOrDefaultAsync();
            return new PvEdit
            {
                PVId = pv.PVId, SourceType = "AD", AdvanceId = advanceId, AdvanceNumber = ad.AdvanceNumber, AdvanceAmount = ad.Amount,
                Currency = pv.Currency.Trim(), Supplier = payee, PVDate = pv.PVDate, PaymentMethod = pv.PaymentMethod?.Trim(),
                BankAccount = pv.BankAccount, Description = pv.Description, RowVersion = pv.RowVersion, DonorId = pv.DonorId
            };
        }
        if (pv.SourceType.Trim() == DirectType)
        {
            var directLines = await db.PaymentVoucherLines.AsNoTracking().Where(l => l.PVId == pvId).OrderBy(l => l.PVLineId).ToListAsync();
            var number = 1;
            return new PvEdit
            {
                PVId = pv.PVId, SourceType = DirectType, Currency = pv.Currency.Trim(),
                PayeeType = pv.PayeeType ?? PayeeOther, SupplierId = pv.SupplierId, PayeeUserId = pv.PayeeUserId,
                PayeeName = pv.PayeeName, PayeeReference = pv.PayeeReference, LocationId = pv.LocationId,
                InvoiceNumber = pv.InvoiceNumber, InvoiceDate = pv.InvoiceDate, PVDate = pv.PVDate, PaymentMethod = pv.PaymentMethod?.Trim(),
                BankAccount = pv.BankAccount, TaxWithheld = pv.TaxWithheld, Description = pv.Description, RowVersion = pv.RowVersion,
                DonorId = pv.DonorId,
                Lines = directLines.Select(l => new PvLineEdit
                {
                    LineNumber = number++, BudgetLineId = l.BudgetLineId, SubBudgetLineId = l.SubBudgetLineId,
                    Description = l.Description, PaidQuantity = l.PaidQuantity, Amount = l.Amount
                }).ToList()
            };
        }
        if (pv.DocumentId is not int documentId) return null;
        var src = await LoadSourceAsync(db, documentId);
        if (src is null) return null;

        var budgets = await OrderChoicesAsync(db, src.Items);
        var itemLines = await ItemLinesAsync(db, src, pvId, budgets);
        var saved = await db.PaymentVoucherLines.AsNoTracking().Where(l => l.PVId == pvId).OrderBy(l => l.PVLineId).ToListAsync();

        var lines = new List<PvLineEdit>();
        foreach (var l in itemLines)
        {
            var mine = saved.FirstOrDefault(s => s.ItemId == l.ItemId);
            l.Amount = mine?.Amount ?? 0m;
            l.PaidQuantity = mine?.PaidQuantity;
            lines.Add(l);
        }
        foreach (var extra in saved.Where(s => s.ItemId is null))
            lines.Add(new PvLineEdit { BudgetLineId = extra.BudgetLineId, SubBudgetLineId = extra.SubBudgetLineId, Description = extra.Description, PaidQuantity = extra.PaidQuantity, Amount = extra.Amount });

        return new PvEdit
        {
            PVId = pv.PVId, DocumentId = documentId, SourceType = pv.SourceType.Trim(), DocNumber = src.Doc.DocNumber,
            Currency = pv.Currency.Trim(), SupplierId = pv.SupplierId, Supplier = src.SupplierName,
            InvoiceNumber = pv.InvoiceNumber, InvoiceDate = pv.InvoiceDate, PVDate = pv.PVDate, PaymentMethod = pv.PaymentMethod?.Trim(),
            BankAccount = pv.BankAccount, TaxWithheld = pv.TaxWithheld, Description = pv.Description, RowVersion = pv.RowVersion,
            DonorId = pv.DonorId, Lines = lines, BudgetChoices = budgets
        };
    }

    // ============================================================ One voucher

    public async Task<PvDetail?> GetDetailAsync(int pvId, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        var pv = await db.PaymentVouchers.AsNoTracking().FirstOrDefaultAsync(v => v.PVId == pvId);
        if (pv is null) return null;
        // role and location rules; the preparer, the advance requester and people it was sent to always see it
        if (!await LocationRules.CanViewAsync(db, "PV", pvId, actor.UserId)) return null;
        var scope = await LocationRules.ScopeAsync(db, actor.UserId);
        var here = await LocationRules.CanUseAsync(db, "PV", pvId, actor.UserId);

        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var detail = new PvDetail
        {
            Voucher = pv, PreparedBy = users.GetValueOrDefault(pv.PreparedById, ""),
            Holder = pv.CurrentHolderId is int h ? users.GetValueOrDefault(h) : null
        };
        if (pv.SupplierId is int sid
            && await db.Suppliers.AsNoTracking().Where(s => s.SupplierId == sid).Select(s => new { s.SupplierName, s.SupplierGroup }).FirstOrDefaultAsync() is { } supplier)
        {
            detail.Supplier = supplier.SupplierName;
            detail.SupplierGroup = string.IsNullOrWhiteSpace(supplier.SupplierGroup) ? null : supplier.SupplierGroup.Trim();
        }
        if (pv.DocumentId is int did)
        {
            var doc = await db.PurchaseDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.DocumentId == did);
            detail.DocNumber = doc?.DocNumber;
            detail.DocKind = doc?.DocType.Trim();
        }

        if (pv.AdvanceId is int advanceId)
        {
            var ad = await db.Advances.AsNoTracking().Where(a => a.AdvanceId == advanceId).Select(a => new { a.AdvanceNumber, a.RequesterId }).FirstOrDefaultAsync();
            detail.DocNumber = ad?.AdvanceNumber;
            detail.DocKind = "AD";
            detail.Supplier = ad is null ? null : users.GetValueOrDefault(ad.RequesterId);
            detail.PayeeType = PayeeEmployee;
        }
        else if (pv.SourceType.Trim() == DirectType)
        {
            detail.DocKind = DirectType;
            detail.PayeeType = pv.PayeeType;
            detail.PayeeReference = pv.PayeeReference;
            detail.Supplier = await PayeeNameAsync(db, pv);
            detail.OfficeName = Offices.NameOf(pv.LocationId, await Offices.NamesAsync(db), await Offices.MainIdsAsync(db));
        }
        else if (pv.SupplierId is not null) detail.PayeeType = PayeeSupplier;

        if (pv.DonorId is int donorId)
            detail.DonorName = await db.Donors.AsNoTracking().Where(x => x.DonorId == donorId).Select(x => x.DonorName).FirstOrDefaultAsync();

        var lines = await db.PaymentVoucherLines.AsNoTracking().Where(l => l.PVId == pvId).OrderBy(l => l.PVLineId).ToListAsync();
        var itemIds = lines.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).ToList();
        var items = await db.PurchaseDocumentItems.AsNoTracking().Where(i => itemIds.Contains(i.ItemId)).ToDictionaryAsync(i => i.ItemId);
        if (pv.DocumentId is int orderId
            && await db.PurchaseDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.DocumentId == orderId) is { } order)
            detail.QuantityWarnings = items.Values.OrderBy(i => i.LineNumber)
                .Select(i => ItemUnits.OverReceived(order, i)).OfType<string>().ToList();
        var budgetIds = lines.Select(l => l.BudgetLineId).Distinct().ToList();
        var budgets = await (from b in db.BudgetLines.AsNoTracking()
                             join p in db.Projects.AsNoTracking() on b.ProjectId equals p.ProjectId
                             where budgetIds.Contains(b.BudgetLineId)
                             select new { b.BudgetLineId, Label = p.ProjectCode + " / " + b.BudgetCode }).ToDictionaryAsync(x => x.BudgetLineId, x => x.Label);
        var subNames = await BudgetLookups.SubBudgetNamesAsync(db, lines.Select(l => l.SubBudgetLineId));
        var number = 1;
        detail.Lines = lines.Select(l => new PvLineView
        {
            LineNumber = number++,
            Item = l.ItemId is int i && items.TryGetValue(i, out var item) ? $"#{item.LineNumber} {item.ItemDescription}"
                 : detail.DocKind == DirectType ? "Payment" : "Other charge",
            BudgetLabel = BudgetLookups.Label(budgets.GetValueOrDefault(l.BudgetLineId, ""), subNames, l.SubBudgetLineId),
            Description = l.Description, PaidQuantity = l.PaidQuantity, Amount = l.Amount, ExchangeRate = l.ExchangeRate, AmountBase = l.AmountBase ?? 0
        }).ToList();

        var task = await (from t in db.WorkflowTasks.AsNoTracking()
                          join w in db.WorkflowInstances.AsNoTracking() on t.InstanceId equals w.InstanceId
                          where w.DocType == "PV" && w.DocumentId == pvId && w.Status == "InProgress" && t.Status == "Pending"
                          select new { t.TaskId, t.AssignedToId }).FirstOrDefaultAsync();
        detail.PendingTaskId = task?.TaskId;
        detail.PendingAssigneeId = task?.AssignedToId;

        if (pv.Status is "Paid" or "Closed")
        {
            var entry = await db.JournalEntries.AsNoTracking().Where(j => j.PVId == pvId && j.Status != "Reversed")
                .Select(j => new { j.JEId, j.JENumber, j.Status }).FirstOrDefaultAsync();
            detail.JournalEntryId = entry?.JEId;
            detail.JournalEntryNumber = entry?.JENumber;
            detail.JournalEntryStatus = entry?.Status;
        }

        var inApproval = task is not null && task.AssignedToId != pv.PreparedById;
        var ownerOrAdmin = actor.IsAdmin || pv.PreparedById == actor.UserId;
        var hasRoute = await db.WorkflowInstances.AnyAsync(w => w.DocType == "PV" && w.DocumentId == pvId);
        var editableState = pv.Status == "Draft" && !inApproval;
        detail.Editable = ownerOrAdmin && actor.CanPrepareVoucher && editableState;
        detail.CanSubmit = pv.PreparedById == actor.UserId && actor.CanPrepareVoucher && editableState;
        detail.CanDelete = ownerOrAdmin && pv.Status == "Draft" && !hasRoute;
        detail.CanCancel = ownerOrAdmin && pv.Status is "Draft" or "InApproval" or "Approved";
        detail.CanAttach = (ownerOrAdmin || (actor.CanPay && here)) && pv.Status != "Cancelled";
        // nobody records a payment to themselves: their own advance, or a direct voucher that pays them
        detail.CanPay = here && actor.CanPay && pv.Status == "Approved" && pv.PayeeUserId != actor.UserId
                        && !(detail.DocKind == "AD" && await IsRequesterAsync(db, pv, actor.UserId));
        if (detail.CanPay) detail.Cash = await CashBoxes.ChoicesAsync(db, actor.UserId, pv.Currency.Trim());
        if (pv.Status is "Paid" or "Closed" && pv.PaymentMethod?.Trim() == CashBoxes.Method)
            detail.CashOfficeName = Offices.NameOf(pv.CashLocationId, await Offices.NamesAsync(db), await Offices.MainIdsAsync(db));
        // journals are kept by the main office
        detail.CanOpenJournal = scope.Unlimited;
        detail.CanCreateJournalEntry = scope.Unlimited && actor.CanPay && pv.Status is "Paid" or "Closed" && detail.JournalEntryId is null;
        return detail;
    }

    private static async Task<bool> IsRequesterAsync(ErbDbContext db, PaymentVoucher pv, int userId) =>
        pv.AdvanceId is int advanceId && await db.Advances.AnyAsync(a => a.AdvanceId == advanceId && a.RequesterId == userId);

    // ============================================================ Save

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static async Task<string?> EditCheckAsync(ErbDbContext db, PaymentVoucher pv, Actor actor)
    {
        if (!(actor.IsAdmin || pv.PreparedById == actor.UserId)) return "Only the person who prepared this voucher (or an administrator) can edit it.";
        if (!actor.CanPrepareVoucher) return "You are not allowed to prepare payment vouchers.";
        if (pv.Status != "Draft") return $"A {pv.Status} voucher cannot be edited.";
        var assignee = await (from t in db.WorkflowTasks.AsNoTracking()
                              join w in db.WorkflowInstances.AsNoTracking() on t.InstanceId equals w.InstanceId
                              where w.DocType == "PV" && w.DocumentId == pv.PVId && w.Status == "InProgress" && t.Status == "Pending"
                              select (int?)t.AssignedToId).FirstOrDefaultAsync();
        if (assignee is int a && a != pv.PreparedById) return "This voucher is in approval and cannot be edited.";
        return null;
    }

    public async Task<(Result Result, int PVId)> SaveAsync(PvEdit e, Actor actor)
    {
        // every voucher says what is paid and why
        if (string.IsNullOrWhiteSpace(e.Description)) return (Result.Fail("Write the description: what is paid and why."), 0);
        if (e.SourceType == "AD") return await SaveAdvanceVoucherAsync(e, actor);
        if (e.SourceType == DirectType) return await SaveDirectVoucherAsync(e, actor);
        if (!actor.CanPrepareVoucher) return (Result.Fail("You are not allowed to prepare payment vouchers."), 0);
        if (e.DocumentId == 0) return (Result.Fail("Choose the order to pay."), 0);
        if (e.PVDate == default) return (Result.Fail("Enter the voucher date."), 0);
        if (e.InvoiceDate is DateOnly invoiceDate && invoiceDate > DateOnly.FromDateTime(DateTime.Today.AddDays(1)))
            return (Result.Fail("The invoice date cannot be in the future."), 0);
        if (!string.IsNullOrWhiteSpace(e.PaymentMethod) && !PaymentVoucherService.Methods.Contains(e.PaymentMethod)) return (Result.Fail("Unknown payment method."), 0);
        var lines = e.Lines.Where(l => l.Amount != 0m).ToList();
        if (lines.Count == 0) return (Result.Fail("Enter an amount on at least one line."), 0);
        if (e.PVId != 0 && e.RowVersion is null) return (Result.Fail("Reload the page and try again."), 0);

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var src = await LoadSourceAsync(db, e.DocumentId);
        if (src is null) return (Result.Fail("The order no longer exists."), 0);
        if (!PaymentRules.IsPayable(src.Doc)) return (Result.Fail("This order is not open for payment."), 0);
        if (src.SupplierId is null) return (Result.Fail("The order has no supplier to pay."), 0);
        var currency = src.Doc.Currency.Trim();

        // line checks
        var claimed = await PaymentRules.ClaimedByItemAsync(db, e.DocumentId, e.PVId, PaymentRules.CountedStatuses);
        var budgetIds = lines.Where(l => l.BudgetLineId != null).Select(l => l.BudgetLineId!.Value).Distinct().ToList();
        var budgets = await db.BudgetLines.AsNoTracking().Where(b => budgetIds.Contains(b.BudgetLineId)).ToDictionaryAsync(b => b.BudgetLineId);
        var orderBudgets = src.Items.Select(BudgetCommitments.KeyOf).ToHashSet();
        var orderChoices = await OrderChoicesAsync(db, src.Items);

        for (var n = 0; n < lines.Count; n++)
        {
            var l = lines[n];
            var label = $"Line {n + 1}";
            if (l.Amount < 0) return (Result.Fail($"{label}: the amount cannot be negative."), 0);
            if (Math.Round(l.Amount, 2) != l.Amount) return (Result.Fail($"{label}: use at most two decimals."), 0);
            if (l.PaidQuantity is decimal q && q < 0) return (Result.Fail($"{label}: the quantity cannot be negative."), 0);

            if (l.ItemId is int itemId)
            {
                var item = src.Items.FirstOrDefault(i => i.ItemId == itemId);
                if (item is null) return (Result.Fail($"{label}: this item is not on the order."), 0);
                l.BudgetLineId = item.BudgetLineId;
                l.SubBudgetLineId = item.SubBudgetLineId;
                var payable = PaymentRules.Payable(src.Doc, item);
                var already = claimed.GetValueOrDefault(itemId);
                if (already + l.Amount > payable)
                    return (Result.Fail($"{label} ({item.ItemDescription}): {l.Amount:N2} is more than what is left to pay, {Math.Max(0m, payable - already):N2}."), 0);
            }
            else
            {
                if (l.BudgetLineId is null || !orderBudgets.Contains(new BudgetKey(l.BudgetLineId.Value, l.SubBudgetLineId)))
                    return (Result.Fail($"{label}: choose one of the order's budget lines for this charge."), 0);
                var choice = orderChoices.First(c => c.BudgetLineId == l.BudgetLineId && c.SubBudgetLineId == l.SubBudgetLineId);
                if (choice.SubBudgetName is not null && !choice.IsOpen)
                    return (Result.Fail($"{label}: sub-budget \"{choice.SubBudgetName}\" is not open, so no new charge can be booked on it."), 0);
                if (string.IsNullOrWhiteSpace(l.Description)) return (Result.Fail($"{label}: describe the charge."), 0);
            }
        }
        foreach (var id in budgetIds)
        {
            if (!budgets.TryGetValue(id, out var budget)) return (Result.Fail("A budget line no longer exists."), 0);
            if (budget.Currency.Trim() != currency)
                return (Result.Fail($"Budget line {budget.BudgetCode} is in {budget.Currency.Trim()} but the order is in {currency}. A voucher uses the budget line's currency."), 0);
        }

        var gross = lines.Sum(l => l.Amount);
        if (gross <= 0) return (Result.Fail("The voucher total must be more than zero."), 0);
        if (e.TaxWithheld < 0 || e.TaxWithheld > gross) return (Result.Fail("The tax withheld must be between zero and the voucher total."), 0);
        if (Math.Round(e.TaxWithheld, 2) != e.TaxWithheld) return (Result.Fail("Tax withheld: use at most two decimals."), 0);

        // header
        if (e.PVId == 0 && !await LocationRules.CanUseAsync(db, src.Doc.DocType.Trim(), e.DocumentId, actor.UserId))
            return (Result.Fail(LocationRules.Refused), 0);

        PaymentVoucher pv;
        var isNew = e.PVId == 0;
        if (isNew)
            pv = new PaymentVoucher { DocumentId = e.DocumentId, SourceType = src.Doc.DocType == "PO" ? "PO" : "DP", Status = "Draft", PreparedById = actor.UserId, CreatedAt = DateTime.Now };
        else
        {
            var existing = await db.PaymentVouchers.FirstOrDefaultAsync(v => v.PVId == e.PVId);
            if (existing is null) return (Result.Fail("This voucher no longer exists."), 0);
            if (existing.DocumentId != e.DocumentId) return (Result.Fail("The order of a voucher cannot change."), 0);
            var blocked = await EditCheckAsync(db, existing, actor);
            if (blocked is not null) return (Result.Fail(blocked), 0);
            pv = existing;
            db.Entry(pv).Property(v => v.RowVersion).OriginalValue = e.RowVersion!;
            pv.UpdatedAt = DateTime.Now;
        }
        pv.SupplierId = src.SupplierId;
        pv.InvoiceNumber = Clean(e.InvoiceNumber);
        pv.InvoiceDate = e.InvoiceDate;
        pv.PaymentMethod = Clean(e.PaymentMethod);
        pv.BankAccount = Clean(e.BankAccount);
        pv.PVDate = e.PVDate;
        pv.Currency = currency;
        pv.GrossAmount = gross;
        pv.TaxWithheld = e.TaxWithheld;
        pv.Description = Clean(e.Description);
        // the donor: the one chosen, else the order's, else the donor of the budget lines' project (alter_24)
        if (await DonorService.CheckChosenAsync(db, e.DonorId, pv.DonorId) is { } donorProblem) return (Result.Fail(donorProblem), 0);
        pv.DonorId = e.DonorId ?? src.Doc.DonorId ?? await DonorService.OfBudgetLinesAsync(db, budgetIds);

        if (isNew)
        {
            db.PaymentVouchers.Add(pv);
            for (var attempt = 0; ; attempt++)
            {
                pv.PVNumber = await NextNumberAsync(db, DateTime.Now.Year);
                var created = await db.TrySaveAsync();
                if (created.Ok) break;
                if (attempt == 4) return (created, 0);
            }
        }
        else
        {
            var header = await db.TrySaveAsync();
            if (!header.Ok) return (header, 0);
            var old = await db.PaymentVoucherLines.Where(l => l.PVId == pv.PVId).ToListAsync();
            db.PaymentVoucherLines.RemoveRange(old);
            var removed = await db.TrySaveAsync();
            if (!removed.Ok) return (removed, 0);
        }

        // each line copies the budget line's exchange rate now (and again when the voucher is paid)
        db.PaymentVoucherLines.AddRange(lines.Select(l => new PaymentVoucherLine
        {
            PVId = pv.PVId, DocumentId = e.DocumentId, ItemId = l.ItemId, BudgetLineId = l.BudgetLineId!.Value,
            SubBudgetLineId = l.SubBudgetLineId,
            Description = Clean(l.Description), PaidQuantity = l.PaidQuantity, Amount = l.Amount,
            ExchangeRate = budgets[l.BudgetLineId.Value].ExchangeRate
        }));
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);

        await tx.CommitAsync();
        return (Result.Success(), pv.PVId);
    }

    /// <summary>An advance voucher has no lines: its amount and currency are the advance's (the database enforces this).</summary>
    private async Task<(Result Result, int PVId)> SaveAdvanceVoucherAsync(PvEdit e, Actor actor)
    {
        if (!actor.CanPrepareVoucher) return (Result.Fail("You are not allowed to prepare payment vouchers."), 0);
        if (e.AdvanceId is not int advanceId) return (Result.Fail("Choose the advance to pay."), 0);
        if (e.PVDate == default) return (Result.Fail("Enter the voucher date."), 0);
        if (!string.IsNullOrWhiteSpace(e.PaymentMethod) && !Methods.Contains(e.PaymentMethod)) return (Result.Fail("Unknown payment method."), 0);
        if (e.PVId != 0 && e.RowVersion is null) return (Result.Fail("Reload the page and try again."), 0);

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var ad = await db.Advances.AsNoTracking().FirstOrDefaultAsync(a => a.AdvanceId == advanceId);
        if (ad is null) return (Result.Fail("The advance no longer exists."), 0);
        if (ad.Status != "Approved") return (Result.Fail("Only an approved advance can be paid."), 0);
        if (ad.RequesterId == actor.UserId) return (Result.Fail("You cannot prepare the voucher for your own advance."), 0);
        if (e.PVId == 0 && !await LocationRules.CanUseAsync(db, "AD", advanceId, actor.UserId))
            return (Result.Fail(LocationRules.Refused), 0);

        PaymentVoucher pv;
        var isNew = e.PVId == 0;
        if (isNew)
        {
            if (await db.PaymentVouchers.AnyAsync(v => v.AdvanceId == advanceId && v.Status != "Rejected" && v.Status != "Cancelled"))
                return (Result.Fail("This advance already has a payment voucher."), 0);
            pv = new PaymentVoucher { AdvanceId = advanceId, SourceType = "AD", Status = "Draft", PreparedById = actor.UserId, CreatedAt = DateTime.Now };
        }
        else
        {
            var existing = await db.PaymentVouchers.FirstOrDefaultAsync(v => v.PVId == e.PVId);
            if (existing is null) return (Result.Fail("This voucher no longer exists."), 0);
            if (existing.AdvanceId != advanceId) return (Result.Fail("The advance of a voucher cannot change."), 0);
            var blocked = await EditCheckAsync(db, existing, actor);
            if (blocked is not null) return (Result.Fail(blocked), 0);
            pv = existing;
            db.Entry(pv).Property(v => v.RowVersion).OriginalValue = e.RowVersion!;
            pv.UpdatedAt = DateTime.Now;
        }
        pv.PVDate = e.PVDate;
        pv.Currency = ad.Currency.Trim();
        pv.GrossAmount = ad.Amount;
        pv.TaxWithheld = 0m;
        pv.PaymentMethod = Clean(e.PaymentMethod);
        pv.BankAccount = Clean(e.BankAccount);
        pv.Description = Clean(e.Description);
        // the donor: the one chosen, else the donor of the advance's project (alter_24)
        if (await DonorService.CheckChosenAsync(db, e.DonorId, pv.DonorId) is { } donorProblem) return (Result.Fail(donorProblem), 0);
        pv.DonorId = e.DonorId ?? (ad.ProjectId is int projectId
            ? await db.Projects.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => p.DonorId).FirstOrDefaultAsync()
            : null);

        if (isNew)
        {
            db.PaymentVouchers.Add(pv);
            for (var attempt = 0; ; attempt++)
            {
                pv.PVNumber = await NextNumberAsync(db, DateTime.Now.Year);
                var created = await db.TrySaveAsync();
                if (created.Ok) break;
                if (attempt == 4) return (created, 0);
            }
        }
        else
        {
            var saved = await db.TrySaveAsync();
            if (!saved.Ok) return (saved, 0);
        }
        await tx.CommitAsync();
        return (Result.Success(), pv.PVId);
    }

    /// <summary>
    /// A direct voucher: a payment that is not a purchase (salaries, per diem, beneficiary cash, fees under a contract).
    /// Its lines take money straight from sub-budget lines; one voucher uses one currency, the budget lines' currency.
    /// Nothing moves on the budget when it is saved: it is checked when submitted, committed at final approval and spent when paid.
    /// </summary>
    private async Task<(Result Result, int PVId)> SaveDirectVoucherAsync(PvEdit e, Actor actor)
    {
        if (!actor.CanPrepareVoucher) return (Result.Fail("You are not allowed to prepare payment vouchers."), 0);
        if (e.PVDate == default) return (Result.Fail("Enter the voucher date."), 0);
        if (e.InvoiceDate is DateOnly invoiceDate && invoiceDate > DateOnly.FromDateTime(DateTime.Today.AddDays(1)))
            return (Result.Fail("The invoice date cannot be in the future."), 0);
        if (!string.IsNullOrWhiteSpace(e.PaymentMethod) && !Methods.Contains(e.PaymentMethod)) return (Result.Fail("Unknown payment method."), 0);
        if (e.PVId != 0 && e.RowVersion is null) return (Result.Fail("Reload the page and try again."), 0);
        if (e.LocationId is null) return (Result.Fail("Choose the office of the voucher."), 0);

        // who is paid
        if (!PayeeTypes.Contains(e.PayeeType)) return (Result.Fail("Choose who is paid: an employee, a supplier or another payee."), 0);
        int? supplierId = null, payeeUserId = null;
        string? payeeName = null, payeeReference = null;
        switch (e.PayeeType)
        {
            case PayeeSupplier:
                if (e.SupplierId is null) return (Result.Fail("Choose the supplier to pay."), 0);
                supplierId = e.SupplierId;
                break;
            case PayeeEmployee:
                if (e.PayeeUserId is null) return (Result.Fail("Choose the employee to pay."), 0);
                if (e.PayeeUserId == actor.UserId) return (Result.Fail("You cannot prepare a voucher that pays yourself."), 0);
                payeeUserId = e.PayeeUserId;
                break;
            default:
                payeeName = Clean(e.PayeeName);
                if (payeeName is null) return (Result.Fail("Enter the name of the person or organisation paid."), 0);
                if (payeeName.Length > 200) return (Result.Fail("The payee's name can have at most 200 characters."), 0);
                payeeReference = Clean(e.PayeeReference);
                if (payeeReference?.Length > 100) return (Result.Fail("The payee's ID or phone can have at most 100 characters."), 0);
                break;
        }

        var lines = e.Lines.Where(l => l.Amount != 0m || l.SubBudgetLineId is not null || !string.IsNullOrWhiteSpace(l.Description)).ToList();
        if (lines.Count == 0) return (Result.Fail("Add at least one line with a budget line and an amount."), 0);

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        if (supplierId is int sid && !await db.Suppliers.AnyAsync(s => s.SupplierId == sid)) return (Result.Fail("The supplier no longer exists."), 0);
        if (payeeUserId is int uid && !await db.Users.AnyAsync(u => u.UserId == uid)) return (Result.Fail("The employee no longer exists."), 0);
        var scope = await LocationRules.ScopeAsync(db, actor.UserId);
        if (!scope.Allows(e.LocationId)) return (Result.Fail(LocationRules.Refused), 0);

        // the lines: every line takes money from an open sub-budget line, all in one currency
        var subIds = lines.Where(l => l.SubBudgetLineId != null).Select(l => l.SubBudgetLineId!.Value).Distinct().ToList();
        var choices = (await BudgetLookups.SubBudgetLinesAsync(db, subIds, null, null)).Where(c => c.SubBudgetLineId is int s && subIds.Contains(s)).ToList();
        // staff of a branch office pay only from their office's sub-budgets (and those for every office); lines already saved stay
        var office = await BudgetLookups.SubBudgetOfficeAsync(db, actor.UserId);
        var already = e.PVId == 0 ? new HashSet<int>()
            : (await db.PaymentVoucherLines.AsNoTracking().Where(l => l.PVId == e.PVId && l.SubBudgetLineId != null)
                .Select(l => l.SubBudgetLineId!.Value).ToListAsync()).ToHashSet();
        string? currency = null;
        for (var n = 0; n < lines.Count; n++)
        {
            var l = lines[n];
            var label = $"Line {n + 1}";
            if (l.SubBudgetLineId is null) return (Result.Fail($"{label}: choose the budget line (from a sub-budget)."), 0);
            var choice = choices.FirstOrDefault(c => c.SubBudgetLineId == l.SubBudgetLineId);
            if (choice is null) return (Result.Fail($"{label}: this sub-budget line no longer exists."), 0);
            if (!choice.IsOpen) return (Result.Fail($"{label}: sub-budget \"{choice.SubBudgetName}\" is not open, so nothing new can be paid from it."), 0);
            if (!already.Contains(choice.SubBudgetLineId!.Value) && BudgetLookups.OtherOffice(choice, office, label) is { } elsewhere)
                return (Result.Fail(elsewhere), 0);
            l.BudgetLineId = choice.BudgetLineId;
            if (string.IsNullOrWhiteSpace(l.Description)) return (Result.Fail($"{label}: describe the payment (for example \"Salaries, December 2026\")."), 0);
            if (l.Amount <= 0) return (Result.Fail($"{label}: enter an amount more than zero."), 0);
            if (Math.Round(l.Amount, 2) != l.Amount) return (Result.Fail($"{label}: use at most two decimals."), 0);
            if (l.PaidQuantity is decimal q && q < 0) return (Result.Fail($"{label}: the quantity cannot be negative."), 0);
            currency ??= choice.Currency;
            if (choice.Currency != currency)
                return (Result.Fail($"{label} is in {choice.Currency} but line 1 is in {currency}. One voucher pays in one currency: make another voucher for the other currency."), 0);
        }
        var budgetIds = lines.Select(l => l.BudgetLineId!.Value).Distinct().ToList();
        var budgets = await db.BudgetLines.AsNoTracking().Where(b => budgetIds.Contains(b.BudgetLineId)).ToDictionaryAsync(b => b.BudgetLineId);
        if (budgets.Count != budgetIds.Count) return (Result.Fail("A budget line no longer exists."), 0);

        var gross = lines.Sum(l => l.Amount);
        if (e.TaxWithheld < 0 || e.TaxWithheld > gross) return (Result.Fail("The tax withheld must be between zero and the voucher total."), 0);
        if (Math.Round(e.TaxWithheld, 2) != e.TaxWithheld) return (Result.Fail("Tax withheld: use at most two decimals."), 0);

        PaymentVoucher pv;
        var isNew = e.PVId == 0;
        if (isNew)
            pv = new PaymentVoucher { SourceType = DirectType, Status = "Draft", PreparedById = actor.UserId, CreatedAt = DateTime.Now };
        else
        {
            var existing = await db.PaymentVouchers.FirstOrDefaultAsync(v => v.PVId == e.PVId);
            if (existing is null) return (Result.Fail("This voucher no longer exists."), 0);
            if (existing.SourceType.Trim() != DirectType) return (Result.Fail("This voucher is not a direct payment voucher."), 0);
            var blocked = await EditCheckAsync(db, existing, actor);
            if (blocked is not null) return (Result.Fail(blocked), 0);
            pv = existing;
            db.Entry(pv).Property(v => v.RowVersion).OriginalValue = e.RowVersion!;
            pv.UpdatedAt = DateTime.Now;
        }
        pv.PayeeType = e.PayeeType;
        pv.SupplierId = supplierId;
        pv.PayeeUserId = payeeUserId;
        pv.PayeeName = payeeName;
        pv.PayeeReference = payeeReference;
        pv.LocationId = e.LocationId;
        pv.InvoiceNumber = Clean(e.InvoiceNumber);
        pv.InvoiceDate = e.InvoiceDate;
        pv.PaymentMethod = Clean(e.PaymentMethod);
        pv.BankAccount = Clean(e.BankAccount);
        pv.PVDate = e.PVDate;
        pv.Currency = currency!;
        pv.GrossAmount = gross;
        pv.TaxWithheld = e.TaxWithheld;
        pv.Description = Clean(e.Description);
        // the donor: the one chosen, else the donor of the budget lines' project (alter_24)
        if (await DonorService.CheckChosenAsync(db, e.DonorId, pv.DonorId) is { } donorProblem) return (Result.Fail(donorProblem), 0);
        pv.DonorId = e.DonorId ?? await DonorService.OfBudgetLinesAsync(db, budgetIds);

        if (isNew)
        {
            db.PaymentVouchers.Add(pv);
            for (var attempt = 0; ; attempt++)
            {
                pv.PVNumber = await NextNumberAsync(db, DateTime.Now.Year);
                var created = await db.TrySaveAsync();
                if (created.Ok) break;
                if (attempt == 4) return (created, 0);
            }
        }
        else
        {
            var header = await db.TrySaveAsync();
            if (!header.Ok) return (header, 0);
            db.PaymentVoucherLines.RemoveRange(await db.PaymentVoucherLines.Where(l => l.PVId == pv.PVId).ToListAsync());
            var removed = await db.TrySaveAsync();
            if (!removed.Ok) return (removed, 0);
        }

        // each line copies the budget line's exchange rate now (and again when the voucher is paid)
        db.PaymentVoucherLines.AddRange(lines.Select(l => new PaymentVoucherLine
        {
            PVId = pv.PVId, DocumentId = null, ItemId = null, BudgetLineId = l.BudgetLineId!.Value, SubBudgetLineId = l.SubBudgetLineId,
            Description = Clean(l.Description), PaidQuantity = l.PaidQuantity, Amount = l.Amount,
            ExchangeRate = budgets[l.BudgetLineId.Value].ExchangeRate
        }));
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);

        await tx.CommitAsync();
        return (Result.Success(), pv.PVId);
    }

    private static async Task<string> NextNumberAsync(ErbDbContext db, int year)
    {
        var prefix = $"PV-{year}-";
        var numbers = await db.PaymentVouchers.AsNoTracking().Where(v => v.PVNumber.StartsWith(prefix)).Select(v => v.PVNumber).ToListAsync();
        var max = numbers.Select(n => int.TryParse(n.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0)
            .DefaultIfEmpty(0).Max();
        return prefix + (max + 1).ToString("D4", CultureInfo.InvariantCulture);
    }

    // ============================================================ Submit, delete, cancel

    public async Task<Result> SubmitAsync(int pvId, Actor actor, int? nextUserId)
    {
        await using (var db = await factory.CreateDbContextAsync())
        {
            var pv = await db.PaymentVouchers.AsNoTracking().FirstOrDefaultAsync(v => v.PVId == pvId);
            if (pv is null) return Result.Fail("The voucher no longer exists.");
            if (pv.PreparedById != actor.UserId) return Result.Fail("Only the person who prepared the voucher can submit it.");
            if (pv.SourceType.Trim() == "AD")
            {
                var ad = await db.Advances.AsNoTracking().FirstOrDefaultAsync(a => a.AdvanceId == pv.AdvanceId);
                if (ad is null || ad.Status != "Approved") return Result.Fail("The advance is not approved, so it cannot be paid.");
                if (ad.RequesterId == actor.UserId) return Result.Fail("You cannot prepare the voucher for your own advance.");
                return await workflow.SubmitAsync("PV", pvId, actor.UserId, nextUserId);
            }
            var lines = await db.PaymentVoucherLines.AsNoTracking().Where(l => l.PVId == pvId).ToListAsync();
            if (lines.Count == 0) return Result.Fail("The voucher has no lines.");
            if (lines.Sum(l => l.Amount) != pv.GrossAmount) return Result.Fail("The lines do not add up to the voucher total. Save the voucher again.");

            if (pv.SourceType.Trim() == DirectType)
            {
                // a payment that is not a purchase carries its own evidence: payroll sheet, attendance or distribution list, contract
                if (!await db.Attachments.AnyAsync(a => a.PVId == pvId))
                    return Result.Fail("Attach the supporting document first (payroll sheet, attendance or distribution list, contract or invoice).");
                if (pv.PayeeUserId == actor.UserId) return Result.Fail("You cannot submit a voucher that pays yourself.");
                // the money must be there now; it is committed at final approval
                var notEnough = await BudgetCommitments.ApplyAsync(db, DirectAmounts(lines), new Dictionary<BudgetKey, decimal>(), check: true, apply: false);
                if (notEnough is not null) return Result.Fail(notEnough);
                return await workflow.SubmitAsync("PV", pvId, actor.UserId, nextUserId);
            }

            var doc = await db.PurchaseDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.DocumentId == pv.DocumentId);
            if (doc is null || !PaymentRules.IsPayable(doc)) return Result.Fail("The order is not open for payment.");
            var items = await db.PurchaseDocumentItems.AsNoTracking().Where(i => i.DocumentId == doc.DocumentId).ToDictionaryAsync(i => i.ItemId);
            var claimed = await PaymentRules.ClaimedByItemAsync(db, doc.DocumentId, pvId, PaymentRules.CountedStatuses);
            foreach (var l in lines.Where(l => l.ItemId != null))
            {
                var item = items[l.ItemId!.Value];
                if (claimed.GetValueOrDefault(item.ItemId) + l.Amount > PaymentRules.Payable(doc, item))
                    return Result.Fail($"\"{item.ItemDescription}\" has already been claimed by another voucher; reduce this line.");
            }
            var shortage = await CheckChargesAsync(db, lines);   // early warning; checked again when paid
            if (shortage is not null) return Result.Fail(shortage);
        }
        return await workflow.SubmitAsync("PV", pvId, actor.UserId, nextUserId);
    }

    /// <summary>Extra charges were never committed, so they are new spending: they must fit like a new commitment.</summary>
    private static Task<string?> CheckChargesAsync(ErbDbContext db, List<PaymentVoucherLine> lines)
    {
        var charges = lines.Where(l => l.ItemId == null)
            .GroupBy(l => new BudgetKey(l.BudgetLineId, l.SubBudgetLineId)).ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));
        return BudgetCommitments.ApplyAsync(db, charges, new Dictionary<BudgetKey, decimal>(), check: true, apply: false);
    }

    public async Task<Result> DeleteDraftAsync(int pvId, Actor actor, FileStore files)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var pv = await db.PaymentVouchers.FirstOrDefaultAsync(v => v.PVId == pvId);
        if (pv is null) return Result.Success();
        if (!(actor.IsAdmin || pv.PreparedById == actor.UserId)) return Result.Fail("Only the person who prepared this voucher (or an administrator) can delete it.");
        if (pv.Status != "Draft") return Result.Fail("Only a draft can be deleted. Cancel the voucher instead.");
        if (await db.WorkflowInstances.AnyAsync(w => w.DocType == "PV" && w.DocumentId == pvId))
            return Result.Fail("This voucher has been through approval, so it cannot be deleted. Cancel it instead.");

        var attachments = await db.Attachments.Where(a => a.PVId == pvId).ToListAsync();
        db.Attachments.RemoveRange(attachments);
        // the lines go first: the database only removes them with the voucher when they belong to an order
        db.PaymentVoucherLines.RemoveRange(await db.PaymentVoucherLines.Where(l => l.PVId == pvId).ToListAsync());
        db.PaymentVouchers.Remove(pv);
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        await tx.CommitAsync();
        foreach (var a in attachments) await files.DeleteAsync(a.FilePath);
        return result;
    }

    /// <summary>
    /// Cancels a voucher that has not been paid. An order or advance voucher has not moved the budget yet, so only the route
    /// is stopped; an approved direct voucher also gives back what it committed.
    /// </summary>
    public async Task<Result> CancelAsync(int pvId, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var pv = await db.PaymentVouchers.FirstOrDefaultAsync(v => v.PVId == pvId);
        if (pv is null) return Result.Fail("The voucher no longer exists.");
        if (!(actor.IsAdmin || pv.PreparedById == actor.UserId)) return Result.Fail("Only the person who prepared this voucher (or an administrator) can cancel it.");
        if (pv.Status is not ("Draft" or "InApproval" or "Approved")) return Result.Fail($"A {pv.Status} voucher cannot be cancelled.");
        if (pv.SourceType.Trim() == DirectType && pv.Status == "Approved")
        {
            var lines = await db.PaymentVoucherLines.AsNoTracking().Where(l => l.PVId == pvId).ToListAsync();
            var error = await BudgetCommitments.ApplyAsync(db, new Dictionary<BudgetKey, decimal>(), DirectAmounts(lines), check: false, apply: true);
            if (error is not null) return Result.Fail(error);
        }

        var now = DateTime.Now;
        var running = await db.WorkflowInstances.FirstOrDefaultAsync(w => w.DocType == "PV" && w.DocumentId == pvId && w.Status == "InProgress");
        if (running is not null)
        {
            foreach (var t in await db.WorkflowTasks.Where(t => t.InstanceId == running.InstanceId && t.Status == "Pending").ToListAsync())
            { t.Status = "Skipped"; t.CompletedAt = now; }
            running.Status = "Cancelled"; running.CompletedAt = now; running.CurrentStepOrder = null;
            db.Set<WorkflowHistory>().Add(new WorkflowHistory { InstanceId = running.InstanceId, Action = "Cancelled", FromUserId = actor.UserId, ActionAt = now, Note = "Voucher cancelled." });
        }
        pv.Status = "Cancelled";
        pv.CurrentHolderId = null;
        pv.UpdatedAt = now;
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        await tx.CommitAsync();
        return result;
    }

    // ============================================================ Payment

    /// <summary>Paying an advance voucher: no budget effect. The advance becomes Paid; the journal entry debits Employee Advances.</summary>
    private static async Task<Result> PayAdvanceAsync(ErbDbContext db, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx, PaymentVoucher pv,
        string method, DateOnly paymentDate, string? reference, string? bankAccount, int? cashLocationId, Actor actor)
    {
        var ad = await db.Advances.FirstOrDefaultAsync(a => a.AdvanceId == pv.AdvanceId);
        if (ad is null) return Result.Fail("The advance no longer exists.");
        if (ad.Status != "Approved") return Result.Fail("Only an approved advance can be paid.");
        if (ad.RequesterId == actor.UserId) return Result.Fail("You cannot record the payment of your own advance.");
        if (ad.Amount != pv.GrossAmount || ad.Currency.Trim() != pv.Currency.Trim()) return Result.Fail("The voucher no longer matches the advance.");

        var now = DateTime.Now;
        pv.Status = "Paid";
        pv.PaymentMethod = method;
        pv.CashLocationId = cashLocationId;
        pv.PaymentDate = paymentDate;
        pv.PaymentReference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (!string.IsNullOrWhiteSpace(bankAccount)) pv.BankAccount = bankAccount.Trim();
        pv.CurrentHolderId = null;
        pv.UpdatedAt = now;
        ad.Status = "Paid";
        ad.UpdatedAt = now;

        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        await tx.CommitAsync();
        return Result.Success();
    }

    /// <summary>
    /// Records the payment of an approved voucher. Every line copies the budget line's exchange rate again;
    /// Spent goes up by each line, and for order items Committed goes down by the same amount.
    /// A PO that is then delivered and fully paid becomes Paid; a fully paid and received direct purchase becomes Closed.
    /// An advance voucher does not touch the budget; it marks the advance Paid.
    /// </summary>
    public async Task<Result> MarkPaidAsync(int pvId, string method, DateOnly paymentDate, string? reference, string? bankAccount,
                                            int? cashOfficeId, Actor actor)
    {
        if (!actor.CanPay) return Result.Fail("Only the finance officer can record a payment.");
        if (!Methods.Contains(method)) return Result.Fail("Choose the payment method.");
        if (paymentDate == default || paymentDate > DateOnly.FromDateTime(DateTime.Today.AddDays(1))) return Result.Fail("Enter the payment date (not in the future).");
        if (method is "BankTransfer" or "Cheque" && string.IsNullOrWhiteSpace(reference))
            return Result.Fail(method == "Cheque" ? "Enter the cheque number." : "Enter the transfer reference.");

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var pv = await db.PaymentVouchers.FirstOrDefaultAsync(v => v.PVId == pvId);
        if (pv is null) return Result.Fail("The voucher no longer exists.");
        if (pv.Status != "Approved") return Result.Fail("Only an approved voucher can be paid.");
        if (!await LocationRules.CanUseAsync(db, "PV", pvId, actor.UserId)) return Result.Fail(LocationRules.Refused);
        var currency = pv.Currency.Trim();
        // the account must exist; for cash this also checks whose cash may be used
        var (cashLocationId, cashError) = await CashBoxes.ResolveAsync(db, actor.UserId, method, currency, cashOfficeId);
        if (cashError is not null) return Result.Fail(cashError);
        if (pv.SourceType.Trim() == "AD") return await PayAdvanceAsync(db, tx, pv, method, paymentDate, reference, bankAccount, cashLocationId, actor);
        // a direct voucher was committed at its final approval: paying it moves every line from Committed to Spent
        var isDirect = pv.SourceType.Trim() == DirectType;
        if (isDirect && pv.PayeeUserId == actor.UserId) return Result.Fail("You cannot record a payment to yourself.");

        var lines = await db.PaymentVoucherLines.Where(l => l.PVId == pvId).ToListAsync();
        if (lines.Count == 0) return Result.Fail("The voucher has no lines.");
        if (lines.Sum(l => l.Amount) != pv.GrossAmount) return Result.Fail("The lines do not add up to the voucher total.");

        PurchaseDocument? doc = null;
        if (!isDirect)
        {
            if (pv.DocumentId is not int documentId) return Result.Fail("The voucher has no order to pay.");
            doc = await db.PurchaseDocuments.FirstOrDefaultAsync(d => d.DocumentId == documentId);
            if (doc is null || !PaymentRules.IsPayable(doc)) return Result.Fail("The order is not open for payment.");

            var items = await db.PurchaseDocumentItems.AsNoTracking().Where(i => i.DocumentId == documentId).ToDictionaryAsync(i => i.ItemId);
            var claimed = await PaymentRules.ClaimedByItemAsync(db, documentId, pvId, PaymentRules.CountedStatuses);
            foreach (var l in lines.Where(l => l.ItemId != null))
            {
                var item = items[l.ItemId!.Value];
                if (claimed.GetValueOrDefault(item.ItemId) + l.Amount > PaymentRules.Payable(doc, item))
                    return Result.Fail($"\"{item.ItemDescription}\" has been claimed by another voucher, so this one would pay too much.");
            }

            var chargeError = await CheckChargesAsync(db, lines);
            if (chargeError is not null) return Result.Fail(chargeError);
        }

        var budgetIds = lines.Select(l => l.BudgetLineId).Distinct().ToList();
        var budgets = await db.BudgetLines.Where(b => budgetIds.Contains(b.BudgetLineId)).ToDictionaryAsync(b => b.BudgetLineId);
        var subIds = lines.Where(l => l.SubBudgetLineId != null).Select(l => l.SubBudgetLineId!.Value).Distinct().ToList();
        var subLines = await db.SubBudgetLines.Where(s => subIds.Contains(s.SubBudgetLineId)).ToDictionaryAsync(s => s.SubBudgetLineId);
        var subNames = await BudgetLookups.SubBudgetNamesAsync(db, lines.Select(l => l.SubBudgetLineId));
        foreach (var l in lines)
        {
            var budget = budgets[l.BudgetLineId];
            if (budget.Currency.Trim() != currency)
                return Result.Fail($"Budget line {budget.BudgetCode} is in {budget.Currency.Trim()} but the voucher is in {currency}.");
            l.ExchangeRate = budget.ExchangeRate;
            budget.SpentAmount += l.Amount;
            // order items and direct voucher lines were committed; an extra charge on an order was not
            var wasCommitted = l.ItemId is not null || isDirect;
            if (wasCommitted) budget.CommittedAmount = Math.Max(0m, budget.CommittedAmount - l.Amount);
            if (l.SubBudgetLineId is int subId)
            {
                var sub = subLines[subId];
                sub.SpentAmount += l.Amount;
                if (wasCommitted) sub.CommittedAmount = Math.Max(0m, sub.CommittedAmount - l.Amount);
            }
        }
        // a direct purchase that cost more than its estimate must also fit in the sub-budget before it is paid
        foreach (var sub in subLines.Values)
            if (sub.SpentAmount + sub.CommittedAmount > sub.Amount)
                return Result.Fail($"Sub-budget \"{subNames[sub.SubBudgetLineId]}\", line {budgets[sub.BudgetLineId].BudgetCode}: this payment would go over its amount " +
                                   $"({sub.Amount:N2}). Raise the amount in the sub-budget first (reopen it if it is closed).");
        // A charge that is not an order item (freight, tax) was never committed, so it must fit in what is left.
        foreach (var budget in budgets.Values)
            if (budget.SpentAmount + budget.CommittedAmount > budget.ApprovedAmount)
                return Result.Fail($"Budget line {budget.BudgetCode}: this payment would go over the approved amount ({budget.ApprovedAmount:N2} {budget.Currency.Trim()}).");

        var now = DateTime.Now;
        pv.Status = "Paid";
        pv.PaymentMethod = method;
        pv.CashLocationId = cashLocationId;
        pv.PaymentDate = paymentDate;
        pv.PaymentReference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (!string.IsNullOrWhiteSpace(bankAccount)) pv.BankAccount = bankAccount.Trim();
        pv.CurrentHolderId = null;
        pv.UpdatedAt = now;

        var saved = await db.TrySaveAsync();   // lines first, so the status check below sees them as paid
        if (!saved.Ok) return saved;
        if (doc is not null)
        {
            await PaymentRules.RefreshStatusAsync(db, doc);
            // items marked as fixed assets join the asset register, one asset per unit (alter_25)
            await VoucherAssets.AddForPaymentAsync(db, pv, lines, doc.LocationId, actor.UserId);
            saved = await db.TrySaveAsync();
            if (!saved.Ok) return saved;
        }

        await tx.CommitAsync();
        return Result.Success();
    }
}
