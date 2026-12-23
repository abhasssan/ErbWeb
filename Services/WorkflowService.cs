using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// ---------------------------------------------------------------- shapes returned to the pages

/// <summary>One row of the vInbox view.</summary>
public sealed class InboxRow
{
    public int TaskId { get; set; }
    public int AssignedToId { get; set; }
    public int InstanceId { get; set; }
    public string DocType { get; set; } = "";
    public int DocumentId { get; set; }
    public string DocNumber { get; set; } = "";
    public string Priority { get; set; } = "";
    public string Currency { get; set; } = "";
    public decimal Amount { get; set; }
    public string StepName { get; set; } = "";
    public string SentBy { get; set; } = "";
    public DateTime AssignedAt { get; set; }
    public DateTime? DueAt { get; set; }
    public int IsRead { get; set; }
    public int IsOverdue { get; set; }
}

public sealed record PersonOption(int UserId, string FullName, string RoleName);

public readonly record struct ActResult(bool Ok, string Message);

public sealed class TrailTask
{
    public int TaskId { get; set; }
    public int InstanceId { get; set; }
    public int StepOrder { get; set; }
    public string StepName { get; set; } = "";
    public string AssignedTo { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime AssignedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? DueAt { get; set; }
    public string? Comments { get; set; }
    public byte[]? SignatureImage { get; set; }
    public DateTime? SignedAt { get; set; }
}

public sealed class TrailEvent
{
    public DateTime At { get; set; }
    public string Action { get; set; } = "";
    public string? From { get; set; }
    public string? To { get; set; }
    public string? Note { get; set; }
}

public sealed class DocTrail
{
    public string? InstanceStatus { get; set; }
    public string? TemplateName { get; set; }
    public List<TrailTask> Tasks { get; set; } = new();
    public List<TrailEvent> Events { get; set; } = new();
}

/// <summary>What happens when the creator submits: the route, who signs now, and who can receive it next.</summary>
public sealed class SubmitPlan
{
    public string? Error { get; set; }
    public string TemplateName { get; set; } = "";
    public List<string> StepNames { get; set; } = new();
    public string? SignsNowAs { get; set; }
    public bool SignatureMissing { get; set; }
    public string? NextStepName { get; set; }
    public List<PersonOption> Candidates { get; set; } = new();
}

public sealed class TaskContext
{
    public int TaskId { get; set; }
    public int InstanceId { get; set; }
    public string Kind { get; set; } = "";
    public int DocumentId { get; set; }
    public string DocNumber { get; set; } = "";
    public string DocStatus { get; set; } = "";
    public int CreatorId { get; set; }
    public string CreatorName { get; set; } = "";
    public string StepName { get; set; } = "";
    public string TaskStatus { get; set; } = "";
    public int AssignedToId { get; set; }
    public string AssignedToName { get; set; } = "";
    public string? ReturnNote { get; set; }
    public bool RequiresSignature { get; set; }
    public bool IsFinal { get; set; }
    public string? NextStepName { get; set; }
    /// <summary>The document came back to its creator for changes; the creator edits and resubmits.</summary>
    public bool IsReturnedToCreator { get; set; }
    /// <summary>A purchase order whose total is outside its procurement method's limits: the warning. Approving is still allowed.</summary>
    public string? MethodLimitWarning { get; set; }
    public List<PersonOption> NextCandidates { get; set; } = new();
    public List<PersonOption> ReassignCandidates { get; set; } = new();
}

/// <summary>
/// The approval engine for purchase requests (PR), purchase orders (PO), payment vouchers (PV), advances (AD), advance settlements (SE)
/// and stock issue requests (SI).
/// A route is a fixed list of steps. Step 1 (no roles) is signed by the creator at the moment of submitting;
/// each later step is signed by one person who holds one of the step's roles and is picked by the sender.
/// Nobody signs twice in one round and nobody approves their own document.
/// </summary>
public sealed class WorkflowService(IDbContextFactory<ErbDbContext> factory)
{
    // ============================================================ Inbox

    public async Task<List<InboxRow>> GetInboxAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.Database
            .SqlQueryRaw<InboxRow>("SELECT * FROM dbo.vInbox WHERE AssignedToId = {0}", userId)
            .ToListAsync();
        return rows.OrderByDescending(r => r.Priority == "Urgent").ThenBy(r => r.DueAt ?? DateTime.MaxValue).ThenBy(r => r.AssignedAt).ToList();
    }

    public async Task<(int Total, int Overdue)> GetInboxCountsAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.Database
            .SqlQueryRaw<InboxRow>("SELECT * FROM dbo.vInbox WHERE AssignedToId = {0}", userId)
            .ToListAsync();
        return (rows.Count, rows.Count(r => r.IsOverdue == 1));
    }

    // ============================================================ Internals

    /// <summary>The document being approved: a PR/PO, a payment voucher, an advance, or an advance settlement.</summary>
    private sealed class Subject
    {
        public PurchaseDocument? Doc { get; init; }
        public PaymentVoucher? Pv { get; init; }
        public Advance? Ad { get; init; }
        public AdvanceSettlement? Se { get; init; }
        public StockIssue? Si { get; init; }

        public string Kind => Doc is not null ? Doc.DocType.Trim() : Pv is not null ? "PV" : Ad is not null ? "AD" : Se is not null ? "SE" : "SI";
        public int Id => Doc?.DocumentId ?? Pv?.PVId ?? Ad?.AdvanceId ?? Se?.SettlementId ?? Si!.IssueId;
        public string Number => Doc?.DocNumber ?? Pv?.PVNumber ?? Ad?.AdvanceNumber ?? Se?.SettlementNumber ?? Si!.IssueNumber;
        /// <summary>The preparer; for an advance or its settlement this is the employee who received the money.</summary>
        public int CreatorId => Doc?.CreatedById ?? Pv?.PreparedById ?? Ad?.RequesterId ?? Se?.CreatedById ?? Si!.RequestedById;
        /// <summary>A stock issue has no money: empty currency, amount 0 (the route must not filter on amount).</summary>
        public string Currency => (Doc?.Currency ?? Pv?.Currency ?? Ad?.Currency ?? Se?.Currency ?? "").Trim();
        public decimal Amount => Doc is not null
            ? (Doc.DocType == "PO" ? Doc.TotalAmount ?? Doc.TotalEstimatedAmount : Doc.TotalEstimatedAmount)
            : Pv is not null ? Pv.GrossAmount : Ad is not null ? Ad.Amount : Se is not null ? Se.ExpensesTotal : 0m;

        public string Status
        {
            get => Doc?.Status ?? Pv?.Status ?? Ad?.Status ?? Se?.Status ?? Si!.Status;
            set
            {
                if (Doc is not null) Doc.Status = value;
                else if (Pv is not null) Pv.Status = value;
                else if (Ad is not null) Ad.Status = value;
                else if (Se is not null) Se.Status = value;
                else Si!.Status = value;
            }
        }

        public void Hold(int? userId)
        {
            var now = DateTime.Now;
            if (Doc is not null) { Doc.CurrentHolderId = userId; Doc.UpdatedAt = now; }
            else if (Pv is not null) { Pv.CurrentHolderId = userId; Pv.UpdatedAt = now; }
            else if (Ad is not null) { Ad.CurrentHolderId = userId; Ad.UpdatedAt = now; }
            else if (Se is not null) { Se.CurrentHolderId = userId; Se.UpdatedAt = now; }
            else { Si!.CurrentHolderId = userId; Si.UpdatedAt = now; }
        }

        /// <summary>Status the document goes back to when it is returned for changes.</summary>
        public string ReturnedStatus => Kind is "PR" or "AD" or "SE" or "SI" ? "Returned" : "Draft";

        /// <summary>True when the document is back with its creator for changes.</summary>
        public bool InEditableState => Kind switch
        {
            "PR" or "AD" or "SE" or "SI" => Status is "Draft" or "Returned",
            _ => Status == "Draft"
        };
    }

    private static async Task<Subject?> LoadSubjectAsync(ErbDbContext db, string kind, int id)
    {
        if (kind is "PR" or "PO")
        {
            var doc = await db.PurchaseDocuments.FirstOrDefaultAsync(d => d.DocumentId == id && d.DocType == kind);
            return doc is null ? null : new Subject { Doc = doc };
        }
        if (kind == "PV")
        {
            var pv = await db.PaymentVouchers.FirstOrDefaultAsync(v => v.PVId == id);
            return pv is null ? null : new Subject { Pv = pv };
        }
        if (kind == "AD")
        {
            var ad = await db.Advances.FirstOrDefaultAsync(a => a.AdvanceId == id);
            return ad is null ? null : new Subject { Ad = ad };
        }
        if (kind == "SE")
        {
            var se = await db.AdvanceSettlements.FirstOrDefaultAsync(x => x.SettlementId == id);
            return se is null ? null : new Subject { Se = se };
        }
        if (kind == "SI")
        {
            var si = await db.StockIssues.FirstOrDefaultAsync(x => x.IssueId == id);
            return si is null ? null : new Subject { Si = si };
        }
        return null;
    }

    private static async Task<List<int>> RoleIdsAsync(ErbDbContext db, int templateStepId) =>
        await db.Database
            .SqlQueryRaw<int>("SELECT RoleId AS Value FROM dbo.WorkflowStepRoles WHERE TemplateStepId = {0}", templateStepId)
            .ToListAsync();

    /// <summary>Start of the current round: the last time the route was started or reopened.</summary>
    private static async Task<DateTime> RoundStartAsync(ErbDbContext db, int instanceId)
    {
        var starts = await db.Set<WorkflowHistory>().AsNoTracking()
            .Where(h => h.InstanceId == instanceId && (h.Action == "Started" || h.Action == "Reopened"))
            .Select(h => h.ActionAt).ToListAsync();
        return starts.Count == 0 ? DateTime.MinValue : starts.Max();
    }

    private static async Task<List<int>> SignersThisRoundAsync(ErbDbContext db, int instanceId)
    {
        var from = await RoundStartAsync(db, instanceId);
        return await db.WorkflowTasks.AsNoTracking()
            .Where(t => t.InstanceId == instanceId && t.Status == "Approved" && t.AssignedAt >= from)
            .Select(t => t.AssignedToId).ToListAsync();
    }

    /// <summary>
    /// People who can receive a step: holders of one of the step's roles, active, other than the document's creator
    /// and anyone in <paramref name="exclude"/>. A step without roles belongs to the creator.
    /// </summary>
    private static async Task<List<PersonOption>> CandidatesAsync(ErbDbContext db, WorkflowTemplateStep step, Subject s, IEnumerable<int> exclude)
    {
        var creatorId = s.CreatorId;
        var roleIds = await RoleIdsAsync(db, step.TemplateStepId);
        if (roleIds.Count == 0)
        {
            return await (from u in db.Users.AsNoTracking()
                          join r in db.Roles.AsNoTracking() on u.RoleId equals r.RoleId
                          where u.UserId == creatorId && u.IsActive
                          select new PersonOption(u.UserId, u.FullName, r.RoleName)).ToListAsync();
        }
        var blocked = exclude.Append(creatorId).Distinct().ToList();
        var people = await (from u in db.Users.AsNoTracking()
                      join r in db.Roles.AsNoTracking() on u.RoleId equals r.RoleId
                      where u.IsActive && roleIds.Contains(u.RoleId) && !blocked.Contains(u.UserId)
                      orderby u.FullName
                      select new PersonOption(u.UserId, u.FullName, r.RoleName)).ToListAsync();
        return await LocationRules.ApproversAtAsync(db, people, await LocationRules.LocationOfAsync(db, s.Kind, s.Id));
    }

    private static DateTime? Due(WorkflowTemplateStep step, DateTime now) =>
        step.SlaHours is int h ? now.AddHours(h) : null;

    /// <summary>Two notes as one; either may be empty.</summary>
    private static string? Join(string? first, string? second) =>
        string.IsNullOrWhiteSpace(first) ? second : string.IsNullOrWhiteSpace(second) ? first : $"{first.Trim()} · {second}";

    /// <summary>Comments and history notes hold at most 1000 characters.</summary>
    private static string? Clip(string? text) => text is { Length: > 1000 } ? text[..999] + "…" : text;

    private static void History(ErbDbContext db, int instanceId, int? taskId, string action, int? from, int? to, string? note, DateTime at) =>
        db.Set<WorkflowHistory>().Add(new WorkflowHistory
        {
            InstanceId = instanceId, TaskId = taskId, Action = action, FromUserId = from, ToUserId = to, ActionAt = at,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()
        });

    private static async Task<(WorkflowTemplate Template, List<WorkflowTemplateStep> Steps)?> PickTemplateAsync(
        ErbDbContext db, string kind, decimal amount, string currency)
    {
        var templates = await db.WorkflowTemplates.AsNoTracking().Where(t => t.DocType == kind && t.IsActive).ToListAsync();
        var template = templates
            .Where(t => (t.Currency == null || t.Currency.Trim() == currency)
                        && (t.MinAmount == null || amount >= t.MinAmount) && (t.MaxAmount == null || amount < t.MaxAmount))
            .OrderByDescending(t => t.MinAmount ?? 0m).FirstOrDefault();
        if (template is null) return null;
        var steps = await db.WorkflowTemplateSteps.AsNoTracking().Where(s => s.TemplateId == template.TemplateId).OrderBy(s => s.StepOrder).ToListAsync();
        return steps.Count == 0 ? null : (template, steps);
    }

    private static async Task<byte[]?> SignatureOfAsync(ErbDbContext db, int userId)
    {
        var image = await db.Users.AsNoTracking().Where(u => u.UserId == userId).Select(u => u.SignatureImage).FirstOrDefaultAsync();
        return image is { Length: > 0 } ? image : null;
    }

    /// <summary>The effect of the last approval. Returns an error (nothing is changed) or null with the new status set.</summary>
    private static async Task<string?> FinalApprovalAsync(ErbDbContext db, Subject s)
    {
        switch (s.Kind)
        {
            case "PR":
            {
                // A request over budget is not blocked (it carries OverBudgetNote for the approvers); the order and the payment are checked.
                var items = await db.PurchaseDocumentItems.Where(i => i.DocumentId == s.Id).ToListAsync();
                var error = await BudgetCommitments.ApplyAsync(db, BudgetCommitments.SumByLine(items, BudgetCommitments.Estimated),
                    new Dictionary<BudgetKey, decimal>(), check: false, apply: true);
                if (error is not null) return error;
                s.Status = "Approved";
                return null;
            }
            case "PO":
            {
                var items = await db.PurchaseDocumentItems.Where(i => i.DocumentId == s.Id).ToListAsync();
                var release = await BudgetCommitments.PrPortionAsync(db, s.Id, items);
                var error = await BudgetCommitments.ApplyAsync(db, BudgetCommitments.SumByLine(items, BudgetCommitments.Agreed),
                    release, check: true, apply: true);
                if (error is not null) return error;
                s.Status = "Issued";
                return null;
            }
            case "PV" when s.Pv is { } direct && direct.SourceType.Trim() == PaymentVoucherService.DirectType:
            {
                // A direct voucher has no request that reserved the money: it is committed now, if it is still there,
                // and moves from Committed to Spent when it is paid (or is given back if the voucher is cancelled).
                var lines = await db.PaymentVoucherLines.AsNoTracking().Where(l => l.PVId == direct.PVId).ToListAsync();
                var error = await BudgetCommitments.ApplyAsync(db, PaymentVoucherService.DirectAmounts(lines),
                    new Dictionary<BudgetKey, decimal>(), check: true, apply: true);
                if (error is not null) return error;
                s.Status = "Approved";
                return null;
            }
            default:   // PV: approved and ready for payment (the budget moves when it is paid); AD and SE: approved, no budget effect yet (a settlement moves the budget when finance closes it)
                s.Status = "Approved";
                return null;
        }
    }

    private static string FinalMessage(string kind) => kind switch
    {
        "PO" => "Final approval: the purchase order is issued and its value is committed on the budget.",
        "PV" => "Final approval: the payment voucher is ready to be paid.",
        "AD" => "Final approval: the advance is approved. Finance can now prepare its payment voucher.",
        "SE" => "Final approval: the settlement is approved. Finance can now close it.",
        "SI" => "Final approval: the stock issue is approved. The store keeper can now hand out the items.",
        _ => "Final approval: the purchase request is approved and its value is committed on the budget."
    };

    // ============================================================ Submit

    /// <summary>Describes what submitting will do, for the confirmation panel. Does not change anything.</summary>
    public async Task<SubmitPlan> GetSubmitPlanAsync(string kind, int id, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var s = await LoadSubjectAsync(db, kind, id);
        if (s is null) return new SubmitPlan { Error = "The document no longer exists." };
        var picked = await PickTemplateAsync(db, kind, s.Amount, s.Currency);
        if (picked is null)
            return new SubmitPlan { Error = $"No active {kind} approval route covers {s.Amount:N2} {s.Currency}. Ask an administrator to set one up." };

        var (template, steps) = picked.Value;
        var plan = new SubmitPlan { TemplateName = template.TemplateName, StepNames = steps.Select(x => x.StepName).ToList() };
        var index = 0;
        if ((await RoleIdsAsync(db, steps[0].TemplateStepId)).Count == 0)
        {
            plan.SignsNowAs = steps[0].StepName;
            plan.SignatureMissing = steps[0].RequiresSignature && await SignatureOfAsync(db, userId) is null;
            index = 1;
        }
        if (index < steps.Count)
        {
            plan.NextStepName = steps[index].StepName;
            plan.Candidates = await CandidatesAsync(db, steps[index], s, Array.Empty<int>());
            if (plan.Candidates.Count == 0)
                plan.Error = $"Nobody can receive the step \"{steps[index].StepName}\": no active user at this location or the main office holds its role (the creator cannot approve their own document).";
        }
        return plan;
    }

    /// <summary>
    /// The creator sends the document into the route: signs the first step now and sends it to the chosen person.
    /// Also used to resubmit a document that was returned for changes.
    /// </summary>
    public async Task<Result> SubmitAsync(string kind, int id, int userId, int? nextUserId)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await using var tx = await db.Database.BeginTransactionAsync();

            var s = await LoadSubjectAsync(db, kind, id);
            if (s is null) return Result.Fail("The document no longer exists.");
            if (s.CreatorId != userId) return Result.Fail("Only the person who prepared the document can submit it.");
            if (!s.InEditableState) return Result.Fail($"A {s.Status} document cannot be submitted.");

            var running = await db.WorkflowInstances.FirstOrDefaultAsync(i => i.DocType == kind && i.DocumentId == id && i.Status == "InProgress");
            var pending = running is null ? null
                : await db.WorkflowTasks.FirstOrDefaultAsync(t => t.InstanceId == running.InstanceId && t.Status == "Pending");
            if (pending is not null && pending.AssignedToId != userId)
                return Result.Fail("This document is already in approval.");

            var picked = await PickTemplateAsync(db, kind, s.Amount, s.Currency);
            if (picked is null)
                return Result.Fail($"No active {kind} approval route covers {s.Amount:N2} {s.Currency}. Ask an administrator to set one up.");
            var (template, steps) = picked.Value;

            var now = DateTime.Now;
            // a purchase order outside its procurement method's limits goes on with the warning in the trail (set by PurchasingService)
            var limitNote = s.Doc?.DocType.Trim() == "PO" ? s.Doc.MethodLimitNote : null;
            var limitText = limitNote is null ? null : "Warning: " + limitNote;
            WorkflowInstance inst;
            if (running is null)
            {
                inst = new WorkflowInstance
                {
                    DocType = kind, DocumentId = id, TemplateId = template.TemplateId, Status = "InProgress",
                    CurrentStepOrder = steps[0].StepOrder, StartedById = userId, StartedAt = now
                };
                db.WorkflowInstances.Add(inst);
                await db.SaveChangesAsync();
                History(db, inst.InstanceId, null, "Started", userId, null, Join(template.TemplateName, limitText), now);
            }
            else
            {
                inst = running;
                if (pending is not null) { pending.Status = "Skipped"; pending.CompletedAt = now; }
                inst.TemplateId = template.TemplateId;
                inst.CurrentStepOrder = steps[0].StepOrder;
                History(db, inst.InstanceId, null, "Reopened", userId, null, Join("Resubmitted after changes.", limitText), now);
                await db.SaveChangesAsync();
            }

            // step 1 belongs to the creator: the submit is the signature
            var index = 0;
            if ((await RoleIdsAsync(db, steps[0].TemplateStepId)).Count == 0)
            {
                byte[]? signature = null;
                if (steps[0].RequiresSignature)
                {
                    signature = await SignatureOfAsync(db, userId);
                    if (signature is null) return Result.Fail("You have no signature image. Ask an administrator to add it on the Users page.");
                }
                var signedAt = now.AddMilliseconds(1);
                var first = new WorkflowTask
                {
                    InstanceId = inst.InstanceId, StepOrder = steps[0].StepOrder, StepName = steps[0].StepName,
                    AssignedToId = userId, AssignedById = userId, Status = "Approved", AssignedAt = signedAt, OpenedAt = signedAt,
                    CompletedAt = signedAt, SignatureImage = signature, SignedAt = signature is null ? null : signedAt,
                    Comments = Clip(limitText)
                };
                db.WorkflowTasks.Add(first);
                await db.SaveChangesAsync();
                History(db, inst.InstanceId, first.TaskId, signature is null ? "Sent" : "Signed", userId, null, steps[0].StepName, signedAt);
                index = 1;
            }

            if (index >= steps.Count)
            {
                var error = await FinalApprovalAsync(db, s);
                if (error is not null) return Result.Fail(error);
                inst.Status = "Completed"; inst.CompletedAt = now; inst.CurrentStepOrder = null;
                s.Hold(null);
                var team = await WorkQueueService.QueueRoleNamesAsync(db, kind);
                History(db, inst.InstanceId, null, "Completed", null, null,
                        team.Count == 0 ? "Route complete." : $"Route complete. Sent to {string.Join(" / ", team)} to {WorkQueueService.NextAction(kind)}.",
                        now.AddMilliseconds(2));
            }
            else
            {
                var step = steps[index];
                var candidates = await CandidatesAsync(db, step, s, Array.Empty<int>());
                var to = nextUserId ?? (candidates.Count == 1 ? candidates[0].UserId : (int?)null);
                if (to is null) return Result.Fail($"Choose who receives the step \"{step.StepName}\".");
                if (candidates.All(c => c.UserId != to))
                    return Result.Fail($"The person you chose cannot receive the step \"{step.StepName}\".");

                var sentAt = now.AddMilliseconds(2);
                var task = new WorkflowTask
                {
                    InstanceId = inst.InstanceId, StepOrder = step.StepOrder, StepName = step.StepName, AssignedToId = to.Value,
                    AssignedById = userId, Status = "Pending", AssignedAt = sentAt, DueAt = Due(step, sentAt)
                };
                db.WorkflowTasks.Add(task);
                await db.SaveChangesAsync();
                History(db, inst.InstanceId, task.TaskId, "Sent", userId, to, step.StepName, sentAt);
                inst.CurrentStepOrder = step.StepOrder;
                s.Hold(to);
                s.Status = kind switch { "PR" or "AD" or "SE" or "SI" => "Submitted", "PV" => "InApproval", _ => "Draft" };
            }

            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException) { return Result.Fail("Someone else changed this document at the same time. Reload and try again."); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql) { return Result.Fail("Database error: " + sql.Message); }
    }

    // ============================================================ Act on a task

    /// <summary>decision: approve, reject, return or reassign.</summary>
    public async Task<ActResult> ActAsync(int taskId, string decision, string? comment, int? nextUserId, int userId)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await using var tx = await db.Database.BeginTransactionAsync();

            var task = await db.WorkflowTasks.FirstOrDefaultAsync(t => t.TaskId == taskId);
            if (task is null) return new(false, "This task does not exist.");
            if (task.Status != "Pending") return new(false, "This task is no longer pending.");
            if (task.AssignedToId != userId) return new(false, "Only the person this task is assigned to can act on it.");

            var inst = await db.WorkflowInstances.FirstAsync(i => i.InstanceId == task.InstanceId);
            if (inst.Status != "InProgress") return new(false, "This route is no longer running.");

            var kind = inst.DocType.Trim();
            var s = await LoadSubjectAsync(db, kind, inst.DocumentId);
            if (s is null) return new(false, "The document no longer exists.");

            var steps = await db.WorkflowTemplateSteps.AsNoTracking().Where(x => x.TemplateId == inst.TemplateId).OrderBy(x => x.StepOrder).ToListAsync();
            var step = steps.First(x => x.StepOrder == task.StepOrder);
            var now = DateTime.Now;
            comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();

            // a task that is back with the creator is for editing, not for approving
            var returnedToCreator = task.AssignedToId == s.CreatorId && task.StepOrder == steps[0].StepOrder && s.InEditableState;
            if (returnedToCreator)
                return new(false, "This document was returned to you. Edit it and submit it again, or cancel it.");

            string message;
            switch (decision)
            {
                case "approve":
                {
                    byte[]? signature = null;
                    if (step.RequiresSignature)
                    {
                        signature = await SignatureOfAsync(db, userId);
                        if (signature is null) return new(false, "You have no signature image. Ask an administrator to add it on the Users page.");
                    }
                    var next = steps.FirstOrDefault(x => x.StepOrder > task.StepOrder);
                    PersonOption? receiver = null;
                    if (next is not null)
                    {
                        var exclude = (await SignersThisRoundAsync(db, inst.InstanceId)).Append(userId);
                        var candidates = await CandidatesAsync(db, next, s, exclude);
                        var to = nextUserId ?? (candidates.Count == 1 ? candidates[0].UserId : (int?)null);
                        if (to is null) return new(false, $"Choose who receives the step \"{next.StepName}\".");
                        receiver = candidates.FirstOrDefault(c => c.UserId == to);
                        if (receiver is null) return new(false, $"The person you chose cannot receive the step \"{next.StepName}\".");
                    }
                    else
                    {
                        var error = await FinalApprovalAsync(db, s);
                        if (error is not null) return new(false, error);
                    }

                    // approving a purchase order outside its procurement method's limits records that the approver saw the warning
                    var limitWarning = kind == "PO" ? await ProcurementLimits.WarningAsync(db, s.Id) : null;
                    var approvedWith = limitWarning is null ? null : "Approved with the warning: " + limitWarning;
                    task.Status = "Approved"; task.CompletedAt = now; task.Comments = Clip(Join(comment, approvedWith));
                    task.SignatureImage = signature; task.SignedAt = signature is null ? null : now;
                    History(db, inst.InstanceId, task.TaskId, signature is null ? "Sent" : "Signed", userId, null,
                            Clip(Join(comment ?? (signature is null ? "Approved." : "Approved and signed."), approvedWith)), now);

                    if (next is not null && receiver is not null)
                    {
                        await db.SaveChangesAsync();
                        var sentAt = now.AddMilliseconds(1);
                        var nt = new WorkflowTask
                        {
                            InstanceId = inst.InstanceId, StepOrder = next.StepOrder, StepName = next.StepName, AssignedToId = receiver.UserId,
                            AssignedById = userId, Status = "Pending", AssignedAt = sentAt, DueAt = Due(next, sentAt)
                        };
                        db.WorkflowTasks.Add(nt);
                        await db.SaveChangesAsync();
                        History(db, inst.InstanceId, nt.TaskId, "Sent", userId, receiver.UserId, next.StepName, sentAt);
                        inst.CurrentStepOrder = next.StepOrder;
                        s.Hold(receiver.UserId);
                        message = $"Approved and sent to {receiver.FullName} ({next.StepName}).";
                    }
                    else
                    {
                        inst.Status = "Completed"; inst.CompletedAt = now; inst.CurrentStepOrder = null;
                        s.Hold(null);
                        // the approved document shows in the next team's queue (worked out from its status); the preparer is told
                        var team = await WorkQueueService.QueueRoleNamesAsync(db, kind);
                        History(db, inst.InstanceId, null, "Completed", null, null,
                                team.Count == 0 ? "Route complete." : $"Route complete. Sent to {string.Join(" / ", team)} to {WorkQueueService.NextAction(kind)}.",
                                now.AddMilliseconds(1));
                        await WorkQueueService.NotifyApprovedAsync(db, kind, s.Id, inst.InstanceId, s.CreatorId, userId, now.AddMilliseconds(1));
                        message = FinalMessage(kind)
                                  + (team.Count == 0 ? "" : $" It is now in the queue of {string.Join(" / ", team)}.")
                                  + (s.CreatorId == userId ? "" : " The preparer was told.");
                    }
                    break;
                }

                case "reject":
                {
                    if (comment is null) return new(false, "Write the reason for rejecting.");
                    task.Status = "Rejected"; task.CompletedAt = now; task.Comments = comment;
                    inst.Status = "Rejected"; inst.CompletedAt = now; inst.CurrentStepOrder = null;
                    History(db, inst.InstanceId, task.TaskId, "Rejected", userId, null, comment, now);
                    s.Status = kind == "PO" ? "Cancelled" : "Rejected";
                    s.Hold(null);
                    message = "Rejected. The creator can see the reason in the trail.";
                    break;
                }

                case "return":
                {
                    if (comment is null) return new(false, "Tell the creator what to change.");
                    task.Status = "Returned"; task.CompletedAt = now; task.Comments = comment;
                    await db.SaveChangesAsync();
                    var first = steps[0];
                    var sentAt = now.AddMilliseconds(1);
                    var nt = new WorkflowTask
                    {
                        InstanceId = inst.InstanceId, StepOrder = first.StepOrder, StepName = first.StepName, AssignedToId = s.CreatorId,
                        AssignedById = userId, Status = "Pending", AssignedAt = sentAt, DueAt = Due(first, sentAt)
                    };
                    db.WorkflowTasks.Add(nt);
                    await db.SaveChangesAsync();
                    History(db, inst.InstanceId, nt.TaskId, "Returned", userId, s.CreatorId, comment, sentAt);
                    inst.CurrentStepOrder = first.StepOrder;
                    s.Status = s.ReturnedStatus;
                    s.Hold(s.CreatorId);
                    message = "Returned to the creator for changes.";
                    break;
                }

                case "reassign":
                {
                    var exclude = (await SignersThisRoundAsync(db, inst.InstanceId)).Append(userId);
                    var candidates = await CandidatesAsync(db, step, s, exclude);
                    if (nextUserId is null) return new(false, "Choose the person to send it to.");
                    var receiver = candidates.FirstOrDefault(c => c.UserId == nextUserId);
                    if (receiver is null) return new(false, "Choose another person who holds a role allowed at this step.");
                    task.Status = "Reassigned"; task.CompletedAt = now; task.Comments = comment;
                    await db.SaveChangesAsync();
                    var sentAt = now.AddMilliseconds(1);
                    var nt = new WorkflowTask
                    {
                        InstanceId = inst.InstanceId, StepOrder = step.StepOrder, StepName = step.StepName, AssignedToId = receiver.UserId,
                        AssignedById = userId, Status = "Pending", AssignedAt = sentAt, DueAt = task.DueAt
                    };
                    db.WorkflowTasks.Add(nt);
                    await db.SaveChangesAsync();
                    History(db, inst.InstanceId, nt.TaskId, "Reassigned", userId, receiver.UserId, comment, sentAt);
                    s.Hold(receiver.UserId);
                    message = $"Reassigned to {receiver.FullName}.";
                    break;
                }

                default:
                    return new(false, "Unknown decision.");
            }

            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return new(true, message);
        }
        catch (DbUpdateConcurrencyException) { return new(false, "Someone else changed this document or task at the same time. Reload and try again."); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql) { return new(false, "Database error: " + sql.Message); }
    }

    /// <summary>Marks the task as read the first time the assigned person opens it.</summary>
    public async Task OpenTaskAsync(int taskId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var task = await db.WorkflowTasks.FirstOrDefaultAsync(t => t.TaskId == taskId);
        if (task is null || task.OpenedAt is not null || task.AssignedToId != userId || task.Status != "Pending") return;
        var now = DateTime.Now;
        task.OpenedAt = now;
        History(db, task.InstanceId, task.TaskId, "Opened", userId, null, null, now);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { /* another tab marked it already */ }
    }

    // ============================================================ Reading

    public async Task<TaskContext?> GetTaskContextAsync(int taskId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var task = await db.WorkflowTasks.AsNoTracking().FirstOrDefaultAsync(t => t.TaskId == taskId);
        if (task is null) return null;
        var inst = await db.WorkflowInstances.AsNoTracking().FirstAsync(i => i.InstanceId == task.InstanceId);
        var kind = inst.DocType.Trim();
        var s = await LoadSubjectAsync(db, kind, inst.DocumentId);
        if (s is null || !await LocationRules.CanViewAsync(db, kind, s.Id, userId)) return null;

        var steps = await db.WorkflowTemplateSteps.AsNoTracking().Where(x => x.TemplateId == inst.TemplateId).OrderBy(x => x.StepOrder).ToListAsync();
        var step = steps.FirstOrDefault(x => x.StepOrder == task.StepOrder) ?? steps[0];
        var next = steps.FirstOrDefault(x => x.StepOrder > task.StepOrder);
        var names = await db.Users.AsNoTracking().Where(u => u.UserId == s.CreatorId || u.UserId == task.AssignedToId)
            .ToDictionaryAsync(u => u.UserId, u => u.FullName);

        var ctx = new TaskContext
        {
            TaskId = task.TaskId, InstanceId = inst.InstanceId, Kind = kind, DocumentId = s.Id, DocNumber = s.Number, DocStatus = s.Status,
            CreatorId = s.CreatorId, CreatorName = names.GetValueOrDefault(s.CreatorId, ""),
            StepName = task.StepName, TaskStatus = task.Status, AssignedToId = task.AssignedToId,
            AssignedToName = names.GetValueOrDefault(task.AssignedToId, ""),
            RequiresSignature = step.RequiresSignature, IsFinal = next is null, NextStepName = next?.StepName,
            IsReturnedToCreator = task.Status == "Pending" && task.AssignedToId == s.CreatorId
                                  && task.StepOrder == steps[0].StepOrder && s.InEditableState,
            MethodLimitWarning = kind == "PO" ? await ProcurementLimits.WarningAsync(db, s.Id) : null
        };

        if (ctx.IsReturnedToCreator)
        {
            ctx.ReturnNote = await db.WorkflowTasks.AsNoTracking()
                .Where(t => t.InstanceId == inst.InstanceId && t.Status == "Returned")
                .OrderByDescending(t => t.TaskId).Select(t => t.Comments).FirstOrDefaultAsync();
        }

        if (task.Status == "Pending" && !ctx.IsReturnedToCreator)
        {
            var exclude = (await SignersThisRoundAsync(db, inst.InstanceId)).Append(task.AssignedToId).ToList();
            if (next is not null) ctx.NextCandidates = await CandidatesAsync(db, next, s, exclude);
            ctx.ReassignCandidates = await CandidatesAsync(db, step, s, exclude);
        }
        return ctx;
    }

    /// <summary>All tasks and history of a document, newest route last.</summary>
    public async Task<DocTrail> GetTrailAsync(string kind, int documentId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var instances = await db.WorkflowInstances.AsNoTracking()
            .Where(i => i.DocType == kind && i.DocumentId == documentId).OrderBy(i => i.InstanceId).ToListAsync();
        var trail = new DocTrail();
        if (instances.Count == 0) return trail;

        var last = instances[^1];
        trail.InstanceStatus = last.Status;
        trail.TemplateName = await db.WorkflowTemplates.AsNoTracking().Where(t => t.TemplateId == last.TemplateId)
            .Select(t => t.TemplateName).FirstOrDefaultAsync();

        var ids = instances.Select(i => i.InstanceId).ToList();
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        string? Name(int? id) => id is int v && users.TryGetValue(v, out var n) ? n : null;

        var tasks = await db.WorkflowTasks.AsNoTracking().Where(t => ids.Contains(t.InstanceId)).OrderBy(t => t.AssignedAt).ThenBy(t => t.TaskId).ToListAsync();
        trail.Tasks = tasks.Select(t => new TrailTask
        {
            TaskId = t.TaskId, InstanceId = t.InstanceId, StepOrder = t.StepOrder, StepName = t.StepName,
            AssignedTo = Name(t.AssignedToId) ?? "", Status = t.Status, AssignedAt = t.AssignedAt, CompletedAt = t.CompletedAt,
            DueAt = t.DueAt, Comments = t.Comments, SignatureImage = t.SignatureImage, SignedAt = t.SignedAt
        }).ToList();

        var history = await db.Set<WorkflowHistory>().AsNoTracking().Where(h => ids.Contains(h.InstanceId))
            .OrderBy(h => h.ActionAt).ThenBy(h => h.HistoryId).ToListAsync();
        trail.Events = history.Select(h => new TrailEvent
        {
            At = h.ActionAt, Action = h.Action, From = Name(h.FromUserId), To = Name(h.ToUserId), Note = h.Note
        }).ToList();
        return trail;
    }
}
