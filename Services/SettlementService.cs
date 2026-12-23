using System.Globalization;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// ---------------------------------------------------------------- models

public sealed class SettlementLineEdit
{
    /// <summary>The saved line being edited; 0 for a new one.</summary>
    public int SettlementLineId { get; set; }
    public DateOnly ExpenseDate { get; set; }
    public string Description { get; set; } = "";
    public string? ReceiptNumber { get; set; }
    public int? BudgetLineId { get; set; }
    public int? SubBudgetLineId { get; set; }
    /// <summary>The saved budget line, as text. Shown on the screen, never saved.</summary>
    public string? BudgetLabel { get; set; }
    public int? UnitId { get; set; }
    /// <summary>The unit's name as saved on the line.</summary>
    public string? Unit { get; set; }
    public decimal Quantity { get; set; } = 1;
    public decimal Frequency { get; set; } = 1;
    public decimal UnitCost { get; set; }
    /// <summary>Quantity x frequency x unit cost, rounded once.</summary>
    public decimal Amount => Money.Line(ItemUnits.Total(Quantity, Frequency), UnitCost);
}

public sealed class SettlementEdit
{
    public int SettlementId { get; set; }
    public int AdvanceId { get; set; }
    public string AdvanceNumber { get; set; } = "";
    public string Requester { get; set; } = "";
    public string Currency { get; set; } = "";
    public decimal AdvanceAmount { get; set; }
    public DateOnly SettlementDate { get; set; }
    public string? Notes { get; set; }
    public byte[]? RowVersion { get; set; }
    public List<SettlementLineEdit> Lines { get; set; } = new();
    /// <summary>Sub-budget lines the expenses can be charged to (the advance's currency, and its project when it has one).</summary>
    public List<BudgetLineOption> BudgetChoices { get; set; } = new();
}

public sealed class SettlementListRow
{
    public int SettlementId { get; set; }
    public string SettlementNumber { get; set; } = "";
    public DateOnly SettlementDate { get; set; }
    public string AdvanceNumber { get; set; } = "";
    public string Requester { get; set; } = "";
    public string Currency { get; set; } = "";
    public decimal AdvanceAmount { get; set; }
    public decimal ExpensesTotal { get; set; }
    public decimal RefundAmount { get; set; }
    public string Status { get; set; } = "";
    public string? Holder { get; set; }
}

public sealed class SettlementLineView
{
    public int LineNumber { get; set; }
    public DateOnly ExpenseDate { get; set; }
    public string Description { get; set; } = "";
    public string? ReceiptNumber { get; set; }
    public string BudgetLabel { get; set; } = "";
    // empty on lines saved before units and frequency
    public string? Unit { get; set; }
    public decimal? Quantity { get; set; }
    public decimal? Frequency { get; set; }
    public decimal? UnitCost { get; set; }
    public decimal Amount { get; set; }
}

public sealed class SettlementDetail
{
    public AdvanceSettlement Settlement { get; set; } = null!;
    public string AdvanceNumber { get; set; } = "";
    public string Requester { get; set; } = "";
    public string? Holder { get; set; }
    public string? ClosedBy { get; set; }
    public List<SettlementLineView> Lines { get; set; } = new();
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
    public bool CanClose { get; set; }
    public bool CanCreateJournalEntry { get; set; }
    /// <summary>Journal entry pages are for the main office.</summary>
    public bool CanOpenJournal { get; set; }
    /// <summary>Whose cash can receive a refund, when the user can close the settlement.</summary>
    public CashChoices? Cash { get; set; }
    /// <summary>For a cash refund: whose cash received it.</summary>
    public string? RefundCashOfficeName { get; set; }
}

/// <summary>
/// Settlement of a paid advance: the employee lists what was spent (with receipts) and gives back what is left over.
/// Expenses cannot be more than the advance. After approval, finance closes the settlement: the expenses are added to Spent
/// on their budget lines, the refund (if any) is recorded, and the advance becomes Closed.
/// </summary>
public sealed class SettlementService(IDbContextFactory<ErbDbContext> factory, WorkflowService workflow)
{
    public const int MaxLines = 100;

    /// <summary>Administrator and Finance Officer see every settlement; others see their own or ones routed to them.</summary>
    private static bool SeesAll(Actor actor) => actor.IsAdmin || actor.IsFinance;

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // ============================================================ Lists

    public async Task<List<SettlementListRow>> GetListAsync(string? status, bool onlyMine, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        IQueryable<AdvanceSettlement> query = db.AdvanceSettlements.AsNoTracking();
        if (!string.IsNullOrEmpty(status)) query = query.Where(s => s.Status == status);
        if (onlyMine || !SeesAll(actor))
        {
            var uid = actor.UserId;
            var routed = from t in db.WorkflowTasks
                         join w in db.WorkflowInstances on t.InstanceId equals w.InstanceId
                         where w.DocType == "SE" && t.AssignedToId == uid
                         select w.DocumentId;
            query = onlyMine && SeesAll(actor)
                ? query.Where(s => s.CreatedById == uid)
                : query.Where(s => s.CreatedById == uid || routed.Contains(s.SettlementId));
        }
        query = query.InScope(db, await LocationRules.ScopeAsync(db, actor.UserId));
        var rows = await query.OrderByDescending(s => s.SettlementId).Take(500).ToListAsync();
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var advanceIds = rows.Select(r => r.AdvanceId).Distinct().ToList();
        var advances = await db.Advances.AsNoTracking().Where(a => advanceIds.Contains(a.AdvanceId)).ToDictionaryAsync(a => a.AdvanceId, a => a.AdvanceNumber);
        return rows.Select(r => new SettlementListRow
        {
            SettlementId = r.SettlementId, SettlementNumber = r.SettlementNumber, SettlementDate = r.SettlementDate,
            AdvanceNumber = advances.GetValueOrDefault(r.AdvanceId, ""), Requester = users.GetValueOrDefault(r.CreatedById, ""),
            Currency = r.Currency.Trim(), AdvanceAmount = r.AdvanceAmount, ExpensesTotal = r.ExpensesTotal, RefundAmount = r.RefundAmount ?? 0,
            Status = r.Status, Holder = r.CurrentHolderId is int h ? users.GetValueOrDefault(h) : null
        }).ToList();
    }

    // ============================================================ Edit model

    /// <summary>
    /// Lines of open sub-budgets that fit the advance, plus the ones already on the settlement. An employee of a branch office
    /// sees the sub-budgets of their office and those for every office (BudgetLookups.SubBudgetOfficeAsync).
    /// </summary>
    private static async Task<List<BudgetLineOption>> ChoicesAsync(ErbDbContext db, Advance advance, List<int> include) =>
        await BudgetLookups.SubBudgetLinesAsync(db, include, advance.Currency.Trim(), advance.ProjectId, 0,
            await BudgetLookups.SubBudgetOfficeAsync(db, advance.RequesterId));

    /// <summary>A new settlement for a paid advance of the signed-in employee, or null when that is not possible.</summary>
    public async Task<SettlementEdit?> NewEditAsync(int advanceId, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        var ad = await db.Advances.AsNoTracking().FirstOrDefaultAsync(a => a.AdvanceId == advanceId);
        if (ad is null || ad.Status != "Paid" || ad.RequesterId != actor.UserId) return null;
        if (await db.AdvanceSettlements.AnyAsync(s => s.AdvanceId == advanceId && s.Status != "Rejected" && s.Status != "Cancelled")) return null;
        var name = await db.Users.AsNoTracking().Where(u => u.UserId == ad.RequesterId).Select(u => u.FullName).FirstOrDefaultAsync();
        return new SettlementEdit
        {
            AdvanceId = advanceId, AdvanceNumber = ad.AdvanceNumber, Requester = name ?? "", Currency = ad.Currency.Trim(), AdvanceAmount = ad.Amount,
            SettlementDate = DateOnly.FromDateTime(DateTime.Today), BudgetChoices = await ChoicesAsync(db, ad, new()),
            Lines = new() { new SettlementLineEdit { ExpenseDate = DateOnly.FromDateTime(DateTime.Today) } }
        };
    }

    public async Task<SettlementEdit?> GetEditAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var se = await db.AdvanceSettlements.AsNoTracking().FirstOrDefaultAsync(s => s.SettlementId == id);
        if (se is null) return null;
        var ad = await db.Advances.AsNoTracking().FirstAsync(a => a.AdvanceId == se.AdvanceId);
        var name = await db.Users.AsNoTracking().Where(u => u.UserId == ad.RequesterId).Select(u => u.FullName).FirstOrDefaultAsync();
        var lines = await db.AdvanceSettlementLines.AsNoTracking().Where(l => l.SettlementId == id).OrderBy(l => l.LineNumber).ToListAsync();
        var labels = await LineLabelsAsync(db, lines);
        return new SettlementEdit
        {
            SettlementId = id, AdvanceId = se.AdvanceId, AdvanceNumber = ad.AdvanceNumber, Requester = name ?? "", Currency = se.Currency.Trim(),
            AdvanceAmount = se.AdvanceAmount, SettlementDate = se.SettlementDate, Notes = se.Notes, RowVersion = se.RowVersion,
            BudgetChoices = await ChoicesAsync(db, ad, lines.Where(l => l.SubBudgetLineId != null).Select(l => l.SubBudgetLineId!.Value).ToList()),
            Lines = lines.Select(l => new SettlementLineEdit
            {
                SettlementLineId = l.SettlementLineId,
                ExpenseDate = l.ExpenseDate, Description = l.Description, ReceiptNumber = l.ReceiptNumber, BudgetLineId = l.BudgetLineId,
                SubBudgetLineId = l.SubBudgetLineId, BudgetLabel = labels.GetValueOrDefault(l.SettlementLineId),
                // an older line has only its amount: 1 x 1 x amount, with the unit still to be chosen
                UnitId = l.UnitId, Unit = l.Unit, Quantity = l.Quantity ?? 1m, Frequency = l.Frequency ?? 1m, UnitCost = l.UnitCost ?? l.Amount
            }).ToList()
        };
    }

    private static async Task<Dictionary<int, string>> LineLabelsAsync(ErbDbContext db, List<AdvanceSettlementLine> lines)
    {
        var ids = lines.Select(l => l.BudgetLineId).Distinct().ToList();
        var budgets = await (from b in db.BudgetLines.AsNoTracking()
                             join p in db.Projects.AsNoTracking() on b.ProjectId equals p.ProjectId
                             where ids.Contains(b.BudgetLineId)
                             select new { b.BudgetLineId, Label = p.ProjectCode + " / " + b.BudgetCode }).ToDictionaryAsync(x => x.BudgetLineId, x => x.Label);
        var names = await BudgetLookups.SubBudgetNamesAsync(db, lines.Select(l => l.SubBudgetLineId));
        return lines.ToDictionary(l => l.SettlementLineId,
            l => BudgetLookups.Label(budgets.GetValueOrDefault(l.BudgetLineId, ""), names, l.SubBudgetLineId));
    }

    // ============================================================ One settlement

    public async Task<SettlementDetail?> GetDetailAsync(int id, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        var se = await db.AdvanceSettlements.AsNoTracking().FirstOrDefaultAsync(s => s.SettlementId == id);
        if (se is null) return null;
        // role and location rules; the employee and people it was sent to always see it
        if (!await LocationRules.CanViewAsync(db, "SE", id, actor.UserId)) return null;
        var here = await LocationRules.CanUseAsync(db, "SE", id, actor.UserId);

        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var detail = new SettlementDetail
        {
            Settlement = se, Requester = users.GetValueOrDefault(se.CreatedById, ""),
            Holder = se.CurrentHolderId is int h ? users.GetValueOrDefault(h) : null,
            ClosedBy = se.ClosedById is int c ? users.GetValueOrDefault(c) : null,
            AdvanceNumber = await db.Advances.AsNoTracking().Where(a => a.AdvanceId == se.AdvanceId).Select(a => a.AdvanceNumber).FirstOrDefaultAsync() ?? ""
        };

        var lines = await db.AdvanceSettlementLines.AsNoTracking().Where(l => l.SettlementId == id).OrderBy(l => l.LineNumber).ToListAsync();
        var labels = await LineLabelsAsync(db, lines);
        detail.Lines = lines.Select(l => new SettlementLineView
        {
            LineNumber = l.LineNumber, ExpenseDate = l.ExpenseDate, Description = l.Description, ReceiptNumber = l.ReceiptNumber,
            BudgetLabel = labels.GetValueOrDefault(l.SettlementLineId, ""),
            Unit = l.Unit, Quantity = l.Quantity, Frequency = l.Frequency, UnitCost = l.UnitCost, Amount = l.Amount
        }).ToList();

        var task = await (from t in db.WorkflowTasks.AsNoTracking()
                          join w in db.WorkflowInstances.AsNoTracking() on t.InstanceId equals w.InstanceId
                          where w.DocType == "SE" && w.DocumentId == id && w.Status == "InProgress" && t.Status == "Pending"
                          select new { t.TaskId, t.AssignedToId }).FirstOrDefaultAsync();
        detail.PendingTaskId = task?.TaskId;
        detail.PendingAssigneeId = task?.AssignedToId;

        if (se.Status == "Closed")
        {
            var entry = await db.JournalEntries.AsNoTracking().Where(j => j.SettlementId == id && j.Status != "Reversed")
                .Select(j => new { j.JEId, j.JENumber, j.Status }).FirstOrDefaultAsync();
            detail.JournalEntryId = entry?.JEId;
            detail.JournalEntryNumber = entry?.JENumber;
            detail.JournalEntryStatus = entry?.Status;
        }

        var ownerOrAdmin = actor.IsAdmin || se.CreatedById == actor.UserId;
        var hasRoute = await db.WorkflowInstances.AnyAsync(w => w.DocType == "SE" && w.DocumentId == id);
        var editableState = se.Status is "Draft" or "Returned";
        detail.Editable = ownerOrAdmin && editableState;
        detail.CanSubmit = se.CreatedById == actor.UserId && editableState;
        detail.CanDelete = ownerOrAdmin && se.Status == "Draft" && !hasRoute;
        detail.CanCancel = ownerOrAdmin && se.Status is "Draft" or "Returned" or "Submitted" or "Approved";
        detail.CanAttach = (ownerOrAdmin || (SeesAll(actor) && here)) && se.Status is not ("Cancelled" or "Rejected");
        detail.CanClose = here && SeesAll(actor) && se.Status == "Approved" && se.CreatedById != actor.UserId;
        if (detail.CanClose && se.RefundAmount > 0) detail.Cash = await CashBoxes.ChoicesAsync(db, actor.UserId, se.Currency.Trim());
        if (se.Status == "Closed" && se.RefundMethod?.Trim() == CashBoxes.Method)
            detail.RefundCashOfficeName = Offices.NameOf(se.RefundCashLocationId, await Offices.NamesAsync(db), await Offices.MainIdsAsync(db));
        // journals are kept by the main office
        detail.CanOpenJournal = (await LocationRules.ScopeAsync(db, actor.UserId)).Unlimited;
        detail.CanCreateJournalEntry = SeesAll(actor) && se.Status == "Closed" && detail.JournalEntryId is null && detail.CanOpenJournal;
        return detail;
    }

    // ============================================================ Save

    private static async Task<string> NextNumberAsync(ErbDbContext db, int year)
    {
        var prefix = $"SE-{year}-";
        var numbers = await db.AdvanceSettlements.AsNoTracking().Where(s => s.SettlementNumber.StartsWith(prefix)).Select(s => s.SettlementNumber).ToListAsync();
        var max = numbers.Select(n => int.TryParse(n.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0)
            .DefaultIfEmpty(0).Max();
        return prefix + (max + 1).ToString("D4", CultureInfo.InvariantCulture);
    }

    public async Task<(Result Result, int SettlementId)> SaveAsync(SettlementEdit e, Actor actor)
    {
        if (e.SettlementDate == default) return (Result.Fail("Enter the settlement date."), 0);
        if (e.Lines.Count > MaxLines) return (Result.Fail($"At most {MaxLines} expense lines."), 0);
        if (e.SettlementId != 0 && e.RowVersion is null) return (Result.Fail("Reload the page and try again."), 0);
        var lines = e.Lines.Where(l => l.UnitCost != 0m || l.UnitId is not null || !string.IsNullOrWhiteSpace(l.Description)
            || l.SubBudgetLineId is not null || l.BudgetLineId is not null).ToList();

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var ad = await db.Advances.AsNoTracking().FirstOrDefaultAsync(a => a.AdvanceId == e.AdvanceId);
        if (ad is null) return (Result.Fail("The advance no longer exists."), 0);
        if (ad.Status != "Paid") return (Result.Fail("Only a paid advance can be settled."), 0);
        if (ad.RequesterId != actor.UserId && !(actor.IsAdmin && e.SettlementId != 0))
            return (Result.Fail("Only the employee who received the advance can settle it."), 0);

        var choices = await ChoicesAsync(db, ad, lines.Where(l => l.SubBudgetLineId != null).Select(l => l.SubBudgetLineId!.Value).ToList());
        // the employee's office decides which sub-budgets a new line may use; lines already saved stay
        var office = await BudgetLookups.SubBudgetOfficeAsync(db, ad.RequesterId);
        var already = e.SettlementId == 0 ? new HashSet<int>()
            : (await db.AdvanceSettlementLines.AsNoTracking().Where(x => x.SettlementId == e.SettlementId && x.SubBudgetLineId != null)
                .Select(x => x.SubBudgetLineId!.Value).ToListAsync()).ToHashSet();
        var today = DateOnly.FromDateTime(DateTime.Today.AddDays(1));
        for (var n = 0; n < lines.Count; n++)
        {
            var l = lines[n];
            var label = $"Line {n + 1}";
            if (l.ExpenseDate == default || l.ExpenseDate > today) return (Result.Fail($"{label}: enter the date of the expense (not in the future)."), 0);
            if (string.IsNullOrWhiteSpace(l.Description)) return (Result.Fail($"{label}: describe the expense."), 0);
            if (l.Description.Trim().Length > 500) return (Result.Fail($"{label}: the description is too long."), 0);
            if (ItemUnits.Check(l.Quantity, l.Frequency) is { } wrong) return (Result.Fail($"{label}: {wrong}"), 0);
            if (l.UnitCost <= 0 || l.UnitCost > 999_999_999_999m) return (Result.Fail($"{label}: enter a unit cost greater than zero."), 0);
            if (Math.Round(l.UnitCost, 2) != l.UnitCost) return (Result.Fail($"{label}: use at most two decimals in the unit cost."), 0);
            if (l.Amount <= 0) return (Result.Fail($"{label}: the amount must be greater than zero."), 0);
            var choice = choices.FirstOrDefault(c => c.SubBudgetLineId == l.SubBudgetLineId);
            if (l.SubBudgetLineId is null || choice is null)
                return (Result.Fail($"{label}: choose a sub-budget line in {ad.Currency.Trim()}" + (ad.ProjectId is null ? "." : " of the advance's project.")), 0);
            if (!choice.IsOpen) return (Result.Fail($"{label}: sub-budget \"{choice.SubBudgetName}\" is not open. Choose a line of an open sub-budget."), 0);
            if (!already.Contains(choice.SubBudgetLineId!.Value) && BudgetLookups.OtherOffice(choice, office, label) is { } elsewhere)
                return (Result.Fail(elsewhere), 0);
            l.BudgetLineId = choice.BudgetLineId;
        }
        var total = lines.Sum(l => l.Amount);
        if (total > ad.Amount) return (Result.Fail($"The expenses ({total:N2}) are more than the advance ({ad.Amount:N2}). An expense above the advance cannot be settled here."), 0);

        var units = await db.Units.AsNoTracking().ToListAsync();
        var savedBefore = e.SettlementId == 0
            ? new List<AdvanceSettlementLine>()
            : await db.AdvanceSettlementLines.AsNoTracking().Where(l => l.SettlementId == e.SettlementId).ToListAsync();
        var lineUnits = new List<UnitRules.Choice>();
        for (var n = 0; n < lines.Count; n++)
        {
            var kept = savedBefore.FirstOrDefault(x => x.SettlementLineId == lines[n].SettlementLineId);
            var unit = UnitRules.Resolve(units, lines[n].UnitId, lines[n].Unit, kept?.UnitId, kept?.Unit);
            if (unit.Error is not null) return (Result.Fail($"Line {n + 1}: {unit.Error}"), 0);
            lineUnits.Add(unit);
        }

        AdvanceSettlement se;
        var isNew = e.SettlementId == 0;
        if (isNew)
        {
            if (await db.AdvanceSettlements.AnyAsync(s => s.AdvanceId == e.AdvanceId && s.Status != "Rejected" && s.Status != "Cancelled"))
                return (Result.Fail("This advance already has a settlement."), 0);
            se = new AdvanceSettlement { AdvanceId = ad.AdvanceId, Status = "Draft", CreatedById = ad.RequesterId, CreatedAt = DateTime.Now };
        }
        else
        {
            var existing = await db.AdvanceSettlements.FirstOrDefaultAsync(s => s.SettlementId == e.SettlementId);
            if (existing is null) return (Result.Fail("This settlement no longer exists."), 0);
            if (existing.AdvanceId != e.AdvanceId) return (Result.Fail("The advance of a settlement cannot change."), 0);
            if (!(actor.IsAdmin || existing.CreatedById == actor.UserId)) return (Result.Fail("Only the employee (or an administrator) can edit this settlement."), 0);
            if (existing.Status is not ("Draft" or "Returned")) return (Result.Fail($"A {existing.Status} settlement cannot be edited."), 0);
            se = existing;
            db.Entry(se).Property(s => s.RowVersion).OriginalValue = e.RowVersion!;
            se.UpdatedAt = DateTime.Now;
        }
        se.SettlementDate = e.SettlementDate;
        se.Currency = ad.Currency.Trim();
        se.AdvanceAmount = ad.Amount;
        se.ExpensesTotal = total;
        se.Notes = Clean(e.Notes);

        if (isNew)
        {
            db.AdvanceSettlements.Add(se);
            for (var attempt = 0; ; attempt++)
            {
                se.SettlementNumber = await NextNumberAsync(db, DateTime.Now.Year);
                var created = await db.TrySaveAsync();
                if (created.Ok) break;
                if (attempt == 4) return (created, 0);
            }
        }
        else
        {
            var header = await db.TrySaveAsync();
            if (!header.Ok) return (header, 0);
            db.AdvanceSettlementLines.RemoveRange(await db.AdvanceSettlementLines.Where(l => l.SettlementId == se.SettlementId).ToListAsync());
            var removed = await db.TrySaveAsync();
            if (!removed.Ok) return (removed, 0);
        }

        var choiceIds = choices.Select(c => c.BudgetLineId).Distinct().ToList();
        var budgets = await db.BudgetLines.AsNoTracking().Where(b => choiceIds.Contains(b.BudgetLineId)).ToDictionaryAsync(b => b.BudgetLineId);
        var number = 1;
        db.AdvanceSettlementLines.AddRange(lines.Select((l, index) => new AdvanceSettlementLine
        {
            UnitId = lineUnits[index].UnitId, Unit = lineUnits[index].Text, Quantity = l.Quantity, Frequency = l.Frequency, UnitCost = l.UnitCost,
            SettlementId = se.SettlementId, LineNumber = number++, ExpenseDate = l.ExpenseDate, Description = l.Description.Trim(),
            ReceiptNumber = Clean(l.ReceiptNumber), BudgetLineId = l.BudgetLineId!.Value, SubBudgetLineId = l.SubBudgetLineId, Amount = l.Amount,
            ExchangeRate = budgets[l.BudgetLineId.Value].ExchangeRate
        }));
        var savedLines = await db.TrySaveAsync();
        if (!savedLines.Ok) return (savedLines, 0);

        await tx.CommitAsync();
        return (Result.Success(), se.SettlementId);
    }

    // ============================================================ Submit, delete, cancel

    /// <summary>Checks that the expenses still fit what is left on their sub-budget lines (they are new spending).</summary>
    private static async Task<string?> BudgetCheckAsync(ErbDbContext db, int settlementId)
    {
        var lines = await db.AdvanceSettlementLines.AsNoTracking().Where(l => l.SettlementId == settlementId).ToListAsync();
        var spend = lines.GroupBy(l => new BudgetKey(l.BudgetLineId, l.SubBudgetLineId)).ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));
        return await BudgetCommitments.ApplyAsync(db, spend, new Dictionary<BudgetKey, decimal>(), check: true, apply: false);
    }

    public async Task<Result> SubmitAsync(int id, Actor actor, int? nextUserId)
    {
        await using (var db = await factory.CreateDbContextAsync())
        {
            var se = await db.AdvanceSettlements.AsNoTracking().FirstOrDefaultAsync(s => s.SettlementId == id);
            if (se is null) return Result.Fail("The settlement no longer exists.");
            if (se.CreatedById != actor.UserId) return Result.Fail("Only the employee who received the advance can submit the settlement.");
            if (se.Status is not ("Draft" or "Returned")) return Result.Fail($"A {se.Status} settlement cannot be submitted.");
            var advance = await db.Advances.AsNoTracking().FirstOrDefaultAsync(a => a.AdvanceId == se.AdvanceId);
            if (advance is null || advance.Status != "Paid") return Result.Fail("The advance is not in the Paid state.");
            if (se.ExpensesTotal > 0)
            {
                if (!await db.AdvanceSettlementLines.AnyAsync(l => l.SettlementId == id)) return Result.Fail("Add the expense lines first.");
                if (!await db.Attachments.AnyAsync(a => a.SettlementId == id)) return Result.Fail("Attach the receipts first (at least one file).");
                if (await db.AdvanceSettlementLines.AnyAsync(l => l.SettlementId == id && l.SubBudgetLineId == null))
                    return Result.Fail("Choose each expense's budget line from a sub-budget and save before submitting.");
                var budgetError = await BudgetCheckAsync(db, id);
                if (budgetError is not null) return Result.Fail(budgetError);
            }
        }
        return await workflow.SubmitAsync("SE", id, actor.UserId, nextUserId);
    }

    public async Task<Result> DeleteDraftAsync(int id, Actor actor, FileStore files)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var se = await db.AdvanceSettlements.FirstOrDefaultAsync(s => s.SettlementId == id);
        if (se is null) return Result.Success();
        if (!(actor.IsAdmin || se.CreatedById == actor.UserId)) return Result.Fail("Only the employee (or an administrator) can delete this settlement.");
        if (se.Status != "Draft") return Result.Fail("Only a draft can be deleted. Cancel the settlement instead.");
        if (await db.WorkflowInstances.AnyAsync(w => w.DocType == "SE" && w.DocumentId == id))
            return Result.Fail("This settlement has been through approval, so it cannot be deleted. Cancel it instead.");

        var attachments = await db.Attachments.Where(a => a.SettlementId == id).ToListAsync();
        db.Attachments.RemoveRange(attachments);
        db.AdvanceSettlements.Remove(se);   // its lines are removed by the database
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        await tx.CommitAsync();
        foreach (var a in attachments) await files.DeleteAsync(a.FilePath);
        return result;
    }

    /// <summary>Cancels a settlement that is not closed, stops its approval, and lets the employee start a new one.</summary>
    public async Task<Result> CancelAsync(int id, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var se = await db.AdvanceSettlements.FirstOrDefaultAsync(s => s.SettlementId == id);
        if (se is null) return Result.Fail("The settlement no longer exists.");
        if (!(actor.IsAdmin || se.CreatedById == actor.UserId)) return Result.Fail("Only the employee (or an administrator) can cancel this settlement.");
        if (se.Status is not ("Draft" or "Returned" or "Submitted" or "Approved")) return Result.Fail($"A {se.Status} settlement cannot be cancelled.");

        var now = DateTime.Now;
        var running = await db.WorkflowInstances.FirstOrDefaultAsync(w => w.DocType == "SE" && w.DocumentId == id && w.Status == "InProgress");
        if (running is not null)
        {
            foreach (var t in await db.WorkflowTasks.Where(t => t.InstanceId == running.InstanceId && t.Status == "Pending").ToListAsync())
            { t.Status = "Skipped"; t.CompletedAt = now; }
            running.Status = "Cancelled"; running.CompletedAt = now; running.CurrentStepOrder = null;
            db.Set<WorkflowHistory>().Add(new WorkflowHistory { InstanceId = running.InstanceId, Action = "Cancelled", FromUserId = actor.UserId, ActionAt = now, Note = "Settlement cancelled." });
        }
        se.Status = "Cancelled";
        se.CurrentHolderId = null;
        se.UpdatedAt = now;
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        await tx.CommitAsync();
        return result;
    }

    // ============================================================ Close

    /// <summary>
    /// Finance closes an approved settlement. The expenses go onto Spent of their budget lines (each line copies the budget
    /// line's current rate again), the refund of unspent money is recorded, and the advance becomes Closed.
    /// The person who received the advance cannot close their own settlement.
    /// </summary>
    public async Task<Result> CloseAsync(int id, string? refundMethod, DateOnly? refundDate, string? refundReference,
                                         int? cashOfficeId, Actor actor)
    {
        if (!SeesAll(actor)) return Result.Fail("Only the finance officer can close a settlement.");

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var se = await db.AdvanceSettlements.FirstOrDefaultAsync(s => s.SettlementId == id);
        if (se is null) return Result.Fail("The settlement no longer exists.");
        if (se.Status != "Approved") return Result.Fail("Only an approved settlement can be closed.");
        if (se.CreatedById == actor.UserId) return Result.Fail("You cannot close the settlement of your own advance.");
        if (!await LocationRules.CanUseAsync(db, "SE", id, actor.UserId)) return Result.Fail(LocationRules.Refused);
        var advance = await db.Advances.FirstOrDefaultAsync(a => a.AdvanceId == se.AdvanceId);
        if (advance is null || advance.Status != "Paid") return Result.Fail("The advance is not in the Paid state.");

        var currency = se.Currency.Trim();
        var refund = se.RefundAmount;
        int? refundCashLocationId = null;
        if (refund > 0)
        {
            if (refundMethod is null || !PaymentVoucherService.Methods.Contains(refundMethod)) return Result.Fail("Choose how the unspent money came back.");
            if (refundDate is not DateOnly date || date == default || date > DateOnly.FromDateTime(DateTime.Today.AddDays(1)))
                return Result.Fail("Enter the date the money came back (not in the future).");
            if (refundMethod is "BankTransfer" or "Cheque" && string.IsNullOrWhiteSpace(refundReference))
                return Result.Fail(refundMethod == "Cheque" ? "Enter the cheque number." : "Enter the transfer reference.");
            // the account must exist; for cash this also checks whose cash may receive the money
            var (cashLocationId, cashError) = await CashBoxes.ResolveAsync(db, actor.UserId, refundMethod, currency, cashOfficeId);
            if (cashError is not null) return Result.Fail(cashError);
            refundCashLocationId = cashLocationId;
        }

        var lines = await db.AdvanceSettlementLines.Where(l => l.SettlementId == id).ToListAsync();
        if (lines.Sum(l => l.Amount) != se.ExpensesTotal) return Result.Fail("The lines do not add up to the settlement total.");
        var budgetError = await BudgetCheckAsync(db, id);
        if (budgetError is not null) return Result.Fail(budgetError);
        var subIds = lines.Where(l => l.SubBudgetLineId != null).Select(l => l.SubBudgetLineId!.Value).Distinct().ToList();
        var subLines = await db.SubBudgetLines.Where(s => subIds.Contains(s.SubBudgetLineId)).ToDictionaryAsync(s => s.SubBudgetLineId);
        var ids = lines.Select(l => l.BudgetLineId).Distinct().ToList();
        var budgets = await db.BudgetLines.Where(b => ids.Contains(b.BudgetLineId)).ToDictionaryAsync(b => b.BudgetLineId);
        foreach (var l in lines)
        {
            var b = budgets[l.BudgetLineId];
            if (b.Currency.Trim() != currency) return Result.Fail($"Budget line {b.BudgetCode} is in {b.Currency.Trim()} but the advance is in {currency}.");
            l.ExchangeRate = b.ExchangeRate;
            b.SpentAmount += l.Amount;
            if (l.SubBudgetLineId is int subId) subLines[subId].SpentAmount += l.Amount;
        }
        foreach (var b in budgets.Values)
            if (b.SpentAmount + b.CommittedAmount > b.ApprovedAmount)
                return Result.Fail($"Budget line {b.BudgetCode}: the expenses would go over the approved amount ({b.ApprovedAmount:N2} {b.Currency.Trim()}). Ask the project team to adjust the budget.");

        var now = DateTime.Now;
        se.Status = "Closed";
        se.ClosedById = actor.UserId;
        se.ClosedAt = now;
        se.RefundMethod = refund > 0 ? refundMethod : null;
        se.RefundCashLocationId = refundCashLocationId;
        se.RefundDate = refund > 0 ? refundDate : null;
        se.RefundReference = refund > 0 && !string.IsNullOrWhiteSpace(refundReference) ? refundReference.Trim() : null;
        se.CurrentHolderId = null;
        se.UpdatedAt = now;
        advance.Status = "Closed";
        advance.UpdatedAt = now;

        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        await tx.CommitAsync();
        return Result.Success();
    }
}
