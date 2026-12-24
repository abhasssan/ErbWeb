using System.Globalization;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>Who is acting and what their roles allow. Built by the page from the sign-in claims.</summary>
public readonly record struct Actor(int UserId, bool IsAdmin, bool IsProcurement, bool IsFinance = false)
{
    /// <summary>May prepare purchase orders and record direct purchases.</summary>
    public bool CanBuy => IsAdmin || IsProcurement;

    /// <summary>May prepare payment vouchers.</summary>
    public bool CanPrepareVoucher => IsAdmin || IsFinance || IsProcurement;

    /// <summary>May record a payment and create its journal entry.</summary>
    public bool CanPay => IsAdmin || IsFinance;
}

// ---------------------------------------------------------------- edit models

public sealed class DocItemEdit
{
    public int ItemId { get; set; }
    public int? SourceItemId { get; set; }
    public string? SourceLabel { get; set; }
    /// <summary>For an item that comes from a request: the units the request asked for. Used for the warning only.</summary>
    public decimal SourceUnits { get; set; }
    /// <summary>For an item that comes from a request: the units on other orders that are not cancelled.</summary>
    public decimal OtherOrderedUnits { get; set; }
    /// <summary>The request item has a unit from the list, so the order keeps it.</summary>
    public bool UnitFromRequest { get; set; }
    /// <summary>The master budget line; the server takes it from the sub-budget line.</summary>
    public int? BudgetLineId { get; set; }
    /// <summary>The sub-budget line the money comes from. Empty only on items that go back to before sub-budgets.</summary>
    public int? SubBudgetLineId { get; set; }
    /// <summary>The saved budget line, as text. Shown on the screen, never saved.</summary>
    public string? BudgetLabel { get; set; }
    public string Description { get; set; } = "";
    public int? UnitId { get; set; }
    /// <summary>The unit's name as saved on the item.</summary>
    public string? Unit { get; set; }
    public decimal Quantity { get; set; } = 1;
    public decimal Frequency { get; set; } = 1;
    public decimal EstimatedUnitPrice { get; set; }
    public decimal? AgreedUnitPrice { get; set; }
    /// <summary>The item is a fixed asset of this category; empty = not an asset (alter_25).</summary>
    public int? AssetCategoryId { get; set; }
    /// <summary>Organisation or Donor; used only with AssetCategoryId.</summary>
    public string AssetOwnership { get; set; } = VoucherAssets.Organisation;
}

public sealed class BidEdit
{
    public int? SupplierId { get; set; }
    public decimal BidAmount { get; set; }
    public decimal? Score { get; set; }
    public bool IsSelected { get; set; }
    public string? Remarks { get; set; }
}

public sealed class ProcEdit
{
    public int? MethodId { get; set; }
    public string? MethodJustification { get; set; }
    public string? TenderReference { get; set; }
    public DateOnly? IssueDate { get; set; }
    public DateOnly? ClosingDate { get; set; }
    public DateOnly? EvaluationDate { get; set; }
    public string? EvaluationSummary { get; set; }
    public DateOnly? AwardDate { get; set; }
    public string? AwardJustification { get; set; }
    public string? ContractNumber { get; set; }
    public DateOnly? ContractStartDate { get; set; }
    public DateOnly? ContractEndDate { get; set; }
    public decimal? ContractValue { get; set; }
    public string? WarrantyPeriod { get; set; }
    public decimal? LatePenaltyPercent { get; set; }
    public decimal? AdvancePaymentPercent { get; set; }
    public decimal? RetentionPercent { get; set; }
    public bool PerformanceGuaranteeRequired { get; set; }
    public string? SpecialConditions { get; set; }
    public string? DonorRulesApplied { get; set; }
    public bool WaiverRequired { get; set; }
    public string? WaiverReference { get; set; }
    public bool ConflictOfInterestDeclared { get; set; }
}

public sealed class DocEdit
{
    public int DocumentId { get; set; }
    public string DocType { get; set; } = "PR";
    public DateOnly DocDate { get; set; }
    public DateOnly? RequiredByDate { get; set; }
    public string? Justification { get; set; }
    public string Priority { get; set; } = "Normal";
    public int? LocationId { get; set; }
    /// <summary>Set from the budget lines of the items; shown to the user, not typed.</summary>
    public string Currency { get; set; } = "";
    public string FulfilmentType { get; set; } = "PO";
    public int? SupplierId { get; set; }
    public string? PaymentTerms { get; set; }
    public string? DeliveryTerms { get; set; }
    public DateOnly? DeliveryDate { get; set; }
    public decimal? TaxAmount { get; set; }
    /// <summary>The donor; empty = taken from the budget lines' project when saved.</summary>
    public int? DonorId { get; set; }
    public byte[]? RowVersion { get; set; }
    public List<DocItemEdit> Items { get; set; } = new();
    public ProcEdit Proc { get; set; } = new();
    public List<BidEdit> Bids { get; set; } = new();
}

public sealed class DirectPurchaseLine
{
    public int ItemId { get; set; }
    public decimal Quantity { get; set; }
    public decimal Frequency { get; set; } = 1;
    public decimal UnitPrice { get; set; }
}

// ---------------------------------------------------------------- read models

/// <summary>A line a document can take money from: a line of a sub-budget (or, for old documents, of the master budget).</summary>
public sealed class BudgetLineOption
{
    public int BudgetLineId { get; set; }
    public int? SubBudgetLineId { get; set; }
    public int? SubBudgetId { get; set; }
    public string? SubBudgetName { get; set; }
    /// <summary>The office of the sub-budget; null = every office (alter_22).</summary>
    public int? OfficeId { get; set; }
    /// <summary>Status of the sub-budget; empty on an old line of the master budget.</summary>
    public string? Status { get; set; }
    public string ProjectCode { get; set; } = "";
    public string BudgetCode { get; set; } = "";
    public string? BudgetGroup { get; set; }
    public string? SubActivity { get; set; }
    public string? Description { get; set; }
    public string Currency { get; set; } = "";
    /// <summary>Base-currency units for 1 unit of <see cref="Currency"/> (the master budget line's rate).</summary>
    public decimal ExchangeRate { get; set; } = 1m;
    /// <summary>The donor of the budget line's project (alter_24).</summary>
    public int? DonorId { get; set; }
    /// <summary>Left on the sub-budget line; 0 when the sub-budget is not open.</summary>
    public decimal Available { get; set; }
    public string? Activity { get; set; }
    /// <summary>Unit of measure of the master budget line, if it has one.</summary>
    public string? Unit { get; set; }
    public decimal? UnitCost { get; set; }
    /// <summary>Unit quantity x duration of the master budget line; null when the line has no quantity.</summary>
    public decimal? BudgetedQty { get; set; }
    /// <summary>Units (quantity x frequency) already asked for on submitted requests and orders without a request.</summary>
    public decimal UsedQty { get; set; }
    public decimal? RemainingQty => BudgetedQty - UsedQty;
    /// <summary>What the line is for: its sub-activity, or else its activity. The description is not shown.</summary>
    public string? Detail => !string.IsNullOrWhiteSpace(SubActivity) ? SubActivity : Activity;

    /// <summary>A value that is different for every choice (old lines without a sub-budget are negative).</summary>
    public int Key => SubBudgetLineId ?? -BudgetLineId;
    public bool IsOpen => Status == SubBudgetStatus.Open;

    public string Label
    {
        get
        {
            var detail = Detail;
            return (SubBudgetName is null ? "" : $"{SubBudgetName}: ") + $"{ProjectCode} / {BudgetCode}"
                   + (string.IsNullOrWhiteSpace(detail) ? "" : $" - {detail}") + $" ({Currency})"
                   + (SubBudgetName is not null && !IsOpen ? $" [{Status}]" : "");
        }
    }
}

public sealed class DocListRow
{
    public int DocumentId { get; set; }
    public string DocNumber { get; set; } = "";
    public DateOnly DocDate { get; set; }
    public string Status { get; set; } = "";
    public string Currency { get; set; } = "";
    public decimal Amount { get; set; }
    public string? Party { get; set; }
    public string? Justification { get; set; }
    /// <summary>Set when a request was submitted over budget: what is over.</summary>
    public string? OverBudgetNote { get; set; }
    public string CreatedBy { get; set; } = "";
    public string? Holder { get; set; }
    public string Priority { get; set; } = "";
    public int Items { get; set; }
    public string? Source { get; set; }
    /// <summary>The status to show: a PO in its route is stored as Draft, see <see cref="PurchasingService.DisplayStatus"/>.</summary>
    public string DisplayStatus { get; set; } = "";
}

public sealed class DocItemView
{
    public int ItemId { get; set; }
    public int LineNumber { get; set; }
    public int BudgetLineId { get; set; }
    public string BudgetLabel { get; set; } = "";
    public string Description { get; set; } = "";
    public string? Unit { get; set; }
    public decimal Quantity { get; set; }
    public decimal Frequency { get; set; }
    public decimal EstimatedUnitPrice { get; set; }
    public decimal? AgreedUnitPrice { get; set; }
    /// <summary>In total units (quantity x frequency).</summary>
    public decimal? ReceivedQuantity { get; set; }
    public decimal? ActualQuantity { get; set; }
    public decimal? ActualFrequency { get; set; }
    public decimal? ActualUnitPrice { get; set; }
    public string? ActualSupplier { get; set; }
    public string? ReceiptNumber { get; set; }
    public DateOnly? PurchaseDate { get; set; }
    public string? SourceNumber { get; set; }
    /// <summary>"Fixed asset: Vehicles (organisation)" when the item is marked as an asset (alter_25).</summary>
    public string? AssetLabel { get; set; }
}

public sealed record OrderablePr(int DocumentId, string DocNumber, string Currency, int Remaining, int? LocationId, string? Justification, decimal Total);

public sealed record RelatedDoc(int Id, string Kind, string Number, string Status, string Relation);

public sealed class DocDetail
{
    public PurchaseDocument Doc { get; set; } = null!;
    public string Kind => Doc.DocType.Trim();
    public string CreatedBy { get; set; } = "";
    public string? Holder { get; set; }
    public string? Supplier { get; set; }
    /// <summary>The supplier's group, shown under its name.</summary>
    public string? SupplierGroup { get; set; }
    public string? Location { get; set; }
    public string? SourceNumber { get; set; }
    public int? PendingTaskId { get; set; }
    public int? PendingAssigneeId { get; set; }
    public string? PendingAssignee { get; set; }
    public List<DocItemView> Items { get; set; } = new();
    public List<RelatedDoc> Related { get; set; } = new();
    public string? MethodName { get; set; }
    /// <summary>A purchase order whose total is outside the amount limits of its procurement method: the warning. Nothing is blocked.</summary>
    public string? MethodLimitWarning { get; set; }
    /// <summary>The donor's name (alter_24); the logo is loaded by the document header.</summary>
    public string? DonorName { get; set; }
    /// <summary>Quantities that are more than was asked for or ordered. Shown to the reader; nothing is blocked.</summary>
    public List<string> QuantityWarnings { get; set; } = new();

    public bool Editable { get; set; }
    public bool CanSubmit { get; set; }
    public bool CanDelete { get; set; }
    public bool CanCancel { get; set; }
    public bool CanAttach { get; set; }
    public bool CanRecordPurchase { get; set; }
    public bool CanCreatePo { get; set; }

    public decimal Amount => Kind == "PO" ? Doc.TotalAmount ?? Doc.TotalEstimatedAmount : Doc.TotalEstimatedAmount;

    /// <summary>The status to show: a PO in its route is stored as Draft, see <see cref="PurchasingService.DisplayStatus"/>.</summary>
    public string DisplayStatus => PurchasingService.DisplayStatus(Kind, Doc.Status, Doc.CurrentHolderId, Doc.CreatedById);
}

/// <summary>
/// Purchase requests (PR) and purchase orders (PO): editing, submitting into the approval route, cancelling,
/// recording a direct purchase, and the lookups the screens need.
/// </summary>
public sealed class PurchasingService(IDbContextFactory<ErbDbContext> factory, WorkflowService workflow)
{
    public const int MaxItems = 200;

    /// <summary>
    /// A PO keeps the stored status Draft until its last approval issues it (the database has no in-approval status
    /// for a PO). For display: Draft with an approver holding it is "InApproval"; Draft held by its creator was
    /// returned for changes ("Returned"). A fresh draft has no holder.
    /// </summary>
    public static string DisplayStatus(string kind, string status, int? holderId, int creatorId)
    {
        if (kind.Trim() != "PO" || status != "Draft" || holderId is not int h) return status;
        return h == creatorId ? "Returned" : "InApproval";
    }

    // ============================================================ Lookups

    /// <summary>
    /// The lines of open sub-budgets, plus <paramref name="include"/>: lines already on the document, whose
    /// sub-budget may have been closed since.
    /// </summary>
    /// <summary>The used quantities leave out <paramref name="documentId"/>'s own items, so they are not counted twice while it is edited.</summary>
    /// <summary>The budget lines a user can choose: open sub-budgets of their office (see BudgetLookups.SubBudgetOfficeAsync), plus <paramref name="include"/>.</summary>
    public async Task<List<BudgetLineOption>> GetBudgetLineOptionsAsync(IEnumerable<int> include, int userId, int documentId = 0)
    {
        await using var db = await factory.CreateDbContextAsync();
        var office = await BudgetLookups.SubBudgetOfficeAsync(db, userId);
        return await BudgetLookups.SubBudgetLinesAsync(db, include.ToList(), null, null, documentId, office);
    }

    /// <summary>Approved suppliers, plus the one already on the document even if it is no longer approved.</summary>
    public async Task<List<Supplier>> GetSuppliersAsync(int? includeId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Suppliers.AsNoTracking()
            .Where(s => s.IsApproved || s.SupplierId == includeId).OrderBy(s => s.SupplierName).ToListAsync();
    }

    public async Task<List<Supplier>> GetAllSuppliersAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Suppliers.AsNoTracking().OrderBy(s => s.SupplierName).ToListAsync();
    }

    public async Task<List<ProcurementMethod>> GetMethodsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.ProcurementMethods.AsNoTracking().Where(m => m.IsActive).OrderBy(m => m.MethodId).ToListAsync();
    }

    /// <summary>Every procurement method, active or not, for the setup page.</summary>
    public async Task<List<ProcurementMethod>> GetAllMethodsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.ProcurementMethods.AsNoTracking().OrderBy(m => m.MethodId).ToListAsync();
    }

    /// <summary>The base currency (Accounting settings): the currency of the procurement method limits.</summary>
    public async Task<string> GetBaseCurrencyAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await ProcurementLimits.BaseCurrencyAsync(db);
    }

    /// <summary>
    /// Saves the amount limits of one procurement method (main office only). Either limit may be empty.
    /// Orders already submitted keep the warning recorded when they were submitted; the pages show the check against the new limits.
    /// </summary>
    public async Task<Result> SaveMethodLimitsAsync(int methodId, decimal? minAmount, decimal? maxAmount, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (await LocationRules.SetupBlockedAsync(db, userId) is { } blocked) return blocked;
        var method = await db.ProcurementMethods.FirstOrDefaultAsync(m => m.MethodId == methodId);
        if (method is null) return Result.Fail("This procurement method no longer exists.");
        minAmount = minAmount is decimal lo ? Math.Round(lo, 2) : null;
        maxAmount = maxAmount is decimal hi ? Math.Round(hi, 2) : null;
        if (minAmount < 0m || maxAmount < 0m) return Result.Fail("A limit cannot be negative.");
        if (minAmount is not null && maxAmount is not null && minAmount > maxAmount)
            return Result.Fail("The lowest amount cannot be more than the highest amount.");
        method.MinAmount = minAmount == 0m ? null : minAmount;   // 0 as the lowest amount means no lower limit
        method.MaxAmount = maxAmount;
        method.Currency = method.MinAmount is null && method.MaxAmount is null ? null : await ProcurementLimits.BaseCurrencyAsync(db);
        return await db.TrySaveAsync();
    }

    // ============================================================ Lists

    public async Task<List<DocListRow>> GetListAsync(string kind, string? status, int? createdBy, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        IQueryable<PurchaseDocument> query = db.PurchaseDocuments.AsNoTracking().Where(d => d.DocType == kind);
        if (kind == "PO" && status == "InApproval")
            query = query.Where(d => d.Status == "Draft" && d.CurrentHolderId != null && d.CurrentHolderId != d.CreatedById);
        else if (kind == "PO" && status == "Returned")
            query = query.Where(d => d.Status == "Draft" && d.CurrentHolderId == d.CreatedById);
        else if (kind == "PO" && status == "Draft")
            query = query.Where(d => d.Status == "Draft" && d.CurrentHolderId == null);
        else if (!string.IsNullOrEmpty(status)) query = query.Where(d => d.Status == status);
        if (createdBy is int uid) query = query.Where(d => d.CreatedById == uid);
        query = query.InScope(db, await LocationRules.ScopeAsync(db, userId), kind);

        var rows = await query.OrderByDescending(d => d.DocumentId).Take(500)
            .Select(d => new
            {
                d.DocumentId, d.DocNumber, d.DocDate, d.Status, d.Currency, d.TotalEstimatedAmount, d.TotalAmount, d.FulfilmentType,
                d.Justification, d.OverBudgetNote, d.SupplierId, d.CreatedById, d.CurrentHolderId, d.Priority, d.SourceDocumentId,
                Items = db.PurchaseDocumentItems.Count(i => i.DocumentId == d.DocumentId)
            }).ToListAsync();

        // Select before ToDictionaryAsync: without it EF reads every column of the table
        var users = await db.Users.AsNoTracking().Select(u => new { u.UserId, u.FullName }).ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var suppliers = await db.Suppliers.AsNoTracking().Select(s => new { s.SupplierId, s.SupplierName })
            .ToDictionaryAsync(s => s.SupplierId, s => s.SupplierName);
        var sourceIds = rows.Where(r => r.SourceDocumentId != null).Select(r => r.SourceDocumentId!.Value).Distinct().ToList();
        var sources = await db.PurchaseDocuments.AsNoTracking().Where(d => sourceIds.Contains(d.DocumentId))
            .ToDictionaryAsync(d => d.DocumentId, d => d.DocNumber);

        return rows.Select(r => new DocListRow
        {
            DocumentId = r.DocumentId, DocNumber = r.DocNumber, DocDate = r.DocDate, Status = r.Status, Currency = r.Currency.Trim(),
            Amount = kind == "PO" ? r.TotalAmount ?? r.TotalEstimatedAmount : r.TotalEstimatedAmount,
            Party = kind == "PO"
                ? (r.SupplierId is int s && suppliers.TryGetValue(s, out var sn) ? sn : null)
                : (r.FulfilmentType == "DirectPurchase" ? "Direct purchase" : "Purchase order"),
            Justification = r.Justification, OverBudgetNote = r.OverBudgetNote,
            CreatedBy = users.GetValueOrDefault(r.CreatedById, ""),
            Holder = r.CurrentHolderId is int h ? users.GetValueOrDefault(h) : null,
            Priority = r.Priority, Items = r.Items,
            Source = r.SourceDocumentId is int sd ? sources.GetValueOrDefault(sd) : null,
            DisplayStatus = DisplayStatus(kind, r.Status, r.CurrentHolderId, r.CreatedById)
        }).ToList();
    }

    // ============================================================ One document

    private static async Task<(int? TaskId, int? AssigneeId)> PendingTaskAsync(ErbDbContext db, string kind, int id)
    {
        var row = await (from t in db.WorkflowTasks.AsNoTracking()
                         join i in db.WorkflowInstances.AsNoTracking() on t.InstanceId equals i.InstanceId
                         where i.DocType == kind && i.DocumentId == id && i.Status == "InProgress" && t.Status == "Pending"
                         select new { t.TaskId, t.AssignedToId }).FirstOrDefaultAsync();
        if (row is null) return (null, null);
        return (row.TaskId, row.AssignedToId);
    }

    public async Task<DocDetail?> GetDetailAsync(int id, string kind, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        var doc = await db.PurchaseDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.DocumentId == id && d.DocType == kind);
        if (doc is null || !await LocationRules.CanViewAsync(db, kind, id, actor.UserId)) return null;
        var here = await LocationRules.CanUseAsync(db, kind, id, actor.UserId);

        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var detail = new DocDetail
        {
            Doc = doc,
            CreatedBy = users.GetValueOrDefault(doc.CreatedById, ""),
            Holder = doc.CurrentHolderId is int h ? users.GetValueOrDefault(h) : null
        };
        if (doc.SupplierId is int sid
            && await db.Suppliers.AsNoTracking().Where(s => s.SupplierId == sid).Select(s => new { s.SupplierName, s.SupplierGroup }).FirstOrDefaultAsync() is { } supplier)
        {
            detail.Supplier = supplier.SupplierName;
            detail.SupplierGroup = string.IsNullOrWhiteSpace(supplier.SupplierGroup) ? null : supplier.SupplierGroup.Trim();
        }
        if (doc.LocationId is int lid)
            detail.Location = await db.Locations.AsNoTracking().Where(l => l.LocationId == lid).Select(l => l.LocationName).FirstOrDefaultAsync();
        if (doc.SourceDocumentId is int src)
            detail.SourceNumber = await db.PurchaseDocuments.AsNoTracking().Where(d => d.DocumentId == src).Select(d => d.DocNumber).FirstOrDefaultAsync();

        var items = await db.PurchaseDocumentItems.AsNoTracking().Where(i => i.DocumentId == id).OrderBy(i => i.LineNumber).ToListAsync();
        var lineIds = items.Select(i => i.BudgetLineId).Distinct().ToList();
        var lines = await (from b in db.BudgetLines.AsNoTracking()
                           join p in db.Projects.AsNoTracking() on b.ProjectId equals p.ProjectId
                           where lineIds.Contains(b.BudgetLineId)
                           select new { b.BudgetLineId, p.ProjectCode, b.BudgetCode }).ToDictionaryAsync(x => x.BudgetLineId);
        var subNames = await BudgetLookups.SubBudgetNamesAsync(db, items.Select(i => i.SubBudgetLineId));
        var suppliers = await db.Suppliers.AsNoTracking().Select(s => new { s.SupplierId, s.SupplierName })
            .ToDictionaryAsync(s => s.SupplierId, s => s.SupplierName);

        var sourceItemIds = items.Where(i => i.SourceItemId != null).Select(i => i.SourceItemId!.Value).Distinct().ToList();
        var sourceNumbers = new Dictionary<int, string>();
        if (sourceItemIds.Count > 0)
        {
            var rows = await (from si in db.PurchaseDocumentItems.AsNoTracking()
                              join sd in db.PurchaseDocuments.AsNoTracking() on si.DocumentId equals sd.DocumentId
                              where sourceItemIds.Contains(si.ItemId)
                              select new { Item = si, sd.DocNumber }).ToListAsync();
            sourceNumbers = rows.ToDictionary(r => r.Item.ItemId, r => $"{r.DocNumber} #{r.Item.LineNumber}");

            if (kind == "PO" && doc.Status != "Cancelled")
            {
                var others = await OrderedByOthersAsync(db, sourceItemIds, id);
                foreach (var r in rows.OrderBy(x => x.Item.ItemId))
                {
                    var thisOrder = items.Where(i => i.SourceItemId == r.Item.ItemId).Sum(ItemUnits.Requested);
                    var warning = ItemUnits.OverRequest(sourceNumbers[r.Item.ItemId], r.Item.ItemDescription, r.Item.Unit,
                        ItemUnits.Requested(r.Item), others.GetValueOrDefault(r.Item.ItemId), thisOrder);
                    if (warning is not null) detail.QuantityWarnings.Add(warning);
                }
            }
        }

        var assetCategoryIds = items.Where(i => i.AssetCategoryId != null).Select(i => i.AssetCategoryId!.Value).Distinct().ToList();
        var assetCategoryNames = assetCategoryIds.Count == 0 ? new Dictionary<int, string>()
            : await db.AssetCategories.AsNoTracking().Where(c => assetCategoryIds.Contains(c.CategoryId))
                .ToDictionaryAsync(c => c.CategoryId, c => c.CategoryName);

        detail.Items = items.Select(i => new DocItemView
        {
            ItemId = i.ItemId, LineNumber = i.LineNumber, BudgetLineId = i.BudgetLineId,
            BudgetLabel = BudgetLookups.Label(lines.TryGetValue(i.BudgetLineId, out var bl) ? $"{bl.ProjectCode} / {bl.BudgetCode}" : "",
                subNames, i.SubBudgetLineId),
            Description = i.ItemDescription, Unit = i.Unit, Quantity = i.Quantity, Frequency = i.Frequency,
            EstimatedUnitPrice = i.EstimatedUnitPrice,
            AgreedUnitPrice = i.AgreedUnitPrice, ReceivedQuantity = i.ReceivedQuantity, ActualQuantity = i.ActualQuantity,
            ActualFrequency = i.ActualFrequency, ActualUnitPrice = i.ActualUnitPrice,
            ActualSupplier = i.ActualSupplierId is int a ? suppliers.GetValueOrDefault(a) : null,
            ReceiptNumber = i.ReceiptNumber, PurchaseDate = i.PurchaseDate,
            SourceNumber = i.SourceItemId is int si2 ? sourceNumbers.GetValueOrDefault(si2) : null,
            AssetLabel = VoucherAssets.Describe(i.AssetCategoryId, i.AssetOwnership, assetCategoryNames)
        }).ToList();

        detail.QuantityWarnings.AddRange(items.Select(i => ItemUnits.OverReceived(doc, i)).OfType<string>());

        // related documents
        var itemIds = items.Select(i => i.ItemId).ToList();
        if (kind == "PR")
        {
            var pos = await (from pi in db.PurchaseDocumentItems.AsNoTracking()
                             join pd in db.PurchaseDocuments.AsNoTracking() on pi.DocumentId equals pd.DocumentId
                             where pi.SourceItemId != null && itemIds.Contains(pi.SourceItemId.Value)
                             select new { pd.DocumentId, pd.DocNumber, pd.Status, pd.CurrentHolderId, pd.CreatedById }).Distinct().ToListAsync();
            detail.Related.AddRange(pos.Select(p => new RelatedDoc(p.DocumentId, "PO", p.DocNumber,
                DisplayStatus("PO", p.Status, p.CurrentHolderId, p.CreatedById), "Purchase order")));
        }
        else if (sourceItemIds.Count > 0)
        {
            var prs = await (from si in db.PurchaseDocumentItems.AsNoTracking()
                             join pd in db.PurchaseDocuments.AsNoTracking() on si.DocumentId equals pd.DocumentId
                             where sourceItemIds.Contains(si.ItemId)
                             select new { pd.DocumentId, pd.DocNumber, pd.Status }).Distinct().ToListAsync();
            detail.Related.AddRange(prs.Select(p => new RelatedDoc(p.DocumentId, "PR", p.DocNumber, p.Status, "Purchase request")));
        }
        var receipts = await db.GoodsReceipts.AsNoTracking().Where(g => g.DocumentId == id).OrderBy(g => g.GRId)
            .Select(g => new { g.GRId, g.GRNumber, g.Status }).ToListAsync();
        detail.Related.AddRange(receipts.Select(g => new RelatedDoc(g.GRId, "GR", g.GRNumber, g.Status, "Goods receipt")));
        var vouchers = await db.PaymentVouchers.AsNoTracking().Where(v => v.DocumentId == id).OrderBy(v => v.PVId)
            .Select(v => new { v.PVId, v.PVNumber, v.Status }).ToListAsync();
        detail.Related.AddRange(vouchers.Select(v => new RelatedDoc(v.PVId, "PV", v.PVNumber, v.Status, "Payment voucher")));

        if (kind == "PO")
            detail.MethodName = await (from p in db.ProcurementDetails.AsNoTracking()
                                       join m in db.ProcurementMethods.AsNoTracking() on p.MethodId equals m.MethodId
                                       where p.DocumentId == id select m.MethodName).FirstOrDefaultAsync();
        if (kind == "PO")
            detail.MethodLimitWarning = await ProcurementLimits.WarningAsync(db, id);
        if (doc.DonorId is int donorId)
            detail.DonorName = await db.Donors.AsNoTracking().Where(x => x.DonorId == donorId).Select(x => x.DonorName).FirstOrDefaultAsync();

        // what the signed-in user may do
        var (taskId, assigneeId) = await PendingTaskAsync(db, kind, id);
        detail.PendingTaskId = taskId;
        detail.PendingAssigneeId = assigneeId;
        detail.PendingAssignee = assigneeId is int pa ? users.GetValueOrDefault(pa) : null;
        var inApproval = assigneeId is int a2 && a2 != doc.CreatedById;
        var hasRoute = await db.WorkflowInstances.AnyAsync(i => i.DocType == kind && i.DocumentId == id);
        var ownerOrAdmin = actor.IsAdmin || doc.CreatedById == actor.UserId;
        var statusEditable = kind == "PR" ? doc.Status is "Draft" or "Returned" : doc.Status == "Draft";
        var roleOk = kind == "PR" || actor.CanBuy;

        detail.Editable = ownerOrAdmin && roleOk && statusEditable && !inApproval;
        detail.CanSubmit = doc.CreatedById == actor.UserId && roleOk && statusEditable && !inApproval;
        detail.CanDelete = ownerOrAdmin && doc.Status == "Draft" && !hasRoute;
        detail.CanCancel = ownerOrAdmin && doc.Status is not ("Cancelled" or "Closed" or "Rejected" or "Paid");
        detail.CanAttach = (ownerOrAdmin || (actor.CanBuy && here)) && doc.Status != "Cancelled";
        detail.CanRecordPurchase = here && kind == "PR" && doc.FulfilmentType == "DirectPurchase" && doc.Status == "Approved" && actor.CanBuy;
        detail.CanCreatePo = here && kind == "PR" && doc.FulfilmentType == "PO" && doc.Status == "Approved" && actor.CanBuy;
        return detail;
    }

    // ============================================================ Edit models

    /// <summary>Units (quantity x frequency) already ordered on other (not cancelled) purchase orders, by PR item.</summary>
    internal static async Task<Dictionary<int, decimal>> OrderedByOthersAsync(ErbDbContext db, List<int> sourceItemIds, int excludePoId)
    {
        if (sourceItemIds.Count == 0) return new Dictionary<int, decimal>();
        var rows = await (from pi in db.PurchaseDocumentItems.AsNoTracking()
                          join pd in db.PurchaseDocuments.AsNoTracking() on pi.DocumentId equals pd.DocumentId
                          where pi.SourceItemId != null && sourceItemIds.Contains(pi.SourceItemId.Value)
                                && pd.DocumentId != excludePoId && pd.Status != "Cancelled"
                          select new { Source = pi.SourceItemId!.Value, pi.Quantity, pi.Frequency }).ToListAsync();
        return rows.GroupBy(r => r.Source).ToDictionary(g => g.Key, g => g.Sum(r => ItemUnits.Total(r.Quantity, r.Frequency)));
    }

    public async Task<DocEdit?> GetEditAsync(int id, string kind)
    {
        await using var db = await factory.CreateDbContextAsync();
        var doc = await db.PurchaseDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.DocumentId == id && d.DocType == kind);
        if (doc is null) return null;

        var edit = new DocEdit
        {
            DocumentId = doc.DocumentId, DocType = kind, DocDate = doc.DocDate, RequiredByDate = doc.RequiredByDate,
            Justification = doc.Justification, Priority = doc.Priority, LocationId = doc.LocationId, Currency = doc.Currency.Trim(),
            FulfilmentType = doc.FulfilmentType ?? "PO", SupplierId = doc.SupplierId, PaymentTerms = doc.PaymentTerms,
            DeliveryTerms = doc.DeliveryTerms, DeliveryDate = doc.DeliveryDate, TaxAmount = doc.TaxAmount, RowVersion = doc.RowVersion,
            DonorId = doc.DonorId
        };

        var items = await db.PurchaseDocumentItems.AsNoTracking().Where(i => i.DocumentId == id).OrderBy(i => i.LineNumber).ToListAsync();
        var sourceIds = items.Where(i => i.SourceItemId != null).Select(i => i.SourceItemId!.Value).Distinct().ToList();
        var sources = new Dictionary<int, (PurchaseDocumentItem Item, string Number)>();
        if (sourceIds.Count > 0)
        {
            var rows = await (from si in db.PurchaseDocumentItems.AsNoTracking()
                              join sd in db.PurchaseDocuments.AsNoTracking() on si.DocumentId equals sd.DocumentId
                              where sourceIds.Contains(si.ItemId) select new { Item = si, sd.DocNumber }).ToListAsync();
            sources = rows.ToDictionary(r => r.Item.ItemId, r => (r.Item, r.DocNumber));
        }
        var ordered = await OrderedByOthersAsync(db, sourceIds, id);
        var labels = await BudgetLookups.ItemLabelsAsync(db, items);

        edit.Items = items.Select(i =>
        {
            var item = new DocItemEdit
            {
                ItemId = i.ItemId, SourceItemId = i.SourceItemId, BudgetLineId = i.BudgetLineId, SubBudgetLineId = i.SubBudgetLineId,
                BudgetLabel = labels.GetValueOrDefault(i.ItemId), Description = i.ItemDescription,
                UnitId = i.UnitId, Unit = i.Unit, Quantity = i.Quantity, Frequency = i.Frequency,
                EstimatedUnitPrice = i.EstimatedUnitPrice, AgreedUnitPrice = i.AgreedUnitPrice,
                AssetCategoryId = i.AssetCategoryId, AssetOwnership = i.AssetOwnership ?? VoucherAssets.Organisation
            };
            if (i.SourceItemId is int sid && sources.TryGetValue(sid, out var s))
            {
                item.SourceLabel = $"{s.Number} #{s.Item.LineNumber}";
                item.SourceUnits = ItemUnits.Requested(s.Item);
                item.OtherOrderedUnits = ordered.GetValueOrDefault(sid);
                if (s.Item.UnitId is not null)
                {
                    item.UnitFromRequest = true;
                    item.UnitId = s.Item.UnitId;
                    item.Unit = s.Item.Unit;
                }
            }
            return item;
        }).ToList();

        if (kind == "PO")
        {
            var pd = await db.ProcurementDetails.AsNoTracking().FirstOrDefaultAsync(p => p.DocumentId == id);
            if (pd is not null)
            {
                edit.Proc = new ProcEdit
                {
                    MethodId = pd.MethodId, MethodJustification = pd.MethodJustification, TenderReference = pd.TenderReference,
                    IssueDate = pd.IssueDate, ClosingDate = pd.ClosingDate, EvaluationDate = pd.EvaluationDate,
                    EvaluationSummary = pd.EvaluationSummary, AwardDate = pd.AwardDate, AwardJustification = pd.AwardJustification,
                    ContractNumber = pd.ContractNumber, ContractStartDate = pd.ContractStartDate, ContractEndDate = pd.ContractEndDate,
                    ContractValue = pd.ContractValue, WarrantyPeriod = pd.WarrantyPeriod, LatePenaltyPercent = pd.LatePenaltyPercent,
                    AdvancePaymentPercent = pd.AdvancePaymentPercent, RetentionPercent = pd.RetentionPercent,
                    PerformanceGuaranteeRequired = pd.PerformanceGuaranteeRequired, SpecialConditions = pd.SpecialConditions,
                    DonorRulesApplied = pd.DonorRulesApplied, WaiverRequired = pd.WaiverRequired, WaiverReference = pd.WaiverReference,
                    ConflictOfInterestDeclared = pd.ConflictOfInterestDeclared
                };
                var bids = await db.ProcurementBids.AsNoTracking().Where(b => b.ProcurementId == pd.ProcurementId).OrderBy(b => b.BidId).ToListAsync();
                edit.Bids = bids.Select(b => new BidEdit
                {
                    SupplierId = b.SupplierId, BidAmount = b.BidAmount, Score = b.Score, IsSelected = b.IsSelected, Remarks = b.Remarks
                }).ToList();
            }
        }
        return edit;
    }

    /// <summary>Approved purchase requests (to be fulfilled by a PO) that still have items nobody has ordered.</summary>
    public async Task<List<OrderablePr>> GetOrderablePrsAsync(int excludePoId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var prs = await db.PurchaseDocuments.AsNoTracking()
            .Where(d => d.DocType == "PR" && d.Status == "Approved" && d.FulfilmentType == "PO")
            .OrderByDescending(d => d.DocumentId).ToListAsync();
        var scope = await LocationRules.ScopeAsync(db, userId);
        prs = prs.Where(p => scope.Allows(p.LocationId)).ToList();
        if (prs.Count == 0) return new();
        var prIds = prs.Select(p => p.DocumentId).ToList();
        var items = await db.PurchaseDocumentItems.AsNoTracking().Where(i => prIds.Contains(i.DocumentId)).ToListAsync();
        var ordered = await OrderedByOthersAsync(db, items.Select(i => i.ItemId).ToList(), excludePoId);

        return prs.Select(p => new OrderablePr(p.DocumentId, p.DocNumber, p.Currency.Trim(),
                items.Count(i => i.DocumentId == p.DocumentId && ItemUnits.Requested(i) - ordered.GetValueOrDefault(i.ItemId) > 0), p.LocationId, p.Justification, p.TotalEstimatedAmount))
            .Where(x => x.Remaining > 0).ToList();
    }

    /// <summary>The items of an approved PR that are not yet ordered, ready to be added to a PO.</summary>
    public async Task<List<DocItemEdit>> GetOrderableItemsAsync(int prId, int excludePoId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var pr = await db.PurchaseDocuments.AsNoTracking()
            .FirstOrDefaultAsync(d => d.DocumentId == prId && d.DocType == "PR" && d.Status == "Approved" && d.FulfilmentType == "PO");
        if (pr is null || !(await LocationRules.ScopeAsync(db, userId)).Allows(pr.LocationId)) return new();
        var items = await db.PurchaseDocumentItems.AsNoTracking().Where(i => i.DocumentId == prId).OrderBy(i => i.LineNumber).ToListAsync();
        var ordered = await OrderedByOthersAsync(db, items.Select(i => i.ItemId).ToList(), excludePoId);
        var labels = await BudgetLookups.ItemLabelsAsync(db, items);
        return items
            .Select(i => new { Item = i, Other = ordered.GetValueOrDefault(i.ItemId) })
            .Where(x => ItemUnits.Requested(x.Item) - x.Other > 0)
            .Select(x =>
            {
                var (quantity, frequency) = ItemUnits.Split(x.Item.Quantity, x.Item.Frequency, ItemUnits.Requested(x.Item) - x.Other);
                return new DocItemEdit
                {
                    SourceItemId = x.Item.ItemId, SourceLabel = $"{pr.DocNumber} #{x.Item.LineNumber}",
                    SourceUnits = ItemUnits.Requested(x.Item), OtherOrderedUnits = x.Other,
                    BudgetLineId = x.Item.BudgetLineId, SubBudgetLineId = x.Item.SubBudgetLineId, BudgetLabel = labels.GetValueOrDefault(x.Item.ItemId),
                    Description = x.Item.ItemDescription, UnitId = x.Item.UnitId, Unit = x.Item.Unit, UnitFromRequest = x.Item.UnitId is not null,
                    Quantity = quantity, Frequency = frequency,
                    EstimatedUnitPrice = x.Item.EstimatedUnitPrice, AgreedUnitPrice = x.Item.EstimatedUnitPrice,
                    // the order keeps the request's asset choice; the buyer may still change it
                    AssetCategoryId = x.Item.AssetCategoryId, AssetOwnership = x.Item.AssetOwnership ?? VoucherAssets.Organisation
                };
            }).ToList();
    }

    /// <summary>A new purchase order started from an approved purchase request.</summary>
    public async Task<DocEdit?> NewPoFromPrAsync(int prId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var pr = await db.PurchaseDocuments.AsNoTracking()
            .FirstOrDefaultAsync(d => d.DocumentId == prId && d.DocType == "PR" && d.Status == "Approved" && d.FulfilmentType == "PO");
        if (pr is null) return null;
        var items = await GetOrderableItemsAsync(prId, 0, userId);
        if (items.Count == 0) return null;
        return new DocEdit
        {
            DocType = "PO", DocDate = DateOnly.FromDateTime(DateTime.Today), RequiredByDate = pr.RequiredByDate,
            Justification = pr.Justification, Priority = pr.Priority, LocationId = pr.LocationId, Currency = pr.Currency.Trim(),
            DonorId = pr.DonorId, Items = items
        };
    }

    // ============================================================ Save

    private sealed record SourceCheck(string? Error, Dictionary<int, PurchaseDocumentItem> Items, int? PrimaryDocumentId, List<int?>? Locations = null);

    private static async Task<SourceCheck> CheckSourcesAsync(ErbDbContext db, DocEdit e, string currency)
    {
        var none = new Dictionary<int, PurchaseDocumentItem>();
        var sourced = e.Items.Where(i => i.SourceItemId != null).ToList();
        if (sourced.Count == 0) return new SourceCheck(null, none, null);

        var ids = sourced.Select(i => i.SourceItemId!.Value).Distinct().ToList();
        var sourceItems = await db.PurchaseDocumentItems.AsNoTracking().Where(i => ids.Contains(i.ItemId)).ToListAsync();
        if (sourceItems.Count != ids.Count) return new SourceCheck("An item of a purchase request no longer exists.", none, null);

        var docIds = sourceItems.Select(i => i.DocumentId).Distinct().ToList();
        var docs = await db.PurchaseDocuments.AsNoTracking().Where(d => docIds.Contains(d.DocumentId)).ToListAsync();
        foreach (var d in docs)
        {
            if (d.DocType != "PR" || d.Status != "Approved" || d.FulfilmentType != "PO")
                return new SourceCheck($"{d.DocNumber} is not an approved purchase request that goes to a purchase order.", none, null);
            if (d.Currency.Trim() != currency)
                return new SourceCheck($"{d.DocNumber} is in {d.Currency.Trim()}, but this order is in {currency}.", none, null);
            if (e.DocDate < d.DocDate)
                return new SourceCheck($"The order date cannot be before the date of {d.DocNumber} ({d.DocDate:yyyy-MM-dd}).", none, null);
        }

        // ordering more units than the request asked for is allowed; the screens show a warning
        foreach (var group in sourced.GroupBy(i => i.SourceItemId!.Value))
        {
            var src = sourceItems.First(i => i.ItemId == group.Key);
            if (group.Any(i => i.BudgetLineId != src.BudgetLineId || i.SubBudgetLineId != src.SubBudgetLineId))
                return new SourceCheck($"\"{src.ItemDescription}\" must stay on the budget line and sub-budget of the purchase request.", none, null);
        }

        var primaryDoc = sourceItems.First(i => i.ItemId == sourced[0].SourceItemId).DocumentId;
        return new SourceCheck(null, sourceItems.ToDictionary(i => i.ItemId), primaryDoc, docs.Select(d => d.LocationId).Distinct().ToList());
    }

    private static async Task<string?> EditCheckAsync(ErbDbContext db, PurchaseDocument doc, Actor actor)
    {
        var kind = doc.DocType.Trim();
        if (!(actor.IsAdmin || doc.CreatedById == actor.UserId))
            return "Only the person who prepared this document (or an administrator) can edit it.";
        if (kind == "PO" && !actor.CanBuy) return "Only procurement staff can edit purchase orders.";
        var statusOk = kind == "PR" ? doc.Status is "Draft" or "Returned" : doc.Status == "Draft";
        if (!statusOk) return $"A {doc.Status} document cannot be edited.";
        var (_, assignee) = await PendingTaskAsync(db, kind, doc.DocumentId);
        if (assignee is int a && a != doc.CreatedById) return "This document is in approval and cannot be edited.";
        return null;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? ValidateHeader(DocEdit e)
    {
        if (e.DocType is not ("PR" or "PO")) return "Unknown document type.";
        if (e.DocDate == default) return "Enter the document date.";
        if (e.RequiredByDate is DateOnly r && r < e.DocDate) return "The required-by date cannot be before the document date.";
        if (e.Items.Count == 0) return "Add at least one item.";
        if (e.Items.Count > MaxItems) return $"A document can have at most {MaxItems} items.";
        if (e.Priority is not ("Normal" or "Urgent")) return "Priority must be Normal or Urgent.";
        if (string.IsNullOrWhiteSpace(e.Justification))
            return e.DocType == "PR" ? "Write the justification: why the items are needed and what they are for."
                                     : "Write the justification of the order.";
        if (e.Justification.Trim().Length > 1000) return "The justification is too long (1000 characters at most).";
        for (var n = 0; n < e.Items.Count; n++)
        {
            var i = e.Items[n];
            var label = $"Item {n + 1}";
            var fromRequest = e.DocType == "PO" && i.SourceItemId is not null;
            if (!fromRequest && i.SubBudgetLineId is null) return $"{label}: choose a budget line from a sub-budget.";
            if (string.IsNullOrWhiteSpace(i.Description)) return $"{label}: enter a description.";
            if (i.Description.Trim().Length > 500) return $"{label}: the description is too long (500 characters at most).";
            if (ItemUnits.Check(i.Quantity, i.Frequency) is { } wrong) return $"{label}: {wrong}";
            if (i.EstimatedUnitPrice < 0 || (i.AgreedUnitPrice ?? 0m) < 0) return $"{label}: prices cannot be negative.";
        }
        if (e.DocType == "PR" && e.FulfilmentType is not ("PO" or "DirectPurchase")) return "Choose how the request is fulfilled.";
        if (e.DocType == "PO")
        {
            if (e.SupplierId is null) return "Choose the supplier.";
            if ((e.TaxAmount ?? 0m) < 0) return "The tax amount cannot be negative.";
            if (e.DeliveryDate is DateOnly dd && dd < e.DocDate) return "The delivery date cannot be before the order date.";
        }
        return null;
    }

    private static string? ValidateProcurement(ProcEdit p, List<BidEdit> bids, DateOnly poDate)
    {
        if (ProcurementDateError(p, poDate) is { } dateError) return dateError;
        foreach (var (name, value) in new[] { ("late penalty", p.LatePenaltyPercent), ("advance payment", p.AdvancePaymentPercent), ("retention", p.RetentionPercent) })
            if (value is decimal v && (v < 0 || v > 100)) return $"The {name} percentage must be between 0 and 100.";
        var real = bids.Where(b => b.SupplierId is not null).ToList();
        if (real.GroupBy(b => b.SupplierId).Any(g => g.Count() > 1)) return "A supplier appears twice in the bids.";
        if (real.Count(b => b.IsSelected) > 1) return "Only one bid can be the winning bid.";
        if (real.Any(b => b.BidAmount < 0)) return "A bid amount cannot be negative.";
        return null;
    }

    /// <summary>
    /// The procurement steps happen in order: issue, closing, evaluation, award, then the order itself;
    /// the contract starts on or after the award and ends on or after it starts. Dates left empty are skipped.
    /// </summary>
    internal static string? ProcurementDateError(ProcEdit p, DateOnly poDate)
    {
        var steps = new (string Name, DateOnly? Date)[]
        {
            ("issue date", p.IssueDate), ("closing date", p.ClosingDate),
            ("evaluation date", p.EvaluationDate), ("award date", p.AwardDate)
        };
        for (var n = 1; n < steps.Length; n++)
        {
            if (steps[n].Date is not DateOnly later) continue;
            // compare with the nearest earlier step that has a date
            for (var m = n - 1; m >= 0; m--)
            {
                if (steps[m].Date is not DateOnly earlier) continue;
                if (later < earlier) return $"The {steps[n].Name} ({later:yyyy-MM-dd}) cannot be before the {steps[m].Name} ({earlier:yyyy-MM-dd}).";
                break;
            }
        }
        if (poDate != default)
            foreach (var (name, date) in steps)
                if (date is DateOnly d && d > poDate)
                    return $"The {name} ({d:yyyy-MM-dd}) cannot be after the purchase order date ({poDate:yyyy-MM-dd}).";
        if (p.AwardDate is DateOnly award && p.ContractStartDate is DateOnly start && start < award)
            return "The contract start date cannot be before the award date.";
        if (p.ContractStartDate is DateOnly s && p.ContractEndDate is DateOnly en && en < s)
            return "The contract end date cannot be before its start date.";
        return null;
    }

    public async Task<(Result Result, int DocumentId)> SaveAsync(DocEdit e, Actor actor)
    {
        var kind = e.DocType;
        var invalid = ValidateHeader(e);
        if (invalid is not null) return (Result.Fail(invalid), 0);
        if (kind == "PO" && !actor.CanBuy) return (Result.Fail("Only procurement staff can prepare purchase orders."), 0);
        if (kind == "PO")
        {
            invalid = ValidateProcurement(e.Proc, e.Bids, e.DocDate);
            if (invalid is not null) return (Result.Fail(invalid), 0);
        }
        if (e.DocumentId != 0 && e.RowVersion is null) return (Result.Fail("Reload the page and try again."), 0);

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        // the sub-budget line decides the budget line; items taken from a request are checked against it below
        var placed = await PlaceOnBudgetAsync(db, e, actor.UserId);
        if (placed is not null) return (Result.Fail(placed), 0);

        // budget lines decide the currency
        var lineIds = e.Items.Select(i => i.BudgetLineId!.Value).Distinct().ToList();
        var lines = await db.BudgetLines.AsNoTracking().Where(b => lineIds.Contains(b.BudgetLineId)).ToListAsync();
        if (lines.Count != lineIds.Count) return (Result.Fail("A budget line no longer exists."), 0);
        var currency = lines[0].Currency.Trim();
        if (lines.Any(l => l.Currency.Trim() != currency))
            return (Result.Fail("All items of one document must use budget lines in the same currency."), 0);

        var sources = new SourceCheck(null, new Dictionary<int, PurchaseDocumentItem>(), null);
        if (kind == "PO")
        {
            if (!await db.Suppliers.AnyAsync(s => s.SupplierId == e.SupplierId)) return (Result.Fail("The supplier no longer exists."), 0);
            sources = await CheckSourcesAsync(db, e, currency);
            if (sources.Error is not null) return (Result.Fail(sources.Error), 0);
        }

        // header
        PurchaseDocument doc;
        var isNew = e.DocumentId == 0;
        if (isNew)
            doc = new PurchaseDocument { DocType = kind, CreatedById = actor.UserId, Status = "Draft", CreatedAt = DateTime.Now };
        else
        {
            var existing = await db.PurchaseDocuments.FirstOrDefaultAsync(d => d.DocumentId == e.DocumentId);
            if (existing is null || existing.DocType.Trim() != kind) return (Result.Fail("This document no longer exists."), 0);
            var blocked = await EditCheckAsync(db, existing, actor);
            if (blocked is not null) return (Result.Fail(blocked), 0);
            doc = existing;
            db.Entry(doc).Property(d => d.RowVersion).OriginalValue = e.RowVersion!;
            doc.UpdatedAt = DateTime.Now;
        }

        doc.DocDate = e.DocDate;
        doc.RequiredByDate = e.RequiredByDate;
        doc.Justification = Clean(e.Justification);
        doc.Priority = e.Priority;
        var scope = await LocationRules.ScopeAsync(db, actor.UserId);
        var (location, locationError) = LocationRules.ForSave(scope, e.LocationId, isNew, doc.LocationId);
        if (scope.RuleOn && sources.Locations is { Count: > 0 } places)
        {
            // one order serves one location: the location of its requests
            if (places.Count > 1) return (Result.Fail("All requests of one order must belong to the same location."), 0);
            if (!scope.Allows(places[0]) && (isNew || places[0] != doc.LocationId)) return (Result.Fail(LocationRules.Refused), 0);
            (location, locationError) = (places[0], null);
        }
        if (locationError is not null) return (Result.Fail(locationError), 0);
        doc.LocationId = location;
        doc.Currency = currency;
        // the donor: the one chosen, else the donor of the budget lines' project (alter_24)
        if (await DonorService.CheckChosenAsync(db, e.DonorId, doc.DonorId) is { } donorProblem) return (Result.Fail(donorProblem), 0);
        doc.DonorId = e.DonorId ?? await DonorService.OfBudgetLinesAsync(db, lineIds);
        if (kind == "PR")
        {
            doc.FulfilmentType = e.FulfilmentType;
            doc.SourceDocumentId = null;
            doc.SupplierId = null; doc.PaymentTerms = null; doc.DeliveryTerms = null; doc.DeliveryDate = null;
            doc.TaxAmount = null; doc.TotalAmount = null;
        }
        else
        {
            doc.FulfilmentType = null;
            doc.SourceDocumentId = sources.PrimaryDocumentId;
            doc.SupplierId = e.SupplierId;
            doc.PaymentTerms = Clean(e.PaymentTerms);
            doc.DeliveryTerms = Clean(e.DeliveryTerms);
            doc.DeliveryDate = e.DeliveryDate;
            doc.TaxAmount = e.TaxAmount is decimal t ? Math.Round(t, 2) : null;
        }

        if (isNew)
        {
            db.PurchaseDocuments.Add(doc);
            for (var attempt = 0; ; attempt++)
            {
                doc.DocNumber = await NextNumberAsync(db, kind, DateTime.Now.Year);
                var created = await db.TrySaveAsync();
                if (created.Ok) break;
                if (attempt == 4) return (created, 0);   // another user took the number each time
            }
        }
        else
        {
            var header = await db.TrySaveAsync();
            if (!header.Ok) return (header, 0);
        }

        // items: removed ones go, kept ones get a temporary number so the unique (document, line) key never clashes
        var current = await db.PurchaseDocumentItems.Where(i => i.DocumentId == doc.DocumentId).ToListAsync();
        var keep = e.Items.Where(i => i.ItemId > 0).Select(i => i.ItemId).ToHashSet();
        if (keep.Any(id => current.All(c => c.ItemId != id))) return (Result.Fail("An item of this document no longer exists. Reload the page."), 0);
        // BudgetLineId is part of a key in the data model, so EF cannot change it: an item moved to another line is replaced
        keep.ExceptWith(e.Items.Where(i => i.ItemId > 0 && current.First(c => c.ItemId == i.ItemId).BudgetLineId != i.BudgetLineId).Select(i => i.ItemId));
        db.PurchaseDocumentItems.RemoveRange(current.Where(c => !keep.Contains(c.ItemId)));
        var temporary = 1000;
        foreach (var c in current.Where(c => keep.Contains(c.ItemId))) c.LineNumber = temporary++;
        var step = await db.TrySaveAsync();
        if (!step.Ok) return (step, 0);

        var units = await db.Units.AsNoTracking().ToListAsync();
        var assetCategories = (await db.AssetCategories.AsNoTracking().Select(c => c.CategoryId).ToListAsync()).ToHashSet();
        decimal totalEstimated = 0m, totalAgreed = 0m;
        var lineNumber = 1;
        foreach (var it in e.Items)
        {
            var kept = keep.Contains(it.ItemId);
            var row = kept ? current.First(c => c.ItemId == it.ItemId)
                           : new PurchaseDocumentItem { DocumentId = doc.DocumentId, BudgetLineId = it.BudgetLineId!.Value };
            var source = it.SourceItemId is int sid && sources.Items.TryGetValue(sid, out var s) ? s : null;
            // the saved unit of this item, also when the item is being replaced because it moved to another budget line
            var saved = it.ItemId > 0 ? current.FirstOrDefault(c => c.ItemId == it.ItemId) : null;
            var unit = UnitRules.Resolve(units, it.UnitId, it.Unit, saved?.UnitId, saved?.Unit, source?.UnitId, source?.Unit);
            if (unit.Error is not null) return (Result.Fail($"Item {lineNumber}: {unit.Error}"), 0);
            row.LineNumber = lineNumber++;
            if (!kept) db.PurchaseDocumentItems.Add(row);
            row.SubBudgetLineId = it.SubBudgetLineId;
            row.ItemDescription = it.Description.Trim();
            row.UnitId = unit.UnitId;
            row.Unit = unit.Text;
            row.Quantity = it.Quantity;
            row.Frequency = it.Frequency;
            row.SourceItemId = kind == "PO" ? it.SourceItemId : null;
            row.EstimatedUnitPrice = Math.Round(source?.EstimatedUnitPrice ?? it.EstimatedUnitPrice, 2);
            row.AgreedUnitPrice = kind == "PO" ? Math.Round(it.AgreedUnitPrice ?? row.EstimatedUnitPrice, 2) : null;
            // fixed asset or not: the preparer decides (alter_25)
            if (it.AssetCategoryId is int assetCategoryId && !assetCategories.Contains(assetCategoryId))
                return (Result.Fail($"Item {row.LineNumber}: the asset category no longer exists."), 0);
            row.AssetCategoryId = it.AssetCategoryId;
            row.AssetOwnership = it.AssetCategoryId is null ? null
                : VoucherAssets.Owners.Contains(it.AssetOwnership) ? it.AssetOwnership : VoucherAssets.Organisation;
            totalEstimated += BudgetCommitments.Estimated(row);
            totalAgreed += BudgetCommitments.Agreed(row);
        }
        doc.TotalEstimatedAmount = totalEstimated;
        if (kind == "PO") doc.TotalAmount = totalAgreed + (doc.TaxAmount ?? 0m);
        doc.UpdatedAt = DateTime.Now;
        step = await db.TrySaveAsync();
        if (!step.Ok) return (step, 0);

        if (kind == "PO")
        {
            var saved = await SaveProcurementAsync(db, doc, e, actor);
            if (!saved.Ok) return (saved, 0);
        }

        await tx.CommitAsync();
        return (Result.Success(), doc.DocumentId);
    }

    /// <summary>
    /// Fills in each item's budget line. An item of a purchase request takes money from a line of an open sub-budget;
    /// an order item made from a request stays where the request item is. Staff of a branch office may take money only from
    /// their office's sub-budgets (and those for every office); lines already on the document stay. Returns an error message or null.
    /// </summary>
    private static async Task<string?> PlaceOnBudgetAsync(ErbDbContext db, DocEdit e, int userId)
    {
        if (e.DocType == "PR")
            foreach (var i in e.Items) i.SourceItemId = null;

        var sourceIds = e.Items.Where(i => i.SourceItemId != null).Select(i => i.SourceItemId!.Value).Distinct().ToList();
        var sources = await db.PurchaseDocumentItems.AsNoTracking().Where(i => sourceIds.Contains(i.ItemId)).ToDictionaryAsync(i => i.ItemId);
        var subIds = e.Items.Where(i => i.SourceItemId is null).Select(i => i.SubBudgetLineId!.Value).Distinct().ToList();
        var choices = await BudgetLookups.SubBudgetLinesAsync(db, subIds, null, null);
        var office = await BudgetLookups.SubBudgetOfficeAsync(db, userId);
        var already = e.DocumentId == 0 ? new HashSet<int>()
            : (await db.PurchaseDocumentItems.AsNoTracking().Where(i => i.DocumentId == e.DocumentId && i.SubBudgetLineId != null)
                .Select(i => i.SubBudgetLineId!.Value).ToListAsync()).ToHashSet();

        for (var n = 0; n < e.Items.Count; n++)
        {
            var item = e.Items[n];
            if (item.SourceItemId is int sourceId)
            {
                if (!sources.TryGetValue(sourceId, out var source)) return "An item of a purchase request no longer exists.";
                item.BudgetLineId = source.BudgetLineId;
                item.SubBudgetLineId = source.SubBudgetLineId;
                continue;
            }
            var choice = choices.FirstOrDefault(c => c.SubBudgetLineId == item.SubBudgetLineId);
            if (choice is null) return $"Item {n + 1}: the sub-budget line no longer exists.";
            if (!choice.IsOpen) return $"Item {n + 1}: sub-budget \"{choice.SubBudgetName}\" is not open. Choose a line of an open sub-budget.";
            if (!already.Contains(choice.SubBudgetLineId!.Value) && BudgetLookups.OtherOffice(choice, office, $"Item {n + 1}") is { } elsewhere)
                return elsewhere;
            item.BudgetLineId = choice.BudgetLineId;
        }
        return null;
    }

    private static async Task<string> NextNumberAsync(ErbDbContext db, string kind, int year)
    {
        var prefix = $"{kind}-{year}-";
        var numbers = await db.PurchaseDocuments.AsNoTracking()
            .Where(d => d.DocType == kind && d.DocNumber.StartsWith(prefix)).Select(d => d.DocNumber).ToListAsync();
        var max = numbers.Select(n => int.TryParse(n.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0)
            .DefaultIfEmpty(0).Max();
        return prefix + (max + 1).ToString("D4", CultureInfo.InvariantCulture);
    }

    private static async Task<Result> SaveProcurementAsync(ErbDbContext db, PurchaseDocument doc, DocEdit e, Actor actor)
    {
        var p = e.Proc;
        var pd = await db.ProcurementDetails.FirstOrDefaultAsync(x => x.DocumentId == doc.DocumentId);
        if (pd is null)
        {
            if (p.MethodId is null) return Result.Success();   // nothing entered yet; the method is checked when submitting
            pd = new ProcurementDetail { DocumentId = doc.DocumentId, DocType = "PO", MethodId = p.MethodId.Value, CreatedAt = DateTime.Now, ProcurementOfficerId = actor.UserId };
            db.ProcurementDetails.Add(pd);
        }
        else
        {
            if (p.MethodId is null) return Result.Fail("Choose the procurement method.");
            pd.UpdatedAt = DateTime.Now;
        }

        pd.MethodId = p.MethodId.Value;
        pd.MethodJustification = Clean(p.MethodJustification);
        pd.TenderReference = Clean(p.TenderReference);
        pd.IssueDate = p.IssueDate; pd.ClosingDate = p.ClosingDate;
        pd.EvaluationDate = p.EvaluationDate; pd.EvaluationSummary = Clean(p.EvaluationSummary);
        pd.AwardDate = p.AwardDate; pd.AwardJustification = Clean(p.AwardJustification);
        pd.ContractNumber = Clean(p.ContractNumber);
        pd.ContractStartDate = p.ContractStartDate; pd.ContractEndDate = p.ContractEndDate;
        pd.ContractValue = p.ContractValue; pd.Currency = doc.Currency;
        pd.WarrantyPeriod = Clean(p.WarrantyPeriod);
        pd.LatePenaltyPercent = p.LatePenaltyPercent; pd.AdvancePaymentPercent = p.AdvancePaymentPercent; pd.RetentionPercent = p.RetentionPercent;
        pd.PerformanceGuaranteeRequired = p.PerformanceGuaranteeRequired;
        pd.SpecialConditions = Clean(p.SpecialConditions);
        pd.DonorRulesApplied = Clean(p.DonorRulesApplied);
        pd.WaiverRequired = p.WaiverRequired; pd.WaiverReference = Clean(p.WaiverReference);
        pd.ConflictOfInterestDeclared = p.ConflictOfInterestDeclared;

        var bids = e.Bids.Where(b => b.SupplierId is not null).ToList();
        pd.QuotationsReceived = bids.Count == 0 ? null : (byte)Math.Min(bids.Count, 255);
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;

        var old = await db.ProcurementBids.Where(b => b.ProcurementId == pd.ProcurementId).ToListAsync();
        db.ProcurementBids.RemoveRange(old);
        saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;

        db.ProcurementBids.AddRange(bids.Select(b => new ProcurementBid
        {
            ProcurementId = pd.ProcurementId, SupplierId = b.SupplierId!.Value, BidAmount = Math.Round(b.BidAmount, 2), Currency = doc.Currency,
            Score = b.Score, IsSelected = b.IsSelected, Remarks = Clean(b.Remarks), ReceivedAt = DateTime.Now
        }));
        return await db.TrySaveAsync();
    }

    // ============================================================ Submit

    public async Task<Result> SubmitAsync(string kind, int id, Actor actor, int? nextUserId)
    {
        await using (var db = await factory.CreateDbContextAsync())
        {
            var doc = await db.PurchaseDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.DocumentId == id && d.DocType == kind);
            if (doc is null) return Result.Fail("The document no longer exists.");
            if (doc.CreatedById != actor.UserId) return Result.Fail("Only the person who prepared the document can submit it.");
            var items = await db.PurchaseDocumentItems.AsNoTracking().Where(i => i.DocumentId == id).ToListAsync();
            if (items.Count == 0) return Result.Fail("Add at least one item before submitting.");
            if (items.Any(i => i.SubBudgetLineId is null && i.SourceItemId is null))
                return Result.Fail("Choose each item's budget line from a sub-budget and save before submitting.");

            if (kind == "PO")
            {
                var problem = await CheckProcurementForSubmitAsync(db, doc);
                if (problem is not null) return Result.Fail(problem);

                // A total outside the method's limits is not blocked: it is recorded for the approvers and the trail.
                var limitNote = await ProcurementLimits.WarningAsync(db, id);
                await db.PurchaseDocuments.Where(d => d.DocumentId == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.MethodLimitNote, limitNote));
            }

            if (kind == "PR")
            {
                // A request over budget (money or units) is not blocked: it is marked so the approvers see it.
                var note = await BudgetLookups.OverBudgetNoteAsync(db, id, items);
                await db.PurchaseDocuments.Where(d => d.DocumentId == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.OverBudgetNote, note));
            }
            else
            {
                // early warning; the same check is repeated at the final approval
                var need = BudgetCommitments.SumByLine(items, BudgetCommitments.Agreed);
                var release = await BudgetCommitments.PrPortionAsync(db, id, items);
                var shortage = await BudgetCommitments.ApplyAsync(db, need, release, check: true, apply: false);
                if (shortage is not null) return Result.Fail(shortage);
            }
        }
        return await workflow.SubmitAsync(kind, id, actor.UserId, nextUserId);
    }

    private static async Task<string?> CheckProcurementForSubmitAsync(ErbDbContext db, PurchaseDocument po)
    {
        var pd = await db.ProcurementDetails.AsNoTracking().FirstOrDefaultAsync(p => p.DocumentId == po.DocumentId);
        if (pd is null) return "Choose the procurement method and enter the procurement details before submitting.";
        var method = await db.ProcurementMethods.AsNoTracking().FirstOrDefaultAsync(m => m.MethodId == pd.MethodId);
        if (method is null) return "The procurement method no longer exists.";
        var dates = new ProcEdit
        {
            IssueDate = pd.IssueDate, ClosingDate = pd.ClosingDate, EvaluationDate = pd.EvaluationDate, AwardDate = pd.AwardDate,
            ContractStartDate = pd.ContractStartDate, ContractEndDate = pd.ContractEndDate
        };
        if (ProcurementDateError(dates, po.DocDate) is { } dateError) return dateError;
        if (po.DeliveryDate is DateOnly dd && dd < po.DocDate) return "The delivery date cannot be before the order date.";
        var bids = await db.ProcurementBids.AsNoTracking().Where(b => b.ProcurementId == pd.ProcurementId).ToListAsync();

        if (bids.Count < method.MinQuotations)
            return $"The method \"{method.MethodName}\" needs at least {method.MinQuotations} quotations; {bids.Count} entered.";
        // every method needs its justification (why this method was used)
        if (string.IsNullOrWhiteSpace(pd.MethodJustification))
            return $"Write the justification of the procurement method \"{method.MethodName}\" (why this method was used).";
        if (bids.Count > 0)
        {
            var winners = bids.Where(b => b.IsSelected).ToList();
            if (winners.Count != 1) return "Mark the winning bid.";
            if (winners[0].SupplierId != po.SupplierId) return "The supplier of the winning bid must be the supplier of the purchase order.";
            if (string.IsNullOrWhiteSpace(pd.AwardJustification))
                return "Write why this supplier was chosen (the award justification).";
        }
        return null;
    }

    // ============================================================ Delete and cancel

    public async Task<Result> DeleteDraftAsync(int id, Actor actor, FileStore files)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var doc = await db.PurchaseDocuments.FirstOrDefaultAsync(d => d.DocumentId == id);
        if (doc is null) return Result.Success();
        if (!(actor.IsAdmin || doc.CreatedById == actor.UserId)) return Result.Fail("Only the person who prepared this document (or an administrator) can delete it.");
        if (doc.Status != "Draft") return Result.Fail("Only a draft can be deleted. Cancel the document instead.");
        if (await db.WorkflowInstances.AnyAsync(i => i.DocType == doc.DocType && i.DocumentId == id))
            return Result.Fail("This document has been through approval, so it cannot be deleted. Cancel it instead.");

        var details = await db.ProcurementDetails.Where(p => p.DocumentId == id).ToListAsync();
        db.ProcurementDetails.RemoveRange(details);   // its bids go with it
        var attachments = await db.Attachments.Where(a => a.DocumentId == id).ToListAsync();
        db.Attachments.RemoveRange(attachments);
        db.PurchaseDocuments.Remove(doc);             // its items are removed by the database
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        await tx.CommitAsync();
        foreach (var a in attachments) await files.DeleteAsync(a.FilePath);
        return result;
    }

    public async Task<Result> CancelAsync(int id, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var doc = await db.PurchaseDocuments.FirstOrDefaultAsync(d => d.DocumentId == id);
        if (doc is null) return Result.Fail("The document no longer exists.");
        if (!(actor.IsAdmin || doc.CreatedById == actor.UserId)) return Result.Fail("Only the person who prepared this document (or an administrator) can cancel it.");
        if (doc.Status is "Cancelled" or "Closed" or "Rejected" or "Paid") return Result.Fail($"A {doc.Status} document cannot be cancelled.");

        if (await db.GoodsReceipts.AnyAsync(g => g.DocumentId == id && g.Status == "Confirmed"))
            return Result.Fail("Goods have been received against this document. Cancel the goods receipts first.");
        if (await db.PaymentVouchers.AnyAsync(v => v.DocumentId == id && v.Status != "Rejected" && v.Status != "Cancelled"))
            return Result.Fail("There are payment vouchers for this document. Cancel or reject them first.");

        var items = await db.PurchaseDocumentItems.Where(i => i.DocumentId == id).ToListAsync();
        if (doc.DocType == "PR")
        {
            var itemIds = items.Select(i => i.ItemId).ToList();
            var usedBy = await (from pi in db.PurchaseDocumentItems
                                join pd in db.PurchaseDocuments on pi.DocumentId equals pd.DocumentId
                                where pi.SourceItemId != null && itemIds.Contains(pi.SourceItemId.Value) && pd.Status != "Cancelled"
                                select pd.DocNumber).Distinct().ToListAsync();
            if (usedBy.Count > 0) return Result.Fail($"Purchase orders were made from this request ({string.Join(", ", usedBy)}). Cancel them first.");
        }

        // give back what the document holds on the budget (and, for an issued PO, take the request's part back)
        var held = BudgetCommitments.HeldBy(doc, items);
        var restore = held.Count > 0 && doc.DocType == "PO"
            ? await BudgetCommitments.PrPortionAsync(db, id, items)
            : new Dictionary<BudgetKey, decimal>();
        var error = await BudgetCommitments.ApplyAsync(db, restore, held, check: false, apply: true);
        if (error is not null) return Result.Fail(error);

        var now = DateTime.Now;
        var running = await db.WorkflowInstances.FirstOrDefaultAsync(i => i.DocType == doc.DocType && i.DocumentId == id && i.Status == "InProgress");
        if (running is not null)
        {
            foreach (var t in await db.WorkflowTasks.Where(t => t.InstanceId == running.InstanceId && t.Status == "Pending").ToListAsync())
            { t.Status = "Skipped"; t.CompletedAt = now; }
            running.Status = "Cancelled"; running.CompletedAt = now; running.CurrentStepOrder = null;
            db.Set<WorkflowHistory>().Add(new WorkflowHistory { InstanceId = running.InstanceId, Action = "Cancelled", FromUserId = actor.UserId, ActionAt = now, Note = "Document cancelled." });
        }

        doc.Status = "Cancelled";
        doc.CurrentHolderId = null;
        doc.UpdatedAt = now;
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        await tx.CommitAsync();
        return result;
    }

    // ============================================================ Direct purchase

    /// <summary>Records what was really bought for an approved direct-purchase request. The request becomes Purchased.</summary>
    public async Task<Result> RecordDirectPurchaseAsync(int id, int supplierId, DateOnly date, string? receiptNumber,
                                                        List<DirectPurchaseLine> lines, Actor actor)
    {
        if (!actor.CanBuy) return Result.Fail("Only procurement staff can record a purchase.");
        if (date == default || date > DateOnly.FromDateTime(DateTime.Today.AddDays(1))) return Result.Fail("Enter the purchase date (not in the future).");
        if (lines.Any(l => l.Quantity < 0)) return Result.Fail("Quantities cannot be negative.");
        var bought = lines.Where(l => l.Quantity > 0).ToList();
        if (bought.Count == 0) return Result.Fail("Enter the quantity bought for at least one item.");
        if (bought.Any(l => l.UnitPrice < 0)) return Result.Fail("Prices cannot be negative.");
        foreach (var l in bought)
            if (ItemUnits.Check(l.Quantity, l.Frequency) is { } wrong) return Result.Fail($"Bought items: {wrong}");

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var doc = await db.PurchaseDocuments.FirstOrDefaultAsync(d => d.DocumentId == id);
        if (doc is null || doc.DocType != "PR" || doc.FulfilmentType != "DirectPurchase" || doc.Status != "Approved")
            return Result.Fail("Only an approved direct-purchase request can be recorded as purchased.");
        if (!await LocationRules.CanUseAsync(db, "PR", id, actor.UserId)) return Result.Fail(LocationRules.Refused);
        if (!await db.Suppliers.AnyAsync(s => s.SupplierId == supplierId)) return Result.Fail("Choose the supplier.");

        var items = await db.PurchaseDocumentItems.Where(i => i.DocumentId == id).ToListAsync();
        if (bought.Any(l => items.All(i => i.ItemId != l.ItemId))) return Result.Fail("A line is for an item that is not on this request.");
        var release = BudgetCommitments.SumByLine(items, BudgetCommitments.Estimated);

        decimal total = 0m;
        foreach (var item in items)
        {
            var line = bought.FirstOrDefault(l => l.ItemId == item.ItemId);
            if (line is null)
            {
                item.ActualQuantity = null; item.ActualFrequency = null; item.ActualUnitPrice = null; item.ActualSupplierId = null;
                item.PurchaseDate = null; item.ReceiptNumber = null;
                continue;
            }
            item.ActualQuantity = line.Quantity;
            item.ActualFrequency = line.Frequency;
            item.ActualUnitPrice = Math.Round(line.UnitPrice, 2);
            item.ActualSupplierId = supplierId;
            item.PurchaseDate = date;
            item.ReceiptNumber = Clean(receiptNumber);
            total += BudgetCommitments.Actual(item);
        }

        // the estimate is replaced by what was really spent; money already paid out cannot be refused, so no limit check
        var error = await BudgetCommitments.ApplyAsync(db, BudgetCommitments.SumByLine(items, BudgetCommitments.Actual), release, check: false, apply: true);
        if (error is not null) return Result.Fail(error);

        doc.TotalActualAmount = total;
        doc.Status = "Purchased";
        doc.UpdatedAt = DateTime.Now;
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        await tx.CommitAsync();
        return result;
    }
}
