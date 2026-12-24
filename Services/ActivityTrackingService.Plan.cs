using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Activity tracking, step 2 (alter_29): the weekly plan and baseline, the status of a line, notes.
// Still REPORTING ONLY: nothing here changes accounts, budget amounts or documents.

/// <summary>The status of an activity (a budget line). The first six are proposed by the app; a user may choose any of them.</summary>
public enum ActivityStatus
{
    NotPlanned, NotYetStarted, DelayedStart, Started, Ongoing, Delayed, OnHold, Postponed, Completed, PartiallyCompleted, Cancelled
}

/// <summary>How one week of the timeline is drawn for a line.</summary>
public enum WeekCell
{
    Empty,
    /// <summary>Planned, not over yet: outlined.</summary>
    Planned,
    /// <summary>Planned and something happened in it: solid green.</summary>
    DoneOnTime,
    /// <summary>Planned, nothing happened in it but something happened later: solid orange.</summary>
    DoneLate,
    /// <summary>Planned and over, nothing happened since: solid red.</summary>
    Missed,
    /// <summary>Not planned but something happened: hatched.</summary>
    Unplanned,
    /// <summary>In the baseline but no longer in the plan: a faint ghost.</summary>
    Ghost
}

/// <summary>A line of a submitted or reviewed progress report, as the tracker shows it.</summary>
public sealed record ReportEntry(int ReportId, int LineKey, string PeriodKind, DateOnly PeriodStart, DateOnly PeriodEnd, string WriterName,
                                 string Status, decimal? Quantity, string? Narrative, string? StatusAtTime);

/// <summary>A week of the plan as the Plan tab sends it.</summary>
public sealed record PlanWeekInput(DateOnly WeekStart, decimal? Quantity, int? LocationId, string? Note);

/// <summary>A change of status, baseline or progress dates, from the audit log.</summary>
public sealed record StatusHistoryEntry(DateTime At, string Who, string Action, string? OldValue, string? NewValue);

/// <summary>A note as the Notes tab shows it.</summary>
public sealed record NoteView(ActivityNote Note, string WriterName, bool Mine);

public static class ActivityStatuses
{
    public static readonly IReadOnlyList<ActivityStatus> All = Enum.GetValues<ActivityStatus>();

    /// <summary>The statuses a user must give a reason for.</summary>
    public static bool NeedsReason(ActivityStatus s) =>
        s is ActivityStatus.OnHold or ActivityStatus.Postponed or ActivityStatus.Cancelled or ActivityStatus.PartiallyCompleted or ActivityStatus.Completed;

    /// <summary>The activity is over (no more work expected).</summary>
    public static bool IsClosed(ActivityStatus s) =>
        s is ActivityStatus.Completed or ActivityStatus.PartiallyCompleted or ActivityStatus.Cancelled;

    /// <summary>The statuses a follower of a line may set (the others need Edit on the tracker or the follower's supervisor).</summary>
    public static readonly IReadOnlyList<ActivityStatus> FollowerMay =
        [ActivityStatus.Ongoing, ActivityStatus.Delayed, ActivityStatus.OnHold, ActivityStatus.Completed];

    public static ActivityStatus? Parse(string? code) => Enum.TryParse<ActivityStatus>(code?.Trim(), out var s) && Enum.IsDefined(s) ? s : null;

    public static string Label(ActivityStatus s) => s switch
    {
        ActivityStatus.NotPlanned => "Not planned",
        ActivityStatus.NotYetStarted => "Not yet started",
        ActivityStatus.DelayedStart => "Delayed start",
        ActivityStatus.Started => "Started",
        ActivityStatus.Ongoing => "Ongoing",
        ActivityStatus.Delayed => "Delayed",
        ActivityStatus.OnHold => "On hold",
        ActivityStatus.Postponed => "Postponed",
        ActivityStatus.Completed => "Completed",
        ActivityStatus.PartiallyCompleted => "Partially completed",
        _ => "Cancelled"
    };

    public static string LabelAr(ActivityStatus s) => s switch
    {
        ActivityStatus.NotPlanned => "غير مخطط",
        ActivityStatus.NotYetStarted => "لم يبدأ بعد",
        ActivityStatus.DelayedStart => "تأخر في البدء",
        ActivityStatus.Started => "بدأ",
        ActivityStatus.Ongoing => "جارٍ",
        ActivityStatus.Delayed => "متأخر",
        ActivityStatus.OnHold => "معلّق",
        ActivityStatus.Postponed => "مؤجل",
        ActivityStatus.Completed => "مكتمل",
        ActivityStatus.PartiallyCompleted => "مكتمل جزئياً",
        _ => "ملغى"
    };

    /// <summary>The colour class of the status chip (wwwroot/app.css). The chip always shows the text too.</summary>
    public static string Css(ActivityStatus s) => "act-st " + s.ToString().ToLowerInvariant();

    /// <summary>The order of a group's status when its lines are not all closed: the first one found wins.</summary>
    private static readonly ActivityStatus[] Worst =
    [
        ActivityStatus.DelayedStart, ActivityStatus.Delayed, ActivityStatus.OnHold, ActivityStatus.Postponed,
        ActivityStatus.Started, ActivityStatus.Ongoing, ActivityStatus.NotYetStarted, ActivityStatus.NotPlanned
    ];

    /// <summary>
    /// A group's status: Completed when every line is Completed, Partially completed or Cancelled (Cancelled when all are cancelled);
    /// otherwise the worst status of its open lines.
    /// </summary>
    public static ActivityStatus RollUp(IEnumerable<ActivityStatus> children)
    {
        var list = children.ToList();
        if (list.Count == 0) return ActivityStatus.NotPlanned;
        if (list.All(IsClosed)) return list.All(s => s == ActivityStatus.Cancelled) ? ActivityStatus.Cancelled : ActivityStatus.Completed;
        return Worst.First(w => list.Contains(w));
    }

    // ------------------------------------------------------------ weeks (Sunday to Thursday)

    /// <summary>The Sunday that starts the week of the date.</summary>
    public static DateOnly WeekOf(DateOnly d) => d.AddDays(-(int)d.DayOfWeek);

    /// <summary>The week is over: its Thursday is behind us.</summary>
    public static bool Passed(DateOnly weekStart, DateOnly today) => weekStart.AddDays(5) <= today;

    /// <summary>The week starts of a quarter: from the week of its first day to the week of its last day (13 or 14 weeks).</summary>
    public static List<DateOnly> QuarterWeeks(int year, int quarter)
    {
        var first = new DateOnly(year, (quarter - 1) * 3 + 1, 1);
        var last = first.AddMonths(3).AddDays(-1);
        var weeks = new List<DateOnly>();
        for (var w = WeekOf(first); w <= last; w = w.AddDays(7)) weeks.Add(w);
        return weeks;
    }

    /// <summary>Every week start from the week of one date to the week of another.</summary>
    public static IEnumerable<DateOnly> WeeksBetween(DateOnly from, DateOnly to)
    {
        for (var w = WeekOf(from); w <= to; w = w.AddDays(7)) yield return w;
    }

    public static WeekCell Cell(TrackerLine l, DateOnly week, DateOnly today)
    {
        var planned = l.Plan.ContainsKey(week);
        var active = l.ActiveWeeks.Contains(week);
        if (planned)
        {
            if (active) return WeekCell.DoneOnTime;
            if (!Passed(week, today)) return WeekCell.Planned;
            return l.ActiveWeeks.Any(w => w > week && w <= today) ? WeekCell.DoneLate : WeekCell.Missed;
        }
        if (active) return WeekCell.Unplanned;
        return l.Baseline.ContainsKey(week) ? WeekCell.Ghost : WeekCell.Empty;
    }

    // ------------------------------------------------------------ the proposed status

    /// <summary>The share by which progress may lag behind the share of planned weeks passed before the line counts as delayed.</summary>
    public const decimal Tolerance = 0.20m;

    /// <summary>The status the app proposes for a line, and why. A user's choice overrides it.</summary>
    public static (ActivityStatus Status, string Why) Propose(TrackerLine l, DateOnly today)
    {
        if (l.Plan.Count == 0) return (ActivityStatus.NotPlanned, "No week is planned yet.");
        var first = l.Plan.Keys.First();
        var last = l.Plan.Keys.Last();
        if (l.DonePercent is decimal pct) return FromProgress(l, pct, first, last, today);
        // no target reached and no % typed: the money and the documents say how far the line is
        var complete = l.Target is > 0m && l.Achieved >= l.Target;

        if (Passed(last, today) && !complete)
            return (ActivityStatus.Delayed, $"The last planned week ({last:dd MMM yyyy}) is over and the target is not reached.");
        if (l.LateDelivery)
            return (ActivityStatus.Delayed, "A purchase order on this line is past its delivery date and not fully received.");
        if (first > WeekOf(today))
            return l.HasDocuments
                ? (ActivityStatus.Started, $"Documents were made before the first planned week ({first:dd MMM yyyy}).")
                : (ActivityStatus.NotYetStarted, $"The first planned week is {first:dd MMM yyyy}.");
        if (!l.HasProgress)
        {
            if (Passed(first, today) && !l.HasDocBeyondDraft)
                return (ActivityStatus.DelayedStart, $"The first planned week ({first:dd MMM yyyy}) is over with no document beyond draft and no progress reported.");
            if (l.HasDocuments)
                return (ActivityStatus.Started, "Documents were made; no progress is reported yet.");
            return (ActivityStatus.NotYetStarted, "The first planned week is this week; nothing is reported yet.");
        }

        var share = (decimal)l.Plan.Keys.Count(w => Passed(w, today)) / l.Plan.Count;
        var achieved = l.Target is > 0m && l.Achieved is decimal a ? a / l.Target.Value : 0m;
        var done = Math.Max(l.Burn, achieved);
        if (share - done > Tolerance)
            return (ActivityStatus.Delayed, $"{done:P0} done (money used or target achieved) against {share:P0} of the planned weeks over.");
        return complete
            ? (ActivityStatus.Ongoing, "The target is reached. Set Completed when every track of the line is finished.")
            : (ActivityStatus.Ongoing, $"{done:P0} done against {share:P0} of the planned weeks over.");
    }

    /// <summary>
    /// The status from % done (alter_33): 0% → not yet started, or delayed start once the first planned week is over;
    /// 1–99% → ongoing, or delayed past the last planned week or when % done lags more than 20 points behind the share of planned weeks over;
    /// 100% → completed when every track of the template is finished (otherwise ongoing, with the reason).
    /// </summary>
    private static (ActivityStatus Status, string Why) FromProgress(TrackerLine l, decimal pct, DateOnly first, DateOnly last, DateOnly today)
    {
        var done = $"{pct:0.#}% done{(l.DoneUnreviewed ? " (not reviewed yet)" : "")}";
        if (pct >= 100m)
            return CompletedBlocked(l) is { } why ? (ActivityStatus.Ongoing, $"{done}, but: {why}") : (ActivityStatus.Completed, done + ".");
        if (pct <= 0m)
            return Passed(first, today)
                ? (ActivityStatus.DelayedStart, $"{done} and the first planned week ({first:dd MMM yyyy}) is over.")
                : (ActivityStatus.NotYetStarted, $"{done}; the first planned week is {first:dd MMM yyyy}.");
        if (Passed(last, today)) return (ActivityStatus.Delayed, $"{done} and the last planned week ({last:dd MMM yyyy}) is over.");
        var share = (decimal)l.Plan.Keys.Count(w => Passed(w, today)) / l.Plan.Count * 100m;
        if (share - pct > Tolerance * 100m)
            return (ActivityStatus.Delayed, $"{done} against {share:0}% of the planned weeks over (more than {Tolerance * 100m:0} points behind).");
        return (ActivityStatus.Ongoing, $"{done} against {share:0}% of the planned weeks over.");
    }

    /// <summary>
    /// Why the line may not be marked Completed yet, or null when it may: every track its template uses must be finished
    /// (procurement: delivered or paid; payment: paid). Stock and logistics are not tracked yet and do not block.
    /// </summary>
    public static string? CompletedBlocked(TrackerLine l)
    {
        if (l.Template is not { } t) return null;
        if (t.UsesProcurement && l.Stage < TrackStage.Delivered)
            return "The procurement of this line is not finished (nothing delivered yet). Its template uses procurement.";
        if (t.UsesPayment && l.Stage != TrackStage.Paid)
            return "The payment of this line is not finished (not paid). Its template uses payment.";
        return null;
    }
}

public sealed partial class ActivityTrackingService
{
    public const int MaxNoteLength = 2000;
    public const int MaxReasonLength = 500;
    public const int MaxWeekNoteLength = 300;

    /// <summary>The plan, the reports, the weeks with activity, late deliveries and note counts of the project's lines.</summary>
    private static async Task AddPlanAndProgressAsync(ErbDbContext db, int projectId, Dictionary<int, TrackerLine> lines)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);

        var weeks = await db.ActivityWeeks.AsNoTracking().InProject(db, projectId).ToListAsync();
        foreach (var w in weeks)
            if (lines.TryGetValue(w.LineKey, out var line)) (w.IsBaseline ? line.Baseline : line.Plan)[w.WeekStart] = w;

        var reports = await (from l in db.ActivityReportLines.AsNoTracking()
                             join r in db.ActivityReports.AsNoTracking() on l.ReportId equals r.ReportId
                             join u in db.Users on r.WrittenById equals u.UserId
                             where r.ProjectId == projectId && (r.Status == "Submitted" || r.Status == "Reviewed")
                             orderby r.PeriodStart descending
                             select new ReportEntry(r.ReportId, LineKeys.Of(l.BudgetLineId, l.TrackedLineId), r.PeriodKind, r.PeriodStart, r.PeriodEnd,
                                                    u.FullName, r.Status, l.AchievedQuantity, l.Narrative, l.StatusAtTime)).ToListAsync();
        foreach (var r in reports)
        {
            if (!lines.TryGetValue(r.LineKey, out var line)) continue;
            line.Reports.Add(r);
            if (r.Quantity > 0)
                foreach (var w in ActivityStatuses.WeeksBetween(r.PeriodStart, r.PeriodEnd)) line.ActiveWeeks.Add(w);
        }

        // the last review of a report that gives a quantity, per line: a newer typed value replaces the reports, and the other way round
        var reviewed = await (from l in db.ActivityReportLines.AsNoTracking()
                              join r in db.ActivityReports.AsNoTracking() on l.ReportId equals r.ReportId
                              where r.ProjectId == projectId && r.Status == "Reviewed" && l.AchievedQuantity != null && r.ReviewedAt != null
                              group r.ReviewedAt by new { l.BudgetLineId, l.TrackedLineId } into g
                              select new { g.Key.BudgetLineId, g.Key.TrackedLineId, At = g.Max() }).ToListAsync();
        foreach (var x in reviewed)
            if (lines.TryGetValue(LineKeys.Of(x.BudgetLineId, x.TrackedLineId), out var line)) line.ReportsReviewedAt = x.At;

        // documents of every office (only their dates): requests sent on, orders, receipts, vouchers and settlements
        var dates = new List<(int LineId, DateOnly Date)>();
        var purchase = await (from i in db.PurchaseDocumentItems.AsNoTracking()
                              join d in db.PurchaseDocuments on i.DocumentId equals d.DocumentId
                              join b in db.BudgetLines on i.BudgetLineId equals b.BudgetLineId
                              where b.ProjectId == projectId && d.Status != "Draft" && d.Status != "Rejected" && d.Status != "Cancelled"
                              select new { i.BudgetLineId, d.DocDate }).Distinct().ToListAsync();
        dates.AddRange(purchase.Select(x => (x.BudgetLineId, x.DocDate)));
        var receipts = await (from l in db.GoodsReceiptLines.AsNoTracking()
                              join g in db.GoodsReceipts on l.GRId equals g.GRId
                              join i in db.PurchaseDocumentItems on l.ItemId equals i.ItemId
                              join b in db.BudgetLines on i.BudgetLineId equals b.BudgetLineId
                              where b.ProjectId == projectId && g.Status == "Confirmed"
                              select new { i.BudgetLineId, g.ReceiptDate }).Distinct().ToListAsync();
        dates.AddRange(receipts.Select(x => (x.BudgetLineId, x.ReceiptDate)));
        var vouchers = await (from l in db.PaymentVoucherLines.AsNoTracking()
                              join v in db.PaymentVouchers on l.PVId equals v.PVId
                              join b in db.BudgetLines on l.BudgetLineId equals b.BudgetLineId
                              where b.ProjectId == projectId && v.Status != "Draft" && v.Status != "Rejected" && v.Status != "Cancelled"
                              select new { l.BudgetLineId, Date = v.PaymentDate ?? v.PVDate }).Distinct().ToListAsync();
        dates.AddRange(vouchers.Select(x => (x.BudgetLineId, x.Date)));
        var settlements = await (from l in db.AdvanceSettlementLines.AsNoTracking()
                                 join s in db.AdvanceSettlements on l.SettlementId equals s.SettlementId
                                 join b in db.BudgetLines on l.BudgetLineId equals b.BudgetLineId
                                 where b.ProjectId == projectId && s.Status != "Draft" && s.Status != "Rejected" && s.Status != "Cancelled"
                                 select new { l.BudgetLineId, s.SettlementDate }).Distinct().ToListAsync();
        dates.AddRange(settlements.Select(x => (x.BudgetLineId, x.SettlementDate)));
        foreach (var (lineId, date) in dates)
            if (date <= today && lines.TryGetValue(lineId, out var line)) line.ActiveWeeks.Add(ActivityStatuses.WeekOf(date));

        // purchase orders issued and not fully delivered, past their delivery date
        var late = await (from i in db.PurchaseDocumentItems.AsNoTracking()
                          join d in db.PurchaseDocuments on i.DocumentId equals d.DocumentId
                          join b in db.BudgetLines on i.BudgetLineId equals b.BudgetLineId
                          where b.ProjectId == projectId && d.DocType == "PO" && (d.Status == "Issued" || d.Status == "PartiallyDelivered")
                                && d.DeliveryDate != null && d.DeliveryDate < today
                          select i.BudgetLineId).Distinct().ToListAsync();
        foreach (var id in late)
            if (lines.TryGetValue(id, out var line)) line.LateDelivery = true;

        var notes = await db.ActivityNotes.AsNoTracking().Where(n => n.ProjectId == projectId && (n.BudgetLineId != null || n.TrackedLineId != null))
            .GroupBy(n => new { n.BudgetLineId, n.TrackedLineId }).Select(g => new { g.Key.BudgetLineId, g.Key.TrackedLineId, Count = g.Count() }).ToListAsync();
        foreach (var n in notes)
            if (lines.TryGetValue(LineKeys.Of(n.BudgetLineId, n.TrackedLineId), out var line)) line.NoteCount = n.Count;
    }

    /// <summary>
    /// The line (a budget line, or a tracked line that is not switched off; alter_35), when it is in the project and the project has
    /// not ended; otherwise why not.
    /// </summary>
    private static async Task<(LineInfo? Line, Result? Problem)> LineOfAsync(ErbDbContext db, int projectId, int lineId)
    {
        if (await EndedBlockedAsync(db, projectId) is { } ended) return (null, ended);
        var line = await TrackLines.OneAsync(db, projectId, lineId);
        if (line is { IsActive: false }) return (null, Result.Fail("This tracked line was switched off. Switch it on again to change it."));
        return line is null ? (null, Result.Fail(TrackLines.NotInProject)) : (line, null);
    }

    private const string NotYours =
        "Only those who may edit the tracker, the team members who follow this line and their supervisors can change it.";
    private const string FullOnly = "Only a project manager or finance officer (Edit on the tracker) or the supervisor of the line's follower can ";

    /// <summary>
    /// What the user may change on a line: Full with Edit on the tracker or as the supervisor of an active team member who follows it;
    /// Follower as an active team member who follows it (directly or through a group); otherwise None.
    /// </summary>
    private async Task<LineRight> LineRightAsync(ErbDbContext db, int projectId, LineInfo line, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return LineRight.None;   // not on the project team (ProjectScope)
        if (await pages.EditBlockedAsync(userId, AppPages.ActivityTracker) is null) return LineRight.Full;
        var probe = line.Probe();
        var follows = await db.ActivityFollowers.AsNoTracking().Where(f => f.ProjectId == projectId).ToListAsync();
        var followers = follows.Where(f => f.LineKey == line.Key || (f.LineKey == 0 && GroupPath.Of(f).Contains(probe))).Select(f => f.UserId).Distinct().ToList();
        if (followers.Count == 0) return LineRight.None;
        var members = await db.ProjectTeamMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId && m.IsActive && followers.Contains(m.UserId)).ToListAsync();
        if (members.Any(m => m.SupervisorUserId == userId)) return LineRight.Full;
        return members.Any(m => m.UserId == userId) ? LineRight.Follower : LineRight.None;
    }

    private static async Task<ActivityTracking> TrackingRowAsync(ErbDbContext db, int lineId)
    {
        var row = await db.ActivityTrackings.OfLine(lineId).FirstOrDefaultAsync();
        if (row is null) db.ActivityTrackings.Add(row = new ActivityTracking { BudgetLineId = LineKeys.Budget(lineId), TrackedLineId = LineKeys.Tracked(lineId) });
        return row;
    }

    /// <summary>A new week row of a line (its key).</summary>
    private static ActivityWeek WeekOf(int lineId) => new() { BudgetLineId = LineKeys.Budget(lineId), TrackedLineId = LineKeys.Tracked(lineId) };

    /// <summary>The SQL condition parts of a line: exactly one of the two is not null.</summary>
    private static (int? Budget, int? Tracked) Cols(int lineId) => (LineKeys.Budget(lineId), LineKeys.Tracked(lineId));

    private static string Describe(IEnumerable<ActivityWeek> weeks) =>
        string.Join("; ", weeks.OrderBy(w => w.WeekStart).Select(w => w.WeekStart.ToString("yyyy-MM-dd") + (w.PlannedQuantity is decimal q ? $" ({q:0.##})" : "")));

    // ------------------------------------------------------------ plan and baseline

    /// <summary>
    /// Replaces the planned weeks of a line between two week starts with the given ones (the baseline is not touched).
    /// Edit on the tracker, a follower of the line or their supervisor; the project has not ended.
    /// </summary>
    public async Task<Result> SavePlanAsync(int projectId, int lineId, DateOnly from, DateOnly to, IReadOnlyList<PlanWeekInput> weeks, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var (budgetLine, problem) = await LineOfAsync(db, projectId, lineId);
        if (problem is { } stop) return stop;
        if (await LineRightAsync(db, projectId, budgetLine!, userId) == LineRight.None) return Result.Fail(NotYours);
        from = ActivityStatuses.WeekOf(from);
        foreach (var w in weeks)
        {
            if (w.WeekStart.DayOfWeek != DayOfWeek.Sunday || w.WeekStart < from || w.WeekStart > to)
                return Result.Fail("A planned week is outside the weeks shown. Reload the page.");
            if (w.Quantity is < 0m) return Result.Fail("A planned quantity cannot be negative.");
            if (w.Quantity is > 999_999_999_999m) return Result.Fail("A planned quantity is too large.");
            if ((w.Note ?? "").Trim().Length > MaxWeekNoteLength) return Result.Fail($"A week note can have at most {MaxWeekNoteLength} characters.");
        }
        if (weeks.GroupBy(w => w.WeekStart).Any(g => g.Count() > 1)) return Result.Fail("A week is listed twice.");
        var locationIds = weeks.Where(w => w.LocationId is not null).Select(w => w.LocationId!.Value).Distinct().ToList();
        if (locationIds.Count > 0 && await db.Locations.CountAsync(l => locationIds.Contains(l.LocationId)) != locationIds.Count)
            return Result.Fail("A chosen location no longer exists. Reload the page.");

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.ActivityWeeks.OfLine(lineId).Where(w => !w.IsBaseline && w.WeekStart >= from && w.WeekStart <= to).ExecuteDeleteAsync();
        foreach (var w in weeks)
        {
            var week = WeekOf(lineId);
            week.WeekStart = w.WeekStart;
            week.PlannedQuantity = w.Quantity;
            week.LocationId = w.LocationId;
            week.Note = string.IsNullOrWhiteSpace(w.Note) ? null : w.Note.Trim();
            db.ActivityWeeks.Add(week);
        }
        var row = await TrackingRowAsync(db, lineId);
        row.UpdatedAt = DateTime.Now;
        row.UpdatedById = userId;
        var result = await db.TrySaveAsync();
        if (result.Ok) await tx.CommitAsync();
        return result;
    }

    /// <summary>
    /// Copies the current plan of a line as its baseline. Saving it again needs a reason; the old and new baseline and the reason
    /// go to the audit log.
    /// </summary>
    public async Task<Result> SaveBaselineAsync(int projectId, int lineId, string? reason, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var (budgetLine, problem) = await LineOfAsync(db, projectId, lineId);
        if (problem is { } stop) return stop;
        var right = await LineRightAsync(db, projectId, budgetLine!, userId);
        if (right == LineRight.None) return Result.Fail(NotYours);
        var why = (reason ?? "").Trim();
        if (why.Length > MaxReasonLength) return Result.Fail($"The reason can have at most {MaxReasonLength} characters.");

        var all = await db.ActivityWeeks.AsNoTracking().OfLine(lineId).ToListAsync();
        var plan = all.Where(w => !w.IsBaseline).ToList();
        var old = all.Where(w => w.IsBaseline).ToList();
        if (plan.Count == 0) return Result.Fail("Plan at least one week before saving the baseline.");
        var row = await TrackingRowAsync(db, lineId);
        var again = row.BaselineSavedAt is not null;
        if (again && right != LineRight.Full) return Result.Fail(FullOnly + "change a saved baseline.");
        if (again && why.Length == 0) return Result.Fail("The baseline was saved before: give the reason for changing it.");

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.ActivityWeeks.OfLine(lineId).Where(w => w.IsBaseline).ExecuteDeleteAsync();
        foreach (var w in plan)
        {
            var week = WeekOf(lineId);
            week.WeekStart = w.WeekStart;
            week.PlannedQuantity = w.PlannedQuantity;
            week.LocationId = w.LocationId;
            week.Note = w.Note;
            week.IsBaseline = true;
            db.ActivityWeeks.Add(week);
        }
        var now = DateTime.Now;
        row.BaselineSavedAt = now;
        row.UpdatedAt = now;
        row.UpdatedById = userId;
        db.AuditLogs.Add(new AuditLog
        {
            TableName = budgetLine!.AuditTable, RecordId = budgetLine.AuditId, Action = again ? "Rebaseline" : "Baseline",
            OldValue = again ? Describe(old) : null,
            NewValue = Describe(plan) + (why.Length > 0 ? " | Reason: " + why : ""),
            ChangedById = userId, ChangedAt = now
        });
        var result = await db.TrySaveAsync();
        if (result.Ok) await tx.CommitAsync();
        return result;
    }

    // ------------------------------------------------------------ status

    /// <summary>
    /// Sets (status given) or clears (null) a user's status for a line, with the at-risk flag and the actual dates.
    /// On hold, Postponed, Cancelled, Partially completed and Completed need a reason; Completed only when every track
    /// of the line's template is finished. Every change goes to the audit log.
    /// A follower of the line may set Ongoing, Delayed, On hold or Completed, the flag and the dates; Cancelled, Postponed,
    /// Partially completed, going back to the proposed status and changing one of those set by someone else need Full rights.
    /// </summary>
    public async Task<Result> SetStatusAsync(int projectId, int lineId, ActivityStatus? status, string? reason, bool atRisk,
                                             DateOnly? actualStart, DateOnly? actualEnd, int userId)
    {
        LineRight right;
        ActivityStatus? current;
        string savedReason;
        LineInfo info;
        await using (var check = await factory.CreateDbContextAsync())
        {
            var (budgetLine, blocked) = await LineOfAsync(check, projectId, lineId);
            if (blocked is { } stop) return stop;
            info = budgetLine!;
            right = await LineRightAsync(check, projectId, info, userId);
            var saved = await check.ActivityTrackings.AsNoTracking().OfLine(lineId).FirstOrDefaultAsync();
            current = saved is { StatusSetBy: "User" } ? ActivityStatuses.Parse(saved.Status) : null;
            savedReason = saved?.StatusReason ?? "";
        }
        if (right == LineRight.None) return Result.Fail(NotYours);
        if (right == LineRight.Follower && status != current)
        {
            if (status is null) return Result.Fail(FullOnly + "go back to the status proposed by the app.");
            if (!ActivityStatuses.FollowerMay.Contains(status.Value))
                return Result.Fail(FullOnly + $"set \"{ActivityStatuses.Label(status.Value)}\".");
            if (current is { } c && !ActivityStatuses.FollowerMay.Contains(c))
                return Result.Fail(FullOnly + $"change a line that is \"{ActivityStatuses.Label(c)}\".");
        }
        if (right == LineRight.Follower && current is { } kept && !ActivityStatuses.FollowerMay.Contains(kept) && (reason ?? "").Trim() != savedReason)
            return Result.Fail(FullOnly + $"change the reason of \"{ActivityStatuses.Label(kept)}\".");
        var why = (reason ?? "").Trim();
        if (why.Length > MaxReasonLength) return Result.Fail($"The reason can have at most {MaxReasonLength} characters.");
        if (status is { } s && ActivityStatuses.NeedsReason(s) && why.Length == 0)
            return Result.Fail($"Give the reason for \"{ActivityStatuses.Label(s)}\".");
        if (actualStart is DateOnly a && actualEnd is DateOnly e && e < a) return Result.Fail("The actual end cannot be before the actual start.");
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (actualStart > today || actualEnd > today) return Result.Fail("The actual dates cannot be in the future.");

        if (status == ActivityStatus.Completed)
        {
            // the stages and the template as the tracker sees them
            var data = await LoadAsync(projectId, userId);
            var line = data?.Lines.FirstOrDefault(l => l.LineKey == lineId);
            if (line is not null && ActivityStatuses.CompletedBlocked(line) is { } blocked) return Result.Fail(blocked);
        }

        await using var db = await factory.CreateDbContextAsync();
        if ((await LineOfAsync(db, projectId, lineId)).Problem is { } problem) return problem;
        var row = await TrackingRowAsync(db, lineId);
        string Show(ActivityTracking t) =>
            (t.StatusSetBy == "User" && t.Status is { } st ? ActivityStatuses.Label(ActivityStatuses.Parse(st) ?? ActivityStatus.NotPlanned) + " (set by a user)" : "Proposed by the app")
            + (t.AtRisk ? "; at risk" : "")
            + (t.ActualStart is DateOnly s1 ? $"; started {s1:yyyy-MM-dd}" : "")
            + (t.ActualEnd is DateOnly e1 ? $"; ended {e1:yyyy-MM-dd}" : "");
        var before = Show(row);

        var now = DateTime.Now;
        var statusChanged = (status?.ToString()) != (row.StatusSetBy == "User" ? row.Status : null) || (status is not null && why != (row.StatusReason ?? ""));
        if (statusChanged)
        {
            row.Status = status?.ToString();
            row.StatusSetBy = status is null ? "System" : "User";
            row.StatusReason = status is null || why.Length == 0 ? null : why;
            row.StatusSetById = userId;
            row.StatusSetAt = now;
        }
        row.AtRisk = atRisk;
        row.ActualStart = actualStart;
        row.ActualEnd = actualEnd;
        var after = Show(row);
        if (before == after && !statusChanged) return Result.Success();
        row.UpdatedAt = now;
        row.UpdatedById = userId;
        db.AuditLogs.Add(new AuditLog
        {
            TableName = info.AuditTable, RecordId = info.AuditId, Action = "Status",
            OldValue = before, NewValue = after + (status is not null && why.Length > 0 ? " | Reason: " + why : ""),
            ChangedById = userId, ChangedAt = now
        });
        return await db.TrySaveAsync();
    }

    // ------------------------------------------------------------ progress typed on a line (alter_33)

    private const string ProgressScriptMissing = "The database needs ngo_procurement_alter_33_progress_voice.sql before progress can be typed on a line.";

    private static string ShowProgress(decimal? percent, decimal? quantity, bool reviewed) =>
        (quantity is decimal q ? $"achieved {q:0.##}" : percent is decimal p ? $"{p:0.#}% done" : "no progress typed")
        + (quantity is null && percent is null ? "" : reviewed ? " (reviewed)" : " (not reviewed)");

    /// <summary>
    /// Saves the progress of a line: the achieved quantity so far on a line with a target, a % (0 to 100) on a line without one;
    /// both empty clears it. A follower's value waits for their supervisor or a project manager ("not reviewed"); a value typed by
    /// someone with Full rights (Edit on the tracker, or the supervisor of a follower) counts as reviewed. Goes to the audit log.
    /// </summary>
    public async Task<Result> SaveProgressAsync(int projectId, int lineId, decimal? quantity, decimal? percent, int userId)
    {
        if (!schema.ProgressReady) return Result.Fail(ProgressScriptMissing);
        await using var db = await factory.CreateDbContextAsync();
        var (budgetLine, problem) = await LineOfAsync(db, projectId, lineId);
        if (problem is { } stop) return stop;
        var right = await LineRightAsync(db, projectId, budgetLine!, userId);
        if (right == LineRight.None) return Result.Fail(NotYours);
        if (await EffectiveTargetAsync(db, budgetLine!) is > 0m)
        {
            if (percent is not null) return Result.Fail("This line has a target: type the quantity achieved so far, not a %.");
            if (quantity is < 0m) return Result.Fail("The quantity achieved cannot be negative.");
            if (quantity is > 999_999_999_999m) return Result.Fail("The quantity achieved is too large.");
            quantity = quantity is decimal q ? Math.Round(q, 2) : null;
        }
        else
        {
            if (quantity is not null) return Result.Fail("This line has no target: type the % done (0 to 100).");
            if (percent is < 0m or > 100m) return Result.Fail("The % done must be between 0 and 100.");
            percent = percent is decimal p ? Math.Round(p, 2) : null;
        }

        var (cb, ct) = Cols(lineId);
        var old = (await db.Database.SqlQuery<LineProgress>($"""
            SELECT ISNULL(BudgetLineId, -TrackedLineId) AS LineKey, ProgressPercent AS [Percent], EnteredAchievedQuantity AS Quantity, ProgressEnteredById AS EnteredById,
                   CAST(NULL AS NVARCHAR(100)) AS EnteredBy, ProgressEnteredAt AS EnteredAt, ProgressReviewed AS Reviewed,
                   CAST(NULL AS NVARCHAR(100)) AS ReviewedBy, ProgressReviewedAt AS ReviewedAt
            FROM dbo.ActivityTracking WHERE BudgetLineId = {cb} OR TrackedLineId = {ct}
            """).ToListAsync()).FirstOrDefault();
        if (old is not null && old.Percent == percent && old.Quantity == quantity) return Result.Success();

        var now = DateTime.Now;
        var cleared = quantity is null && percent is null;
        var reviewed = !cleared && right == LineRight.Full;
        await using var tx = await db.Database.BeginTransactionAsync();
        var row = await TrackingRowAsync(db, lineId);
        row.UpdatedAt = now;
        row.UpdatedById = userId;
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        int? by = cleared ? null : userId;
        DateTime? at = cleared ? null : now;
        int? reviewer = reviewed ? userId : null;
        DateTime? reviewedAt = reviewed ? now : null;
        await db.Database.ExecuteSqlAsync($"""
            UPDATE dbo.ActivityTracking
            SET ProgressPercent = {percent}, EnteredAchievedQuantity = {quantity}, ProgressEnteredById = {by}, ProgressEnteredAt = {at},
                ProgressReviewed = {reviewed}, ProgressReviewedById = {reviewer}, ProgressReviewedAt = {reviewedAt}
            WHERE BudgetLineId = {cb} OR TrackedLineId = {ct}
            """);
        db.AuditLogs.Add(new AuditLog
        {
            TableName = budgetLine!.AuditTable, RecordId = budgetLine.AuditId, Action = "Progress",
            OldValue = old is null || (old.Percent is null && old.Quantity is null) ? null : ShowProgress(old.Percent, old.Quantity, old.Reviewed),
            NewValue = ShowProgress(percent, quantity, reviewed), ChangedById = userId, ChangedAt = now
        });
        var result = await db.TrySaveAsync();
        if (result.Ok) await tx.CommitAsync();
        return result;
    }

    // ------------------------------------------------------------ tracking target (alter_34)

    /// <summary>
    /// The line's effective target: a budget line's tracking target when one is set, otherwise its budget quantity;
    /// a tracked line's own target (alter_35).
    /// </summary>
    private async Task<decimal?> EffectiveTargetAsync(ErbDbContext db, LineInfo line)
    {
        if (line.IsTracked || !schema.AccessReady) return line.BaseQuantity;
        try
        {
            var target = (await db.Database.SqlQuery<decimal?>($"""
                SELECT TrackingTarget AS Value FROM dbo.ActivityTracking WHERE BudgetLineId = {line.BudgetLineId}
                """).ToListAsync()).FirstOrDefault();
            return target ?? line.BaseQuantity;
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 207 or 208) { return line.BaseQuantity; }
    }

    /// <summary>
    /// Sets the tracking target of a line (empty: back to the budget quantity). Full rights only (Edit on the tracker, or the
    /// supervisor of a follower). It is saved in ActivityTracking.TrackingTarget; the budget line, its quantity and its money are
    /// never changed. Goes to the audit log.
    /// </summary>
    public async Task<Result> SaveTargetAsync(int projectId, int lineId, decimal? target, int userId)
    {
        if (!schema.AccessReady) return Result.Fail("The database needs ngo_procurement_alter_34_project_access_target.sql before a tracking target can be set.");
        if (target is <= 0m) return Result.Fail("The target must be greater than zero (leave it empty to use the budget quantity).");
        if (target is > 999_999_999_999m) return Result.Fail("The target is too large.");
        target = target is decimal v ? Math.Round(v, 2) : null;
        await using var db = await factory.CreateDbContextAsync();
        var (budgetLine, problem) = await LineOfAsync(db, projectId, lineId);
        if (problem is { } stop) return stop;
        if (await LineRightAsync(db, projectId, budgetLine!, userId) != LineRight.Full) return Result.Fail(FullOnly + "change the target of a line.");
        if (budgetLine!.IsTracked) return await SaveTrackedTargetAsync(db, budgetLine, target, userId);
        if (target == budgetLine.BaseQuantity) target = null;   // the same as the budget: follow the budget

        var old = (await db.Database.SqlQuery<decimal?>($"SELECT TrackingTarget AS Value FROM dbo.ActivityTracking WHERE BudgetLineId = {lineId}").ToListAsync()).FirstOrDefault();
        if (old == target) return Result.Success();
        var now = DateTime.Now;
        await using var tx = await db.Database.BeginTransactionAsync();
        var row = await TrackingRowAsync(db, lineId);
        row.UpdatedAt = now;
        row.UpdatedById = userId;
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        await db.Database.ExecuteSqlAsync($"UPDATE dbo.ActivityTracking SET TrackingTarget = {target} WHERE BudgetLineId = {lineId}");
        string Show(decimal? x) => x is decimal d ? $"target {d:0.##}" : $"target = budget quantity ({budgetLine.BaseQuantity?.ToString("0.##") ?? "none"})";
        db.AuditLogs.Add(new AuditLog
        {
            TableName = "ActivityTracking", RecordId = lineId, Action = "Target",
            OldValue = Show(old), NewValue = Show(target), ChangedById = userId, ChangedAt = now
        });
        var result = await db.TrySaveAsync();
        if (result.Ok) await tx.CommitAsync();
        return result;
    }

    /// <summary>The target of a tracked line is its own (ProjectTrackedLines.TargetQuantity); empty = no target. Goes to the audit log.</summary>
    private static async Task<Result> SaveTrackedTargetAsync(ErbDbContext db, LineInfo line, decimal? target, int userId)
    {
        var row = await db.ProjectTrackedLines.FirstAsync(p => p.TrackedLineId == line.TrackedLineId);
        if (row.TargetQuantity == target) return Result.Success();
        var now = DateTime.Now;
        db.AuditLogs.Add(new AuditLog
        {
            TableName = line.AuditTable, RecordId = line.AuditId, Action = "Target",
            OldValue = row.TargetQuantity is decimal o ? $"target {o:0.##}" : "no target", NewValue = target is decimal n ? $"target {n:0.##}" : "no target",
            ChangedById = userId, ChangedAt = now
        });
        row.TargetQuantity = target;
        row.UpdatedById = userId;
        row.UpdatedAt = now;
        return await db.TrySaveAsync();
    }

    /// <summary>
    /// Confirms the progress a follower typed on a line: the supervisor of one of the line's followers or someone with Edit on the tracker.
    /// Goes to the audit log.
    /// </summary>
    public async Task<Result> ReviewProgressAsync(int projectId, int lineId, int userId)
    {
        if (!schema.ProgressReady) return Result.Fail(ProgressScriptMissing);
        await using var db = await factory.CreateDbContextAsync();
        var (budgetLine, problem) = await LineOfAsync(db, projectId, lineId);
        if (problem is { } stop) return stop;
        if (await LineRightAsync(db, projectId, budgetLine!, userId) != LineRight.Full) return Result.Fail(FullOnly + "confirm the progress of a line.");
        var now = DateTime.Now;
        var (cb, ct) = Cols(lineId);
        await using var tx = await db.Database.BeginTransactionAsync();
        var changed = await db.Database.ExecuteSqlAsync($"""
            UPDATE dbo.ActivityTracking SET ProgressReviewed = 1, ProgressReviewedById = {userId}, ProgressReviewedAt = {now}
            WHERE (BudgetLineId = {cb} OR TrackedLineId = {ct}) AND ProgressReviewed = 0 AND (ProgressPercent IS NOT NULL OR EnteredAchievedQuantity IS NOT NULL)
            """);
        if (changed == 0) return Result.Fail("There is no progress waiting for review on this line any more. Reload the page.");
        var p = (await db.Database.SqlQuery<LineProgress>($"""
            SELECT ISNULL(BudgetLineId, -TrackedLineId) AS LineKey, ProgressPercent AS [Percent], EnteredAchievedQuantity AS Quantity, ProgressEnteredById AS EnteredById,
                   CAST(NULL AS NVARCHAR(100)) AS EnteredBy, ProgressEnteredAt AS EnteredAt, ProgressReviewed AS Reviewed,
                   CAST(NULL AS NVARCHAR(100)) AS ReviewedBy, ProgressReviewedAt AS ReviewedAt
            FROM dbo.ActivityTracking WHERE BudgetLineId = {cb} OR TrackedLineId = {ct}
            """).ToListAsync()).First();
        db.AuditLogs.Add(new AuditLog
        {
            TableName = budgetLine!.AuditTable, RecordId = budgetLine.AuditId, Action = "Progress reviewed",
            OldValue = ShowProgress(p.Percent, p.Quantity, false), NewValue = ShowProgress(p.Percent, p.Quantity, true), ChangedById = userId, ChangedAt = now
        });
        var result = await db.TrySaveAsync();
        if (result.Ok) await tx.CommitAsync();
        return result;
    }

    /// <summary>The status, baseline and progress changes of a line, newest first (the audit log).</summary>
    public async Task<List<StatusHistoryEntry>> GetHistoryAsync(int lineId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var projectId = await TrackLines.ProjectOfAsync(db, lineId);
        if (projectId is not int pid || !await scope.CanSeeAsync(userId, pid)) return new();
        var table = lineId > 0 ? "ActivityTracking" : TrackLines.AuditTable;
        var record = Math.Abs(lineId);
        return await (from a in db.AuditLogs.AsNoTracking()
                      join u in db.Users on a.ChangedById equals u.UserId into users
                      from u in users.DefaultIfEmpty()
                      where a.TableName == table && a.RecordId == record
                      orderby a.ChangedAt descending, a.AuditId descending
                      select new StatusHistoryEntry(a.ChangedAt, u == null ? "?" : u.FullName, a.Action, a.OldValue, a.NewValue)).Take(100).ToListAsync();
    }

    // ------------------------------------------------------------ notes

    /// <summary>The notes on a line (lineId) or a group (path), newest first.</summary>
    public async Task<List<NoteView>> GetNotesAsync(int projectId, int? lineId, GroupPath? group, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return new();
        await using var db = await factory.CreateDbContextAsync();
        var q = db.ActivityNotes.AsNoTracking().Where(n => n.ProjectId == projectId);
        if (lineId is int id) q = q.OfLine(id);
        else if (group is { } g) q = q.Where(n => n.BudgetLineId == null && n.TrackedLineId == null && n.BudgetGroup == g.G1 && n.BudgetGroup2 == g.G2 && n.BudgetGroup3 == g.G3);
        else return new();
        return await (from n in q
                      join u in db.Users on n.WrittenById equals u.UserId
                      orderby n.WrittenAt descending, n.NoteId descending
                      select new NoteView(n, u.FullName, n.WrittenById == userId)).ToListAsync();
    }

    /// <summary>Adds a note on a line or a group. Any active member of the project team may, and whoever may edit the tracker.</summary>
    public async Task<Result> AddNoteAsync(int projectId, int? lineId, GroupPath? group, string body, int userId)
    {
        var text = (body ?? "").Trim();
        if (text.Length == 0) return Result.Fail("Write the note first.");
        if (text.Length > MaxNoteLength) return Result.Fail($"A note can have at most {MaxNoteLength} characters.");
        await using var db = await factory.CreateDbContextAsync();
        if (await NoteBlockedAsync(db, projectId, userId) is { } blocked) return blocked;
        var note = new ActivityNote { ProjectId = projectId, Body = text, WrittenById = userId };
        if (lineId is int id)
        {
            if (await TrackLines.OneAsync(db, projectId, id) is null) return Result.Fail(TrackLines.NotInProject);
            note.BudgetLineId = LineKeys.Budget(id);
            note.TrackedLineId = LineKeys.Tracked(id);
        }
        else if (group is { } g && g.G1.Length + g.G2.Length + g.G3.Length > 0)
        {
            note.BudgetGroup = Clip(g.G1);
            note.BudgetGroup2 = Clip(g.G2);
            note.BudgetGroup3 = Clip(g.G3);
        }
        else return Result.Fail("Choose the line or the group of the note.");
        db.ActivityNotes.Add(note);
        return await db.TrySaveAsync();
    }

    /// <summary>Changes a note. Only its writer may, while the project has not ended.</summary>
    public async Task<Result> EditNoteAsync(int noteId, string body, byte[] rowVersion, int userId)
    {
        var text = (body ?? "").Trim();
        if (text.Length == 0) return Result.Fail("A note cannot be empty.");
        if (text.Length > MaxNoteLength) return Result.Fail($"A note can have at most {MaxNoteLength} characters.");
        await using var db = await factory.CreateDbContextAsync();
        var note = await db.ActivityNotes.FirstOrDefaultAsync(n => n.NoteId == noteId);
        if (note is null) return Result.Fail("This note no longer exists. Reload the page.");
        if (note.WrittenById != userId) return Result.Fail("Only the person who wrote a note can change it.");
        if (await scope.BlockedAsync(userId, note.ProjectId) is { } noAccess) return noAccess;
        if (await EndedBlockedAsync(db, note.ProjectId) is { } ended) return ended;
        db.Entry(note).Property(n => n.RowVersion).OriginalValue = rowVersion;
        note.Body = text;
        note.EditedAt = DateTime.Now;
        return await db.TrySaveAsync();
    }

    private async Task<Result?> NoteBlockedAsync(ErbDbContext db, int projectId, int userId)
    {
        if (await EndedBlockedAsync(db, projectId) is { } ended) return ended;
        if (await scope.BlockedAsync(userId, projectId) is { } noAccess) return noAccess;
        if (await db.ProjectTeamMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == userId && m.IsActive)) return null;
        return await pages.EditBlockedAsync(userId, AppPages.ActivityTracker) is null
            ? null
            : Result.Fail("Only members of the project team (and those who may edit the tracker) can write notes.");
    }
}
