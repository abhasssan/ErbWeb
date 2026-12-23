using ErbWeb.Data;
using ErbWeb.Services;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Tools;

/// <summary>
/// Sample data for trying the system: takes approved purchase requests through to posted journal entries,
/// using the same services as the screens, so budgets, commitments and statuses move exactly as in real use.
///
///   dotnet run -- --sample-payments [directCount] [poCount]      (defaults: 100 and 30)
///
/// Direct-purchase PRs: record the purchase -> receive the goods -> payment voucher -> approve -> pay -> journal entry -> post.
/// PO-type PRs:         purchase order (3 quotations) -> approve (issued) -> receive the goods -> voucher -> approve -> pay -> journal entry -> post.
/// Only requests that are still Approved (and, for POs, not yet ordered) are used, so running it again picks new ones.
/// Do not run it on a live database.
/// </summary>
public static class SamplePaymentsRunner
{
    private sealed record People(int Procurement, int Budget, int ProjectManager, int AdminManager, int Payer, int Poster);

    public static async Task RunAsync(IServiceProvider services, string[] args, ILogger log)
    {
        var directCount = args.Length > 1 && int.TryParse(args[1], out var d) ? d : 100;
        var poCount = args.Length > 2 && int.TryParse(args[2], out var p) ? p : 30;

        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var factory = sp.GetRequiredService<IDbContextFactory<ErbDbContext>>();
        var ctx = new Ctx(
            factory,
            sp.GetRequiredService<PurchasingService>(),
            sp.GetRequiredService<WorkflowService>(),
            sp.GetRequiredService<ReceiptService>(),
            sp.GetRequiredService<PaymentVoucherService>(),
            sp.GetRequiredService<AccountingService>(),
            await FindPeopleAsync(factory),
            new Random(2026),
            log);

        var (directOk, directFail) = await RunDirectPurchasesAsync(ctx, directCount);
        var (poOk, poFail) = await RunPurchaseOrdersAsync(ctx, poCount);

        log.LogWarning("Sample payments finished. Direct purchases: {DirectOk} done, {DirectFail} failed. Purchase orders: {PoOk} done, {PoFail} failed.",
            directOk, directFail, poOk, poFail);
    }

    private sealed record Ctx(IDbContextFactory<ErbDbContext> Factory, PurchasingService Purchasing, WorkflowService Workflow,
                              ReceiptService Receipts, PaymentVoucherService Vouchers, AccountingService Accounting,
                              People People, Random Rand, ILogger Log);

    // ------------------------------------------------------------------ who does what

    private static async Task<People> FindPeopleAsync(IDbContextFactory<ErbDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();
        var users = await (from u in db.Users.AsNoTracking()
                           join r in db.Roles.AsNoTracking() on u.RoleId equals r.RoleId
                           where u.IsActive && u.SignatureImage != null
                           orderby u.UserId
                           select new { u.UserId, r.RoleName }).ToListAsync();
        List<int> InRole(string role) => users.Where(u => u.RoleName == role).Select(u => u.UserId).ToList();
        int One(string role) => InRole(role).FirstOrDefault() is var id and > 0 ? id : throw new InvalidOperationException($"No active {role} with a signature.");

        var finance = InRole("Finance Officer");
        if (finance.Count < 2) throw new InvalidOperationException("Two active Finance Officers are needed: one pays and makes the journal entry, the other posts it.");
        return new People(One("Procurement Officer"), One("Budget Approver"), One("Project Manager"), One("Admin Manager"), finance[0], finance[1]);
    }

    private static Actor Buyer(Ctx c) => new(c.People.Procurement, false, true, false);
    private static Actor Payer(Ctx c) => new(c.People.Payer, false, false, true);

    // ------------------------------------------------------------------ dates

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private static DateOnly After(Ctx c, DateOnly from, int minDays, int maxDays)
    {
        var date = from.AddDays(c.Rand.Next(minDays, maxDays + 1));
        while (date.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday) date = date.AddDays(1);
        return date > Today ? Today : date;
    }

    private static async Task<DateOnly> ApprovedOnAsync(Ctx c, string kind, int id)
    {
        await using var db = await c.Factory.CreateDbContextAsync();
        var at = await db.WorkflowInstances.AsNoTracking()
            .Where(i => i.DocType == kind && i.DocumentId == id && i.Status == "Completed")
            .OrderByDescending(i => i.InstanceId).Select(i => i.CompletedAt).FirstOrDefaultAsync();
        return at is DateTime t ? DateOnly.FromDateTime(t) : Today;
    }

    // ------------------------------------------------------------------ choosing the requests

    /// <summary>Spreads the pick over the whole year: every k-th request in date order.</summary>
    private static List<int> Spread(List<int> idsInDateOrder, int count)
    {
        if (idsInDateOrder.Count <= count) return idsInDateOrder;
        var step = (double)idsInDateOrder.Count / count;
        return Enumerable.Range(0, count).Select(i => idsInDateOrder[(int)(i * step)]).ToList();
    }

    private static async Task<List<int>> ApprovedPrsAsync(Ctx c, string fulfilment)
    {
        await using var db = await c.Factory.CreateDbContextAsync();
        var ids = await db.PurchaseDocuments.AsNoTracking()
            .Where(d => d.DocType == "PR" && d.Status == "Approved" && d.FulfilmentType == fulfilment)
            .OrderBy(d => d.DocDate).ThenBy(d => d.DocumentId).Select(d => d.DocumentId).ToListAsync();
        if (fulfilment != "PO") return ids;
        // leave out requests that already have a (not cancelled) purchase order
        var ordered = await (from pi in db.PurchaseDocumentItems
                             join pd in db.PurchaseDocuments on pi.DocumentId equals pd.DocumentId
                             join si in db.PurchaseDocumentItems on pi.SourceItemId equals si.ItemId
                             where pd.Status != "Cancelled"
                             select si.DocumentId).Distinct().ToListAsync();
        return ids.Except(ordered).ToList();
    }

    private static async Task<List<int>> ApprovedSupplierIdsAsync(Ctx c)
    {
        await using var db = await c.Factory.CreateDbContextAsync();
        return await db.Suppliers.AsNoTracking().Where(s => s.IsApproved).OrderBy(s => s.SupplierId).Select(s => s.SupplierId).ToListAsync();
    }

    /// <summary>The final approver: the admin manager for ADM projects, the project manager otherwise.</summary>
    private static async Task<int> FinalApproverForAsync(Ctx c, int documentId)
    {
        await using var db = await c.Factory.CreateDbContextAsync();
        var code = await (from i in db.PurchaseDocumentItems.AsNoTracking()
                          join b in db.BudgetLines.AsNoTracking() on i.BudgetLineId equals b.BudgetLineId
                          join pj in db.Projects.AsNoTracking() on b.ProjectId equals pj.ProjectId
                          where i.DocumentId == documentId
                          select pj.ProjectCode).FirstOrDefaultAsync() ?? "";
        return code.StartsWith("ADM", StringComparison.OrdinalIgnoreCase) ? c.People.AdminManager : c.People.ProjectManager;
    }

    // ------------------------------------------------------------------ approval route

    /// <summary>Approves every pending step of a running route, each by the person it is assigned to.</summary>
    private static async Task ApproveRouteAsync(Ctx c, string kind, int id, int finalApprover)
    {
        for (var guard = 0; guard < 10; guard++)
        {
            int taskId, assignee;
            await using (var db = await c.Factory.CreateDbContextAsync())
            {
                var pending = await (from t in db.WorkflowTasks.AsNoTracking()
                                     join i in db.WorkflowInstances.AsNoTracking() on t.InstanceId equals i.InstanceId
                                     where i.DocType == kind && i.DocumentId == id && i.Status == "InProgress" && t.Status == "Pending"
                                     select new { t.TaskId, t.AssignedToId }).FirstOrDefaultAsync();
                if (pending is null) return;   // route complete
                (taskId, assignee) = (pending.TaskId, pending.AssignedToId);
            }

            await c.Workflow.OpenTaskAsync(taskId, assignee);
            var context = await c.Workflow.GetTaskContextAsync(taskId, assignee) ?? throw new InvalidOperationException($"Task {taskId} not found.");
            int? next = null;
            if (!context.IsFinal)
            {
                var candidates = context.NextCandidates.Select(x => x.UserId).ToList();
                next = candidates.Contains(finalApprover) ? finalApprover
                     : candidates.Contains(c.People.Budget) ? c.People.Budget
                     : candidates.FirstOrDefault() is var first and > 0 ? first
                     : throw new InvalidOperationException($"Nobody can receive the step after \"{context.StepName}\".");
            }
            var acted = await c.Workflow.ActAsync(taskId, "approve", null, next, assignee);
            if (!acted.Ok) throw new InvalidOperationException($"Approval of {kind} {id} failed: {acted.Message}");
        }
        throw new InvalidOperationException($"The route of {kind} {id} did not finish.");
    }

    private static void Check(Result r, string what)
    {
        if (!r.Ok) throw new InvalidOperationException($"{what}: {r.Error}");
    }

    // ------------------------------------------------------------------ receive, pay, post

    private static async Task ReceiveAllAsync(Ctx c, int documentId, DateOnly date, int? locationId)
    {
        var rows = await c.Receipts.GetItemRowsAsync(documentId, c.People.Procurement);
        var lines = rows.Where(r => r.Outstanding > 0).Select(r => new GrLineEdit { ItemId = r.ItemId, Accepted = r.Outstanding }).ToList();
        if (lines.Count == 0) return;
        var (saved, grId) = await c.Receipts.SaveDraftAsync(new GrEdit
        {
            DocumentId = documentId, ReceiptDate = date, LocationId = locationId,
            DeliveryNoteNumber = $"DN-{c.Rand.Next(10000, 99999)}", Lines = lines
        }, c.People.Procurement, isManager: false);
        Check(saved, "Goods receipt");
        Check(await c.Receipts.ConfirmAsync(grId, c.People.Procurement), "Confirming the goods receipt");
    }

    private static async Task<string> PayAndPostAsync(Ctx c, int documentId, string currency, DateOnly invoiceDate, int finalApprover)
    {
        var edit = await c.Vouchers.NewEditAsync(documentId, c.People.Payer) ?? throw new InvalidOperationException("Nothing left to pay on the order.");
        var methods = currency == "USD"
            ? new[] { "BankTransfer", "BankTransfer", "BankTransfer", "Cheque", "Cash", "MobileMoney" }
            : new[] { "BankTransfer", "BankTransfer", "Cheque", "Cash" };
        var method = methods[c.Rand.Next(methods.Length)];
        var pvDate = After(c, invoiceDate, 0, 3);
        var payDate = After(c, pvDate, 1, 6);

        edit.InvoiceNumber = $"INV-{c.Rand.Next(100000, 999999)}";
        edit.InvoiceDate = invoiceDate;
        edit.PVDate = pvDate;
        edit.PaymentMethod = method;
        edit.Description = $"Payment for {edit.DocNumber}";
        var (saved, pvId) = await c.Vouchers.SaveAsync(edit, Buyer(c));
        Check(saved, "Saving the payment voucher");

        Check(await c.Vouchers.SubmitAsync(pvId, Buyer(c), c.People.Budget), "Submitting the payment voucher");
        await ApproveRouteAsync(c, "PV", pvId, finalApprover);

        var reference = method switch
        {
            "BankTransfer" => $"TRF-{c.Rand.Next(100000, 999999)}",
            "Cheque" => $"CHQ-{c.Rand.Next(100000, 999999)}",
            "MobileMoney" => $"MM-{c.Rand.Next(100000, 999999)}",
            _ => null
        };
        Check(await c.Vouchers.MarkPaidAsync(pvId, method, payDate, reference, null, null, Payer(c)), "Recording the payment");

        var (created, jeId) = await c.Accounting.CreateFromVoucherAsync(pvId, c.People.Payer);
        Check(created, "Creating the journal entry");
        Check(await c.Accounting.PostAsync(jeId, c.People.Poster), "Posting the journal entry");

        await using var db = await c.Factory.CreateDbContextAsync();
        return await db.PaymentVouchers.AsNoTracking().Where(v => v.PVId == pvId).Select(v => v.PVNumber).FirstAsync();
    }

    // ------------------------------------------------------------------ direct purchases

    private static async Task<(int Ok, int Failed)> RunDirectPurchasesAsync(Ctx c, int count)
    {
        var picked = Spread(await ApprovedPrsAsync(c, "DirectPurchase"), count);
        var suppliers = await ApprovedSupplierIdsAsync(c);
        int ok = 0, failed = 0;
        c.Log.LogWarning("Direct purchases: {Count} approved requests chosen.", picked.Count);

        foreach (var prId in picked)
        {
            string number = prId.ToString();
            try
            {
                var detail = await c.Purchasing.GetDetailAsync(prId, "PR", Buyer(c)) ?? throw new InvalidOperationException("Request not found.");
                number = detail.Doc.DocNumber;
                var finalApprover = await FinalApproverForAsync(c, prId);
                var bought = After(c, await ApprovedOnAsync(c, "PR", prId), 1, 5);
                var supplier = suppliers[c.Rand.Next(suppliers.Count)];

                // the real price is usually a little under the estimate
                var lines = detail.Items.Select(i => new DirectPurchaseLine
                {
                    ItemId = i.ItemId, Quantity = i.Quantity, Frequency = i.Frequency,
                    UnitPrice = Math.Max(0.01m, Math.Round(i.EstimatedUnitPrice * (decimal)(0.92 + c.Rand.NextDouble() * 0.08), 2))
                }).ToList();
                Check(await c.Purchasing.RecordDirectPurchaseAsync(prId, supplier, bought, $"RCPT-{c.Rand.Next(10000, 99999)}", lines, Buyer(c)),
                      "Recording the purchase");

                await ReceiveAllAsync(c, prId, bought, detail.Doc.LocationId);
                var pv = await PayAndPostAsync(c, prId, detail.Doc.Currency.Trim(), bought, finalApprover);
                ok++;
                c.Log.LogWarning("  {Pr}: purchased, received, paid with {Pv} and posted.", number, pv);
            }
            catch (Exception ex)
            {
                failed++;
                c.Log.LogError("  {Pr}: {Error}", number, ex.Message);
            }
        }
        return (ok, failed);
    }

    // ------------------------------------------------------------------ purchase orders

    private static async Task<(int Ok, int Failed)> RunPurchaseOrdersAsync(Ctx c, int count)
    {
        var picked = Spread(await ApprovedPrsAsync(c, "PO"), count);
        var suppliers = await ApprovedSupplierIdsAsync(c);
        if (suppliers.Count < 3) throw new InvalidOperationException("At least three approved suppliers are needed for three quotations.");
        int methodId;
        await using (var db = await c.Factory.CreateDbContextAsync())
        {
            methodId = await db.ProcurementMethods.AsNoTracking().Where(m => m.IsActive && m.MethodName == "Three Quotations")
                .Select(m => m.MethodId).FirstOrDefaultAsync();
            if (methodId == 0) throw new InvalidOperationException("The procurement method \"Three Quotations\" was not found.");
        }
        int ok = 0, failed = 0;
        c.Log.LogWarning("Purchase orders: {Count} approved requests chosen.", picked.Count);

        foreach (var prId in picked)
        {
            string number = prId.ToString();
            try
            {
                var edit = await c.Purchasing.NewPoFromPrAsync(prId, c.People.Procurement) ?? throw new InvalidOperationException("Nothing left to order on the request.");
                await using (var db = await c.Factory.CreateDbContextAsync())
                    number = await db.PurchaseDocuments.AsNoTracking().Where(x => x.DocumentId == prId).Select(x => x.DocNumber).FirstAsync();
                var finalApprover = await FinalApproverForAsync(c, prId);

                var poDate = After(c, await ApprovedOnAsync(c, "PR", prId), 2, 6);
                var bidders = suppliers.OrderBy(_ => c.Rand.Next()).Take(3).ToList();
                var winner = bidders[0];

                // the agreed price is the winning quotation, a little under the estimate
                foreach (var it in edit.Items)
                    it.AgreedUnitPrice = Math.Max(0.01m, Math.Round(it.EstimatedUnitPrice * (decimal)(0.94 + c.Rand.NextDouble() * 0.06), 2));
                var total = edit.Items.Sum(i => Money.Line(ItemUnits.Total(i.Quantity, i.Frequency), i.AgreedUnitPrice ?? i.EstimatedUnitPrice));

                edit.DocDate = poDate;
                if (edit.RequiredByDate is DateOnly r && r < poDate) edit.RequiredByDate = poDate.AddDays(14);
                edit.SupplierId = winner;
                edit.DeliveryDate = After(c, poDate, 3, 10);
                edit.PaymentTerms = "Payment within 30 days of delivery and invoice";
                edit.DeliveryTerms = "Delivered to the requesting office";
                edit.Proc = new ProcEdit
                {
                    MethodId = methodId, MethodJustification = "Three written quotations, as the procurement policy requires.",
                    TenderReference = $"RFQ-{poDate:yyyy}-{c.Rand.Next(1000, 9999)}",
                    IssueDate = poDate.AddDays(-5), ClosingDate = poDate.AddDays(-2), EvaluationDate = poDate.AddDays(-1),
                    EvaluationSummary = "Three quotations compared; the lowest compliant quotation was selected.",
                    AwardDate = poDate, AwardJustification = "Lowest price, meets the specifications and delivery time.",
                    ConflictOfInterestDeclared = true
                };
                edit.Bids = bidders.Select((s, n) => new BidEdit
                {
                    SupplierId = s, IsSelected = n == 0,
                    BidAmount = n == 0 ? total : Math.Round(total * (decimal)(1.03 + c.Rand.NextDouble() * 0.15), 2),
                    Remarks = n == 0 ? "Lowest compliant quotation" : null
                }).ToList();

                var (saved, poId) = await c.Purchasing.SaveAsync(edit, Buyer(c));
                Check(saved, "Saving the purchase order");
                Check(await c.Purchasing.SubmitAsync("PO", poId, Buyer(c), c.People.Budget), "Submitting the purchase order");
                await ApproveRouteAsync(c, "PO", poId, finalApprover);

                var delivered = After(c, poDate, 3, 10);
                await ReceiveAllAsync(c, poId, delivered, edit.LocationId);
                var pv = await PayAndPostAsync(c, poId, edit.Currency, delivered, finalApprover);

                string poNumber;
                await using (var db = await c.Factory.CreateDbContextAsync())
                    poNumber = await db.PurchaseDocuments.AsNoTracking().Where(x => x.DocumentId == poId).Select(x => x.DocNumber + " (" + x.Status + ")").FirstAsync();
                ok++;
                c.Log.LogWarning("  {Pr} -> {Po}: approved, received, paid with {Pv} and posted.", number, poNumber, pv);
            }
            catch (Exception ex)
            {
                failed++;
                c.Log.LogError("  {Pr}: {Error}", number, ex.Message);
            }
        }
        return (ok, failed);
    }
}
