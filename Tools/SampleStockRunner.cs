using ErbWeb.Data;
using ErbWeb.Data.Entities;
using ErbWeb.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Tools;

/// <summary>
/// Sample stock data, made with the same services as the screens so balances, approvals and batch picking are real:
///
///   dotnet run -- --sample-stock
///
/// Creates a store keeper (Samir Store Keeper, samir.store@demo.org, password Demo@12345), drug and non-medical items,
/// receipts into three stores over the last three months, a few adjustments, and stock issue requests in every state:
/// handed out, approved (waiting for the store keeper), waiting for the Project Manager, returned, rejected and draft.
/// Dates are then moved back so the history looks like three months of use.
/// Runs only when there are no stock items yet. Do not run it on a live database.
/// </summary>
public static class SampleStockRunner
{
    private const string DemoPassword = "Demo@12345";

    // code, name, category, unit, reorder level
    private static readonly (string Code, string Name, string Cat, string Unit, decimal Reorder)[] Items =
    [
        ("DRG-PCM500", "Paracetamol 500 mg tablets",                 "Drug", "tablet",  1000),
        ("DRG-AMX250", "Amoxicillin 250 mg capsules",                "Drug", "capsule", 500),
        ("DRG-ORS",    "Oral rehydration salts (ORS) sachet",        "Drug", "sachet",  1000),
        ("DRG-ZNC20",  "Zinc sulfate 20 mg dispersible tablets",     "Drug", "tablet",  300),
        ("DRG-COART",  "Artemether/Lumefantrine 20/120 mg tablets",  "Drug", "tablet",  300),
        ("DRG-ALB400", "Albendazole 400 mg chewable tablets",        "Drug", "tablet",  200),
        ("DRG-FEFOL",  "Ferrous sulfate + folic acid tablets",       "Drug", "tablet",  500),
        ("DRG-VITA",   "Vitamin A 200,000 IU capsules",              "Drug", "capsule", 200),
        ("DRG-CTX480", "Cotrimoxazole 480 mg tablets",               "Drug", "tablet",  300),
        ("DRG-IBU400", "Ibuprofen 400 mg tablets",                   "Drug", "tablet",  200),
        ("DRG-OMP20",  "Omeprazole 20 mg capsules",                  "Drug", "capsule", 100),
        ("DRG-SAL100", "Salbutamol 100 mcg inhaler",                 "Drug", "inhaler", 80),
        ("DRG-NS500",  "Sodium chloride 0.9% infusion 500 ml",       "Drug", "bottle",  50),
        ("DRG-RL500",  "Ringer's lactate infusion 500 ml",           "Drug", "bottle",  50),
        ("DRG-DCF50",  "Diclofenac 50 mg tablets",                   "Drug", "tablet",  100),
        ("DRG-MTZ250", "Metronidazole 250 mg tablets",               "Drug", "tablet",  200),
        ("DRG-CIP500", "Ciprofloxacin 500 mg tablets",               "Drug", "tablet",  100),
        ("NMI-GLOVE",  "Examination gloves, nitrile, box of 100",    "NonMedical", "box",   30),
        ("NMI-MASK",   "Surgical face masks, box of 50",             "NonMedical", "box",   20),
        ("NMI-SYR5",   "Disposable syringe 5 ml",                    "NonMedical", "piece", 200),
        ("NMI-GAUZE",  "Gauze swabs 10x10 cm, pack of 100",          "NonMedical", "pack",  40),
        ("NMI-COTTON", "Cotton wool roll 500 g",                     "NonMedical", "roll",  10),
        ("NMI-SANIT",  "Hand sanitizer 500 ml",                      "NonMedical", "bottle", 30),
        ("NMI-AQTAB",  "Water purification tablets (strip of 10)",   "NonMedical", "strip", 2000),
        ("NMI-SOAP",   "Laundry/bath soap bar 200 g",                "NonMedical", "bar",   500),
        ("NMI-JCAN",   "Collapsible jerrycan 20 L",                  "NonMedical", "piece", 200),
        ("NMI-BUCKET", "Bucket with lid and tap 14 L",               "NonMedical", "piece", 50),
        ("NMI-LLIN",   "Long-lasting insecticidal net (LLIN)",       "NonMedical", "piece", 400),
        ("NMI-TARP",   "Plastic tarpaulin 4x6 m",                    "NonMedical", "piece", 30),
        ("NMI-A4",     "Printer paper A4, ream of 500",              "NonMedical", "ream",  40),
        ("NMI-TONER",  "Laser printer toner cartridge",              "NonMedical", "piece", 10),
        ("NMI-NOTE",   "Exercise notebook 96 pages",                 "NonMedical", "piece", 500),
        ("NMI-PEN",    "Ballpoint pen, blue",                        "NonMedical", "piece", 500),
    ];

    private sealed record Ctx(IDbContextFactory<ErbDbContext> Factory, StockService Stock, WorkflowService Workflow,
                              Dictionary<string, int> Item, StockActor Keeper, int Pm, ILogger Log);

    public static async Task RunAsync(IServiceProvider services, ILogger log)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var factory = sp.GetRequiredService<IDbContextFactory<ErbDbContext>>();
        var stock = sp.GetRequiredService<StockService>();
        var workflow = sp.GetRequiredService<WorkflowService>();

        await using var db = await factory.CreateDbContextAsync();
        if (await db.StockItems.AnyAsync())
        {
            log.LogWarning("Stock items already exist, so no sample stock data was added.");
            return;
        }

        // ---------------------------------------------------------------- people
        var keeperId = await EnsureStoreKeeperAsync(db, log);
        var pm = await UserInRoleAsync(db, "Project Manager");
        var staff = await (from u in db.Users join r in db.Roles on u.RoleId equals r.RoleId
                           where r.RoleName == "Staff" && u.IsActive && u.SignatureImage != null
                           orderby u.UserId select u.UserId).ToListAsync();
        if (pm is null || staff.Count == 0)
        {
            log.LogError("Sample stock needs an active Project Manager and at least one Staff user with signature images.");
            return;
        }
        var mona = staff[0];
        var ahmed = staff.Count > 1 ? staff[1] : staff[0];
        var keeper = new StockActor(keeperId, false, true, false);

        // ---------------------------------------------------------------- stores and projects
        var locations = await db.Locations.AsNoTracking().OrderBy(l => l.LocationId).ToListAsync();
        if (locations.Count == 0) { log.LogError("Sample stock needs at least one location."); return; }
        int Store(string name, int fallback) =>
            locations.FirstOrDefault(l => l.LocationName.Contains(name, StringComparison.OrdinalIgnoreCase))?.LocationId
            ?? locations[Math.Min(fallback, locations.Count - 1)].LocationId;
        var kassala = Store("Kassala", 0);
        var obeid = Store("Obeid", 1);
        var khartoum = Store("Khartoum", 2);
        var projects = await db.Projects.AsNoTracking().ToListAsync();
        int? Project(string code) => projects.FirstOrDefault(p => p.ProjectCode.StartsWith(code, StringComparison.OrdinalIgnoreCase))?.ProjectId;
        var wash = Project("WASH");
        var edu = Project("EDU");
        var adm = Project("ADM");

        // ---------------------------------------------------------------- items
        foreach (var i in Items)
        {
            var saved = await stock.SaveItemAsync(new StockItem
            {
                ItemCode = i.Code, ItemName = i.Name, Category = i.Cat, Unit = i.Unit, ReorderLevel = i.Reorder, IsActive = true
            }, keeper);
            if (!saved.Ok) { log.LogError("Item {Code}: {Error}", i.Code, saved.Error); return; }
        }
        var itemIds = (await stock.GetItemsAsync()).ToDictionary(i => i.ItemCode, i => i.StockItemId);
        var ctx = new Ctx(factory, stock, workflow, itemIds, keeper, pm.Value, log);
        var today = DateOnly.FromDateTime(DateTime.Today);
        DateOnly Ago(int days) => today.AddDays(-days);
        DateOnly In(int days) => today.AddDays(days);

        // ---------------------------------------------------------------- receipts
        await ReceiveAsync(ctx, kassala, Ago(85), "PO-2026-0012 / delivery note DN-4471", "First delivery for the Kassala clinic and WASH programme",
        [
            ("DRG-PCM500", "PCM2407A", In(540), 5000), ("DRG-AMX250", "AMX2405", In(300), 2000), ("DRG-ORS", "ORS2406", In(620), 3000),
            ("DRG-ZNC20", "ZNC2403", In(45), 1500), ("DRG-COART", "CT2402", Ago(10), 600),
            ("NMI-GLOVE", null, null, 120), ("NMI-MASK", null, null, 80), ("NMI-SYR5", null, null, 1000), ("NMI-AQTAB", "AQ24-118", In(900), 10000),
            ("NMI-SOAP", null, null, 2000), ("NMI-JCAN", null, null, 300), ("NMI-LLIN", null, null, 500)
        ]);
        await ReceiveAsync(ctx, obeid, Ago(70), "Donation - UNICEF consignment CN-2026-221", "School health and nutrition supplies",
        [
            ("DRG-PCM500", "PCM2409B", In(700), 3000), ("DRG-ALB400", "ALB2404", In(400), 1000), ("DRG-FEFOL", "FF2405", In(25), 2000),
            ("DRG-VITA", "VA2401", In(200), 800), ("DRG-CTX480", "CTX2406", In(350), 1500),
            ("NMI-GLOVE", null, null, 60), ("NMI-GAUZE", null, null, 200), ("NMI-COTTON", null, null, 40), ("NMI-SANIT", "HS-0925", In(500), 100),
            ("NMI-NOTE", null, null, 2000), ("NMI-PEN", null, null, 3000)
        ]);
        await ReceiveAsync(ctx, khartoum, Ago(60), "PO-2026-0031 / GRN-2026-0088", "Head office store: office supplies and first-line drugs",
        [
            ("NMI-A4", null, null, 200), ("NMI-TONER", null, null, 12), ("NMI-PEN", null, null, 500), ("NMI-NOTE", null, null, 300),
            ("NMI-SANIT", "HS-0925", In(500), 50), ("NMI-MASK", null, null, 30),
            ("DRG-IBU400", "IBU2408", In(480), 1000), ("DRG-OMP20", "OMP2407", In(390), 500), ("DRG-SAL100", "SAL2406", In(250), 60),
            ("DRG-NS500", "NS2409", In(600), 200), ("DRG-RL500", "RL2409", In(600), 150), ("DRG-DCF50", "DCF2405", In(210), 400),
            ("DRG-MTZ250", "MTZ2404", In(5), 600), ("DRG-CIP500", "CIP2406", In(330), 500)
        ]);
        await ReceiveAsync(ctx, kassala, Ago(40), "PO-2026-0047 / delivery note DN-4590", "Top-up before the rainy-season peak",
        [
            ("DRG-AMX250", "AMX2409", In(500), 1500), ("DRG-ORS", "ORS2410", In(700), 2000),
            ("NMI-TARP", null, null, 100), ("NMI-BUCKET", null, null, 200)
        ]);

        // ---------------------------------------------------------------- adjustments
        await AdjustAsync(ctx, kassala, "NMI-GLOVE", null, -4, Ago(30), "Damaged by water leak in the store roof");
        await AdjustAsync(ctx, obeid, "DRG-PCM500", "PCM2409B", -50, Ago(20), "Count correction after the monthly stock count");
        await AdjustAsync(ctx, khartoum, "NMI-A4", null, 5, Ago(15), "Surplus found at the stock count");
        await AdjustAsync(ctx, kassala, "DRG-COART", "CT2402", -200, Ago(5), "Expired - removed from the shelf and destroyed (witnessed)");

        // ---------------------------------------------------------------- issue requests
        await IssueFlowAsync(ctx, mona, kassala, wash, "Mobile clinic - Wad Sharifai camp", "Urgent", 35,
            [("DRG-PCM500", 600), ("DRG-AMX250", 300), ("DRG-ORS", 500), ("DRG-ZNC20", 300), ("NMI-GLOVE", 10), ("NMI-SYR5", 100)], "issue");
        await IssueFlowAsync(ctx, mona, kassala, wash, "Hygiene kit distribution - Girba village (150 households)", "Normal", 28,
            [("NMI-SOAP", 800), ("NMI-AQTAB", 4000), ("NMI-JCAN", 150), ("NMI-LLIN", 200)], "issue", give: new() { ["NMI-JCAN"] = 120 });
        await IssueFlowAsync(ctx, ahmed, obeid, edu, "School health day - 6 primary schools", "Normal", 21,
            [("DRG-ALB400", 400), ("DRG-VITA", 300), ("DRG-FEFOL", 500), ("NMI-NOTE", 1200), ("NMI-PEN", 1500)], "issue");
        await IssueFlowAsync(ctx, ahmed, khartoum, adm, "Office supplies for Q4", "Normal", 14,
            [("NMI-A4", 60), ("NMI-TONER", 4), ("NMI-PEN", 200), ("NMI-NOTE", 50)], "issue");
        await IssueFlowAsync(ctx, mona, kassala, wash, "Cholera preparedness - ORS and water treatment for 3 villages", "Urgent", 7,
            [("DRG-ORS", 1500), ("DRG-ZNC20", 400), ("NMI-AQTAB", 3000), ("NMI-GLOVE", 20)], "issue");
        await IssueFlowAsync(ctx, ahmed, obeid, edu, "First aid kits for 6 schools", "Normal", 3,
            [("NMI-GAUZE", 60), ("NMI-COTTON", 15), ("NMI-SANIT", 40), ("DRG-PCM500", 500), ("NMI-GLOVE", 10)], "approve");
        await IssueFlowAsync(ctx, mona, kassala, wash, "Clinic restock - week 48", "Normal", 1,
            [("DRG-PCM500", 800), ("DRG-AMX250", 400), ("DRG-COART", 100)], "submit");
        await IssueFlowAsync(ctx, ahmed, khartoum, adm, "Masks and sanitizer for the office", "Normal", 2,
            [("NMI-MASK", 20), ("NMI-SANIT", 30)], "return", note: "Please reduce the masks to 10 boxes and add the number of staff in the purpose.");
        await IssueFlowAsync(ctx, mona, kassala, wash, "Extra tarpaulins for staff houses", "Normal", 4,
            [("NMI-TARP", 40)], "reject", note: "Tarpaulins in this store are for beneficiary distribution only. Use the admin budget for staff housing.");
        await IssueFlowAsync(ctx, ahmed, obeid, edu, "Notebooks for the new term", "Normal", 0,
            [("NMI-NOTE", 500)], "draft");

        // receipts and adjustments: entered on the day they happened
        await using (var fix = await factory.CreateDbContextAsync())
            await fix.Database.ExecuteSqlRawAsync(
                "UPDATE dbo.StockMovements SET CreatedAt = DATEADD(HOUR, 10, CAST(MovementDate AS DATETIME2)) WHERE IssueId IS NULL");

        log.LogWarning("Sample stock finished: {Items} items, 4 receipts, 4 adjustments, 10 issue requests. Store keeper: samir.store@demo.org / {Password}",
            Items.Length, DemoPassword);
    }

    // ------------------------------------------------------------------ people

    private static async Task<int?> UserInRoleAsync(ErbDbContext db, string role) =>
        await (from u in db.Users join r in db.Roles on u.RoleId equals r.RoleId
               where r.RoleName == role && u.IsActive && u.SignatureImage != null
               orderby u.UserId select (int?)u.UserId).FirstOrDefaultAsync();

    private static async Task<int> EnsureStoreKeeperAsync(ErbDbContext db, ILogger log)
    {
        var existing = await (from u in db.Users join r in db.Roles on u.RoleId equals r.RoleId
                              where r.RoleName == "Store Keeper" && u.IsActive orderby u.UserId select (int?)u.UserId).FirstOrDefaultAsync();
        if (existing is int id) return id;

        var role = await db.Roles.FirstOrDefaultAsync(r => r.RoleName == "Store Keeper");
        if (role is null) { role = new Role { RoleName = "Store Keeper" }; db.Roles.Add(role); await db.SaveChangesAsync(); }
        var user = new User { FullName = "Samir Store Keeper", Email = "samir.store@demo.org", RoleId = role.RoleId, IsActive = true };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, DemoPassword);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        log.LogInformation("Store keeper {Email} created.", user.Email);
        return user.UserId;
    }

    // ------------------------------------------------------------------ stock moves

    private static async Task ReceiveAsync(Ctx c, int store, DateOnly date, string reference, string notes,
                                           (string Code, string? Batch, DateOnly? Expiry, decimal Qty)[] lines)
    {
        var result = await c.Stock.ReceiveAsync(new StockReceiptEdit
        {
            LocationId = store, MovementDate = date, Reference = reference, Notes = notes,
            Lines = lines.Select(l => new StockReceiptLineEdit { StockItemId = c.Item[l.Code], BatchNumber = l.Batch, ExpiryDate = l.Expiry, Quantity = l.Qty }).ToList()
        }, c.Keeper);
        if (!result.Ok) throw new InvalidOperationException($"Receipt {reference}: {result.Error}");
    }

    private static async Task AdjustAsync(Ctx c, int store, string code, string? batch, decimal qty, DateOnly date, string reason)
    {
        var result = await c.Stock.AdjustAsync(new StockAdjustEdit
        {
            StockItemId = c.Item[code], LocationId = store, BatchNumber = batch, Quantity = qty, MovementDate = date, Reason = reason
        }, c.Keeper);
        if (!result.Ok) throw new InvalidOperationException($"Adjustment {code}: {result.Error}");
    }

    /// <summary>
    /// One request taken as far as <paramref name="until"/>: draft, submit, return, reject, approve or issue (handed out the next day).
    /// Then its dates are moved back by <paramref name="daysAgo"/>.
    /// </summary>
    private static async Task IssueFlowAsync(Ctx c, int requester, int store, int? project, string purpose, string priority, int daysAgo,
                                             (string Code, decimal Qty)[] lines, string until, string? note = null, Dictionary<string, decimal>? give = null)
    {
        var who = new StockActor(requester, false, false, false);
        var (saved, id) = await c.Stock.SaveIssueAsync(new StockIssueEdit
        {
            LocationId = store, ProjectId = project, Purpose = purpose, Priority = priority, RequestDate = DateOnly.FromDateTime(DateTime.Today),
            Lines = lines.Select(l => new StockIssueLineEdit { StockItemId = c.Item[l.Code], Quantity = l.Qty }).ToList()
        }, who);
        if (!saved.Ok) throw new InvalidOperationException($"Request \"{purpose}\": {saved.Error}");

        if (until != "draft")
        {
            Check(await c.Stock.SubmitIssueAsync(id, who, c.Pm), purpose, "submit");
            if (until != "submit")
            {
                var task = (await c.Workflow.GetInboxAsync(c.Pm)).First(t => t.DocType.Trim() == "SI" && t.DocumentId == id);
                await c.Workflow.OpenTaskAsync(task.TaskId, c.Pm);
                var decision = until is "return" or "reject" ? until : "approve";
                var act = await c.Workflow.ActAsync(task.TaskId, decision, note ?? (decision == "approve" ? "Approved." : null), null, c.Pm);
                if (!act.Ok) throw new InvalidOperationException($"Request \"{purpose}\" ({decision}): {act.Message}");

                if (until == "issue")
                {
                    var detail = (await c.Stock.GetIssueAsync(id, c.Keeper))!;
                    var qty = detail.Lines.ToDictionary(l => l.IssueLineId,
                        l => give is not null && give.TryGetValue(l.ItemCode, out var g) ? g : l.Quantity);
                    Check(await c.Stock.IssueAsync(id, qty, c.Keeper), purpose, "hand out");
                }
            }
        }
        await BackdateAsync(c, id, daysAgo);
    }

    private static void Check(Result r, string purpose, string step)
    {
        if (!r.Ok) throw new InvalidOperationException($"Request \"{purpose}\" ({step}): {r.Error}");
    }

    /// <summary>Moves a request, its approval trail and its handout back in time; the handout lands one day after the request.</summary>
    private static async Task BackdateAsync(Ctx c, int issueId, int days)
    {
        if (days <= 0) return;
        var handoutDays = Math.Max(0, days - 1);
        await using var db = await c.Factory.CreateDbContextAsync();
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE dbo.StockIssues
               SET RequestDate = DATEADD(DAY, -{1}, RequestDate),
                   CreatedAt   = DATEADD(HOUR, -2, DATEADD(DAY, -{1}, CreatedAt)),
                   UpdatedAt   = DATEADD(DAY, -{1}, UpdatedAt),
                   IssuedAt    = DATEADD(DAY, -{2}, IssuedAt)
             WHERE IssueId = {0};
            UPDATE dbo.StockMovements
               SET MovementDate = DATEADD(DAY, -{2}, MovementDate), CreatedAt = DATEADD(DAY, -{2}, CreatedAt)
             WHERE IssueId = {0};
            UPDATE t SET AssignedAt  = DATEADD(DAY, -{1}, t.AssignedAt),  OpenedAt = DATEADD(DAY, -{1}, t.OpenedAt),
                         CompletedAt = DATEADD(DAY, -{1}, t.CompletedAt), SignedAt = DATEADD(DAY, -{1}, t.SignedAt),
                         DueAt       = DATEADD(DAY, -{1}, t.DueAt)
              FROM dbo.WorkflowTasks t JOIN dbo.WorkflowInstances i ON i.InstanceId = t.InstanceId
             WHERE i.DocType = 'SI' AND i.DocumentId = {0};
            UPDATE h SET ActionAt = DATEADD(DAY, -{1}, h.ActionAt)
              FROM dbo.WorkflowHistory h JOIN dbo.WorkflowInstances i ON i.InstanceId = h.InstanceId
             WHERE i.DocType = 'SI' AND i.DocumentId = {0};
            UPDATE dbo.WorkflowInstances
               SET StartedAt = DATEADD(DAY, -{1}, StartedAt), CompletedAt = DATEADD(DAY, -{1}, CompletedAt)
             WHERE DocType = 'SI' AND DocumentId = {0};
            """, issueId, days, handoutDays);
    }
}
