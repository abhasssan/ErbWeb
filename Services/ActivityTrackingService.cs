using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Activity tracking, step 1: a read-only tracker of each project's budget lines (alter_28).
// It is for REPORTING ONLY. It reads the budget lines and the documents on them and never changes accounts,
// budget amounts or documents. What it saves is its own: the template of a line, the project team and who follows what.

/// <summary>How far the requests, orders, receipts and payments on a budget line got (the view vActivityProcurement).</summary>
public enum TrackStage { None, PrDraft, PrInApproval, PrApproved, PoIssued, PartlyDelivered, Delivered, PaymentInProcess, Paid }

public static class TrackStages
{
    public static readonly IReadOnlyList<TrackStage> All = Enum.GetValues<TrackStage>();

    public static TrackStage Parse(string? code) => Enum.TryParse<TrackStage>(code?.Trim(), out var s) ? s : TrackStage.None;

    public static string Label(TrackStage s) => s switch
    {
        TrackStage.PrDraft => "PR draft",
        TrackStage.PrInApproval => "PR in approval",
        TrackStage.PrApproved => "PR approved",
        TrackStage.PoIssued => "PO issued",
        TrackStage.PartlyDelivered => "Partly delivered",
        TrackStage.Delivered => "Delivered",
        TrackStage.PaymentInProcess => "Payment in process",
        TrackStage.Paid => "Paid",
        _ => "Not started"
    };

    public static string LabelAr(TrackStage s) => s switch
    {
        TrackStage.PrDraft => "طلب شراء - مسودة",
        TrackStage.PrInApproval => "طلب شراء قيد الاعتماد",
        TrackStage.PrApproved => "طلب شراء معتمد",
        TrackStage.PoIssued => "أمر شراء صادر",
        TrackStage.PartlyDelivered => "استلام جزئي",
        TrackStage.Delivered => "تم الاستلام",
        TrackStage.PaymentInProcess => "الدفع قيد الإجراء",
        TrackStage.Paid => "مدفوع",
        _ => "لم يبدأ"
    };

    /// <summary>The colour class of the stage chip (wwwroot/app.css): grey, yellow for requests, blue for orders and delivery, orange, green.</summary>
    public static string Css(TrackStage s) => s switch
    {
        TrackStage.PrDraft or TrackStage.PrInApproval or TrackStage.PrApproved => "trk-st pr",
        TrackStage.PoIssued or TrackStage.PartlyDelivered or TrackStage.Delivered => "trk-st po",
        TrackStage.PaymentInProcess => "trk-st pay",
        TrackStage.Paid => "trk-st paid",
        _ => "trk-st none"
    };
}

/// <summary>A budget group followed: its levels down to the one followed, "" below it (and "" for an empty level above it).</summary>
public sealed record GroupPath(string G1, string G2, string G3)
{
    /// <summary>The group level the path points to (1, 2 or 3).</summary>
    public int Level => G3.Length > 0 ? 3 : G2.Length > 0 ? 2 : 1;

    public string Key => $"{G1}\u001f{G2}\u001f{G3}".ToUpperInvariant();

    /// <summary>True when the line sits in this group (or below it).</summary>
    public bool Contains(TrackerLine line) =>
        Same(line.G1, G1) && (Level < 2 || Same(line.G2, G2)) && (Level < 3 || Same(line.G3, G3));

    /// <summary>True when the other group is this one or lies under it.</summary>
    public bool Covers(GroupPath other) =>
        other.Level >= Level && Same(other.G1, G1) && (Level < 2 || Same(other.G2, G2)) && (Level < 3 || Same(other.G3, G3));

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public static GroupPath Of(ActivityFollower f) => new(f.BudgetGroup.Trim(), f.BudgetGroup2.Trim(), f.BudgetGroup3.Trim());
}

/// <summary>One document on a budget line, as the signed-in user may see it.</summary>
public sealed record TrackerDoc(string Kind, int Id, string Number, DateOnly Date, string Status, decimal? Amount, string Href);

/// <summary>Someone who follows a line, directly or through a group.</summary>
public sealed record FollowerRef(int UserId, string Name, string? Through);

/// <summary>A project team member offered as a follower.</summary>
public sealed record TeamOption(int UserId, string Name, string? TeamRole);

/// <summary>Approved, committed and spent in one currency.</summary>
public sealed class TrackerMoney
{
    public decimal Approved;
    public decimal Committed;
    public decimal Spent;
    public decimal Used => Committed + Spent;
    /// <summary>(Committed + Spent) / Approved; 0 when nothing is approved.</summary>
    public decimal Burn => Approved == 0 ? 0 : Used / Approved;
}

public sealed class TrackerLine
{
    /// <summary>The line key (alter_35, see <see cref="LineKeys"/>): the budget line id, or minus the tracked line id.</summary>
    public int LineKey { get; init; }
    /// <summary>A tracked line: no budget line of its own (no money, no documents, no procurement stage).</summary>
    public bool IsTracked => LineKey < 0;
    public int? TrackedLineId => LineKeys.Tracked(LineKey);
    /// <summary>The budget line of a budget line (null for a tracked line).</summary>
    public int? OwnBudgetLineId => LineKeys.Budget(LineKey);
    /// <summary>A tracked line's budget line, for reference: its money is shown read only and never added up again.</summary>
    public int? LinkedBudgetLineId { get; init; }
    public string? LinkedCode { get; init; }
    public decimal LinkedApproved { get; init; }
    public decimal LinkedCommitted { get; init; }
    public decimal LinkedSpent { get; init; }
    public string LinkedCurrency { get; init; } = "";
    /// <summary>A tracked line's note.</summary>
    public string? Note { get; init; }
    public string Code { get; init; } = "";
    public string Description { get; init; } = "";
    public string SubActivity { get; init; } = "";
    public string G1 { get; init; } = "";
    public string G2 { get; init; } = "";
    public string G3 { get; init; } = "";
    /// <summary>The budget line's unit quantity (read only here: tracking never changes the budget).</summary>
    public decimal? BudgetQuantity { get; init; }
    /// <summary>The target set for tracking (ActivityTracking.TrackingTarget, alter_34); null = the budget quantity.</summary>
    public decimal? TrackingTarget { get; set; }
    /// <summary>The effective target: the tracking target when one is set, otherwise the budget quantity.</summary>
    public decimal? Target => TrackingTarget ?? BudgetQuantity;
    /// <summary>A tracking target is set and is not the budget quantity.</summary>
    public bool TargetDiffers => !IsTracked && TrackingTarget is decimal t && t != BudgetQuantity;
    public string? Unit { get; init; }
    public decimal Approved { get; init; }
    public decimal Committed { get; init; }
    public decimal Spent { get; init; }
    public string Currency { get; init; } = "";
    public TrackingTemplate? Template { get; set; }
    public vActivityProcurement Proc { get; init; } = new();
    public TrackStage Stage => TrackStages.Parse(Proc.FurthestStage);
    public List<FollowerRef> Followers { get; } = new();
    public List<TrackerDoc> Docs { get; } = new();

    // step 2 (alter_29): plan, status, progress
    /// <summary>The tracking row of the line (null when nothing was ever set on it).</summary>
    public ActivityTracking? Tracking { get; set; }
    /// <summary>The current plan, by week start.</summary>
    public SortedDictionary<DateOnly, ActivityWeek> Plan { get; } = new();
    /// <summary>The saved baseline, by week start.</summary>
    public SortedDictionary<DateOnly, ActivityWeek> Baseline { get; } = new();
    /// <summary>Submitted and reviewed report lines on this line, newest first.</summary>
    public List<ReportEntry> Reports { get; } = new();
    /// <summary>The weeks something happened on the line: a document of any office, or progress in a submitted or reviewed report.</summary>
    public HashSet<DateOnly> ActiveWeeks { get; } = new();
    /// <summary>A purchase order on the line is past its delivery date and the line is not fully received.</summary>
    public bool LateDelivery { get; set; }
    public int NoteCount { get; set; }
    public ActivityStatus Proposed { get; set; } = ActivityStatus.NotPlanned;
    public string ProposedWhy { get; set; } = "";
    /// <summary>The status a user chose; it stays until cleared.</summary>
    public ActivityStatus? Override => Tracking is { StatusSetBy: "User" } t ? ActivityStatuses.Parse(t.Status) : null;
    public ActivityStatus Status => Override ?? Proposed;

    // alter_33: progress typed on the line
    /// <summary>The progress typed on the line (null when nobody typed any, or alter_33 was not run).</summary>
    public LineProgress? Entered { get; set; }
    /// <summary>When the newest reviewed progress report that gives a quantity on this line was reviewed.</summary>
    public DateTime? ReportsReviewedAt { get; set; }
    /// <summary>The line has a numeric target (its unit quantity).</summary>
    public bool HasTarget => Target is > 0m;
    /// <summary>The achieved quantity of the reviewed progress reports, added together.</summary>
    public decimal? ReportedAchieved => Tracking?.AchievedQuantity;
    /// <summary>
    /// The typed quantity counts when it is newer than the last review of a report with a quantity (or there is none);
    /// otherwise the reviewed reports count. Each new value, typed or reviewed, replaces the other.
    /// </summary>
    private bool TypedWins => Entered is { Quantity: not null, EnteredAt: DateTime at } && (ReportedAchieved is null || ReportsReviewedAt is null || at >= ReportsReviewedAt);
    /// <summary>The quantity achieved so far: the newer of the reviewed reports and the typed value.</summary>
    public decimal? Achieved => TypedWins ? Entered!.Quantity : ReportedAchieved;
    /// <summary>
    /// % done (0 to 100): achieved against the target on a line with a target, the typed % on a line without one; null when nothing
    /// says how far the line is (the status then falls back on the money and the documents).
    /// </summary>
    public decimal? DonePercent =>
        HasTarget && Achieved is decimal a ? Math.Min(100m, Math.Round(a / Target!.Value * 100m, 1))
        : Entered?.Percent is decimal p ? Math.Clamp(p, 0m, 100m) : null;
    /// <summary>Where <see cref="DonePercent"/> comes from: "typed" (by a user, see Entered) or "reports"; null when there is none.</summary>
    public string? DoneSource => DonePercent is null ? null : HasTarget && Achieved is not null ? (TypedWins ? "typed" : "reports") : "typed";
    /// <summary>The % comes from a typed value that the follower's supervisor or a project manager has not confirmed yet.</summary>
    public bool DoneUnreviewed => DoneSource == "typed" && Entered is { Reviewed: false };
    /// <summary>At risk: the flag a user set (step 2), or an open High or Critical issue on the line (step 3).</summary>
    public bool AtRisk => UserAtRisk || SeriousIssue;
    public bool UserAtRisk => Tracking?.AtRisk == true;
    /// <summary>Open issues on the line (alter_30).</summary>
    public int OpenIssues { get; set; }
    public bool SeriousIssue { get; set; }
    public bool CriticalIssue { get; set; }
    /// <summary>Progress was reported: reviewed achievement, or a quantity in a submitted report.</summary>
    public bool HasProgress => Achieved > 0 || Reports.Any(r => r.Quantity > 0);
    /// <summary>A document went beyond draft: a request sent for approval or further, a voucher or a settlement.</summary>
    public bool HasDocBeyondDraft => Stage > TrackStage.PrDraft || Proc.PvCount + Proc.SettlementCount > 0;

    public string Title => Description.Length > 0 ? Description : SubActivity.Length > 0 ? SubActivity : Code;
    public decimal Burn => Approved == 0 ? 0 : (Committed + Spent) / Approved;
    public bool HasDocuments => Proc.PrCount + Proc.PoCount + Proc.GrCount + Proc.PvCount + Proc.SettlementCount > 0;
    /// <summary>Documents were made on the line but nobody has said what kind of follow-up it needs.</summary>
    public bool TemplateMissing => Template is null && HasDocuments;
    /// <summary>The template uses neither procurement nor payment and nothing was bought or paid: the stage does not apply.</summary>
    public bool StageNotApplicable => IsTracked || Template is { UsesProcurement: false, UsesPayment: false } && !HasDocuments;

    /// <summary>One line under the stage chip, e.g. "PO-2026-0088 · 2 PRs, 1 PO".</summary>
    public string Detail
    {
        get
        {
            var kinds = Stage switch
            {
                TrackStage.Paid or TrackStage.PaymentInProcess => new[] { "PV", "SE" },
                TrackStage.Delivered or TrackStage.PartlyDelivered => new[] { "GR" },
                TrackStage.PoIssued => new[] { "PO", "PR" },
                TrackStage.None => Array.Empty<string>(),
                _ => new[] { "PR" }
            };
            var latest = Docs.Where(d => kinds.Contains(d.Kind)).OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).FirstOrDefault()?.Number;
            var counts = new List<string>();
            void Add(int n, string one) { if (n > 0) counts.Add($"{n} {one}{(n == 1 ? "" : "s")}"); }
            Add(Proc.PrCount, "PR"); Add(Proc.PoCount, "PO"); Add(Proc.GrCount, "receipt"); Add(Proc.PvCount, "PV"); Add(Proc.SettlementCount, "settlement");
            var text = string.Join(", ", counts);
            return latest is null ? text : text.Length == 0 ? latest : $"{latest} · {text}";
        }
    }
}

/// <summary>Progress typed on a line (alter_33): a % on a line without a target, the achieved quantity on one with a target.</summary>
public sealed class LineProgress
{
    /// <summary>The line key (budget line id, or minus the tracked line id).</summary>
    public int LineKey { get; set; }
    public decimal? Percent { get; set; }
    public decimal? Quantity { get; set; }
    public int? EnteredById { get; set; }
    public string? EnteredBy { get; set; }
    public DateTime? EnteredAt { get; set; }
    public bool Reviewed { get; set; }
    public string? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

/// <summary>A budget group of the tree: Output (group level 1) > Activity (level 2) > Sub-activity (level 3). Empty levels are skipped.</summary>
public sealed class TrackerNode
{
    /// <summary>0 for the root; otherwise the group level (1, 2 or 3) of <see cref="Path"/>.</summary>
    public int Level { get; init; }
    public string Title { get; init; } = "";
    public GroupPath Path { get; init; } = new("", "", "");
    public string Key => Path.Key;
    public List<TrackerNode> Children { get; } = new();
    public List<TrackerLine> Lines { get; } = new();
    /// <summary>The people who follow this group itself.</summary>
    public List<FollowerRef> Followers { get; } = new();

    public Dictionary<string, TrackerMoney> Totals { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<TrackStage, int> Stages { get; } = new();
    /// <summary>Lines per status, and the share of each status weighted by the approved budget (by line count when the currencies are mixed).</summary>
    public Dictionary<ActivityStatus, int> Statuses { get; } = new();
    public Dictionary<ActivityStatus, decimal> StatusShare { get; } = new();
    public ActivityStatus Status { get; private set; } = ActivityStatus.NotPlanned;
    public int LineCount { get; private set; }
    public int NoTemplate { get; private set; }
    /// <summary>% done of the group: the average of its lines' % done, weighted by their approved budget (by line; lines that say nothing are left out).</summary>
    public decimal? DonePercent { get; private set; }
    /// <summary>The lines that give the group's % done (its budget lines; its tracked lines only when it has no budget line).</summary>
    public int Measured { get; private set; }
    /// <summary>The lines the % done is taken from: the budget lines, or every line of a group with tracked lines only.</summary>
    public int DoneBase { get; private set; }
    /// <summary>% done is weighted by the approved budget; false = the plain average of the lines (mixed currencies, nothing approved, or a group of tracked lines only).</summary>
    public bool DoneByMoney { get; private set; }
    /// <summary>The group has tracked lines only (alter_35): its % done is the plain average of them.</summary>
    public bool DoneFromNonBudget { get; private set; }
    /// <summary>Tracked lines (no budget line, alter_35) in the group, and how many of them are completed (status Completed or 100% done). They are not averaged into a group that has budget lines.</summary>
    public int NonBudget { get; private set; }
    public int NonBudgetDone { get; private set; }
    /// <summary>"2 non-budget lines · 1 completed"; empty when the group has none.</summary>
    public string NonBudgetText => NonBudget == 0 ? "" : $"{NonBudget} non-budget line{(NonBudget == 1 ? "" : "s")} · {NonBudgetDone} completed";
    /// <summary>How the % done is weighted, for labels.</summary>
    public string DoneHow => DoneByMoney ? "weighted by budget" : DoneFromNonBudget ? "average of the lines" : "average of the budget lines";
    /// <summary>The status shares are weighted by the approved budget; false = by the number of lines.</summary>
    public bool StatusByMoney { get; private set; }
    /// <summary>A line's % in it was typed and not confirmed yet.</summary>
    public bool DoneUnreviewed { get; private set; }
    /// <summary>A line below has an open Critical issue (set by RollUp); a group issue is added by <see cref="MarkGroupIssues"/>.</summary>
    public bool CriticalIssue { get; private set; }
    public int GroupIssues { get; private set; }

    /// <summary>Open issues raised on this group itself, and Critical ones on it or a group below it flag it.</summary>
    public void MarkGroupIssues(IReadOnlyList<IssueMark> marks)
    {
        foreach (var child in Children) child.MarkGroupIssues(marks);
        if (Level == 0) return;
        GroupIssues = marks.Count(m => m.Group is { } g && g.Key == Path.Key);
        if (marks.Any(m => m.Severity == "Critical" && m.Group is { } g && Path.Covers(g))) CriticalIssue = true;
    }

    public IEnumerable<TrackerLine> AllLines() => Lines.Concat(Children.SelectMany(c => c.AllLines()));

    public string LevelName => Level switch { 1 => "Output", 2 => "Activity", 3 => "Sub-activity", _ => "" };

    /// <summary>Adds up the money, the stages and the lines without a template, from the bottom up.</summary>
    internal void RollUp()
    {
        foreach (var child in Children) child.RollUp();
        Totals.Clear();
        Stages.Clear();
        Statuses.Clear();
        StatusShare.Clear();
        var lines = AllLines().ToList();
        // tracked lines (alter_35) have no money and no procurement stage: they count for status and % done only
        foreach (var l in lines.Where(l => !l.IsTracked))
        {
            if (!Totals.TryGetValue(l.Currency, out var m)) Totals[l.Currency] = m = new TrackerMoney();
            m.Approved += l.Approved;
            m.Committed += l.Committed;
            m.Spent += l.Spent;
            Stages[l.Stage] = Stages.GetValueOrDefault(l.Stage) + 1;
        }
        LineCount = lines.Count;
        NoTemplate = lines.Count(l => l.TemplateMissing);
        foreach (var l in lines) Statuses[l.Status] = Statuses.GetValueOrDefault(l.Status) + 1;
        // tracked lines (alter_35) are counted apart: the budget-weighted shares and % done use the budget lines only (a linked
        // tracked line adds no weight, so no money is counted twice); a group with tracked lines only uses the plain average of them
        var budgetLines = lines.Where(l => !l.IsTracked).ToList();
        var tracked = lines.Where(l => l.IsTracked).ToList();
        NonBudget = tracked.Count;
        NonBudgetDone = tracked.Count(l => l.Status == ActivityStatus.Completed || l.DonePercent >= 100m);   // set Completed, or 100% done
        var shareLines = budgetLines.Count > 0 ? budgetLines : tracked;
        var byMoney = budgetLines.Count > 0 && Totals.Count == 1 && Totals.Values.First().Approved > 0;
        StatusByMoney = byMoney;
        var whole = byMoney ? Totals.Values.First().Approved : shareLines.Count;
        if (whole > 0)
            foreach (var g in shareLines.GroupBy(l => l.Status))
                StatusShare[g.Key] = (byMoney ? g.Sum(l => l.Approved) : g.Count()) / whole;
        Status = ActivityStatuses.RollUp(lines.Select(l => l.Status));
        CriticalIssue = lines.Any(l => l.CriticalIssue);

        // % done weighted by the approved budget (one currency); by line when the currencies are mixed or nothing is approved
        DoneFromNonBudget = budgetLines.Count == 0 && tracked.Count > 0;
        DoneBase = shareLines.Count;
        var measured = shareLines.Where(l => l.DonePercent is not null).ToList();
        Measured = measured.Count;
        DoneUnreviewed = measured.Any(l => l.DoneUnreviewed);
        var weighByMoney = !DoneFromNonBudget && measured.Select(l => l.Currency).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1
                           && measured.Sum(l => l.Approved) > 0;
        DoneByMoney = weighByMoney;
        decimal Weight(TrackerLine l) => weighByMoney ? l.Approved : 1m;
        var total = measured.Sum(Weight);
        DonePercent = total > 0 ? Math.Round(measured.Sum(l => l.DonePercent!.Value * Weight(l)) / total, 1) : null;
    }
}

/// <summary>Everything the tracker page shows for one project.</summary>
public sealed class TrackerData
{
    public Project Project { get; init; } = null!;
    public List<TrackerLine> Lines { get; init; } = new();
    public List<TrackingTemplate> Templates { get; init; } = new();
    public List<TeamOption> Team { get; init; } = new();
    public List<ActivityFollower> Follows { get; init; } = new();
    public Dictionary<int, string> UserNames { get; init; } = new();
    public List<Location> Locations { get; init; } = new();
    /// <summary>The signed-in user is an active member of the project team.</summary>
    public bool OnTeam { get; init; }
    /// <summary>The open issues of the project (alter_30): on lines, on groups and on the whole project.</summary>
    public List<IssueMark> Issues { get; init; } = new();

    /// <summary>The signed-in user has Edit on the tracker (Roles page): every line.</summary>
    public bool EditAll { get; init; }
    /// <summary>What the user may change on the lines they follow, or that a member they supervise follows.</summary>
    public Dictionary<int, LineRight> LineRights { get; init; } = new();
    /// <summary>The indicators of this project's lines and groups and of the whole project (alter_35), with their progress.</summary>
    public List<LinkedIndicator> Indicators { get; init; } = new();

    /// <summary>What the user may change on a line (the project not ended is checked by the page).</summary>
    public LineRight RightOn(int lineId) => EditAll ? LineRight.Full : LineRights.GetValueOrDefault(lineId);
    /// <summary>alter_33 was run: progress can be typed on the lines.</summary>
    public bool ProgressReady { get; init; }
    /// <summary>alter_34 was run: a tracking target can be set on a line.</summary>
    public bool TargetReady { get; init; }
    /// <summary>The indicators on the whole project (on no line or group; alter_35).</summary>
    public List<LinkedIndicator> UnlinkedIndicators => Indicators.Where(i => i.Place.IsProject).ToList();
    /// <summary>The user may add tracked lines (alter_35): Edit on the tracker, or a project manager or supervisor on the team.</summary>
    public bool MayAddLines { get; init; }
    /// <summary>alter_35 was run: tracked lines and indicators on lines and groups.</summary>
    public bool TrackedReady { get; init; }

    public List<LinkedIndicator> IndicatorsOf(TrackerLine l) => Indicators.Where(i => i.Links.Any(k => k.Covers(l))).ToList();
    public List<LinkedIndicator> IndicatorsOf(TrackerNode n) => Indicators.Where(i => i.Links.Any(k => k.Touches(n))).ToList();
}

/// <summary>
/// What a user may change on a line. Follower: a team member who follows the line (directly or through its group) may plan its weeks,
/// save the first baseline, set Ongoing, Delayed, On hold or Completed, the at-risk flag and the actual dates.
/// Full: Edit on the tracker, or the supervisor of such a follower: also Cancelled, Postponed, Partially completed, a new baseline
/// and going back to the proposed status.
/// </summary>
public enum LineRight { None, Follower, Full }

/// <summary>A project team member as the Project team page shows it.</summary>
public sealed record TeamRow(ProjectTeamMember Member, string Name, string RoleName, string? SupervisorName, int Follows);

/// <summary>A user that can be added to a team or chosen as a supervisor.</summary>
public sealed record PersonPick(int UserId, string Name, string RoleName);

public sealed partial class ActivityTrackingService(IDbContextFactory<ErbDbContext> factory, PageAccess pages, SchemaStatus schema, ProjectScope scope)
{
    public const int MaxTeamRoleLength = 100;

    /// <summary>
    /// A project whose end date has passed counts as ended (projects have no active flag). Its tracker opens read only;
    /// its data stays for reports.
    /// </summary>
    public static bool HasEnded(Project p) => p.EndDate is DateOnly end && end < DateOnly.FromDateTime(DateTime.Today);

    private static async Task<Result?> EndedBlockedAsync(ErbDbContext db, int projectId)
    {
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project is null) return Result.Fail("This project no longer exists.");
        return HasEnded(project) ? Result.Fail($"This project ended on {project.EndDate:dd MMM yyyy}. Its tracking can be read but not changed.") : null;
    }

    // ------------------------------------------------------------ the tracker

    /// <summary>The tracker of a project, or null when it does not exist or the user may not see it (<see cref="ProjectScope"/>).</summary>
    public async Task<TrackerData?> LoadAsync(int projectId, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return null;
        await using var db = await factory.CreateDbContextAsync();
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project is null) return null;

        var budget = await db.BudgetLines.AsNoTracking().Where(b => b.ProjectId == projectId).ToListAsync();
        var trackedLines = await db.ProjectTrackedLines.AsNoTracking().Where(p => p.ProjectId == projectId && p.IsActive).ToListAsync();
        var units = await db.Units.AsNoTracking().ToDictionaryAsync(u => u.UnitId, u => u.UnitName);
        var templates = await db.TrackingTemplates.AsNoTracking().OrderBy(t => t.TemplateName).ToListAsync();
        var byTemplate = templates.ToDictionary(t => t.TemplateId);
        var tracking = (await db.ActivityTrackings.AsNoTracking().InProject(db, projectId).ToListAsync()).ToDictionary(t => t.LineKey);
        var proc = await (from v in db.vActivityProcurements.AsNoTracking()
                          join b in db.BudgetLines on v.BudgetLineId equals b.BudgetLineId
                          where b.ProjectId == projectId
                          select v).ToDictionaryAsync(v => v.BudgetLineId);
        var budgetById = budget.ToDictionary(b => b.BudgetLineId);

        var lines = budget.Select(b => new TrackerLine
        {
            LineKey = b.BudgetLineId,
            Code = b.BudgetCode.Trim(),
            Description = (b.Description ?? "").Trim(),
            SubActivity = (b.SubActivity ?? "").Trim(),
            G1 = (b.BudgetGroup ?? "").Trim(),
            G2 = (b.BudgetGroup2 ?? "").Trim(),
            G3 = (b.BudgetGroup3 ?? "").Trim(),
            BudgetQuantity = b.UnitQuantity,
            Unit = b.UnitId is int u ? units.GetValueOrDefault(u) : null,
            Approved = b.ApprovedAmount,
            Committed = b.CommittedAmount,
            Spent = b.SpentAmount,
            Currency = b.Currency.Trim(),
            Template = tracking.TryGetValue(b.BudgetLineId, out var t) && t.TemplateId is int tid ? byTemplate.GetValueOrDefault(tid) : null,
            Proc = proc.GetValueOrDefault(b.BudgetLineId) ?? new vActivityProcurement { BudgetLineId = b.BudgetLineId }
        }).Concat(trackedLines.Select(p =>
        {
            // a tracked line: no money of its own; a linked budget line's money is shown for reference only
            var linked = p.BudgetLineId is int bl ? budgetById.GetValueOrDefault(bl) : null;
            return new TrackerLine
            {
                LineKey = -p.TrackedLineId,
                Code = p.Code.Trim(),
                Description = p.Description.Trim(),
                G1 = p.BudgetGroup.Trim(),
                G2 = p.BudgetGroup2.Trim(),
                G3 = p.BudgetGroup3.Trim(),
                TrackingTarget = p.TargetQuantity,
                Unit = p.UnitId is int u ? units.GetValueOrDefault(u) : null,
                Note = p.Note,
                LinkedBudgetLineId = linked?.BudgetLineId,
                LinkedCode = linked?.BudgetCode.Trim(),
                LinkedApproved = linked?.ApprovedAmount ?? 0,
                LinkedCommitted = linked?.CommittedAmount ?? 0,
                LinkedSpent = linked?.SpentAmount ?? 0,
                LinkedCurrency = linked?.Currency.Trim() ?? ""
            };
        })).OrderBy(l => l.Code, NaturalCodeComparer.Instance).ToList();

        var team = await (from m in db.ProjectTeamMembers.AsNoTracking()
                          join u in db.Users on m.UserId equals u.UserId
                          where m.ProjectId == projectId && m.IsActive && u.IsActive
                          orderby u.FullName
                          select new TeamOption(u.UserId, u.FullName, m.TeamRole)).ToListAsync();
        var follows = await db.ActivityFollowers.AsNoTracking().Where(f => f.ProjectId == projectId).ToListAsync();
        var followerIds = follows.Select(f => f.UserId).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => followerIds.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);

        // who follows each line: directly, or through a group the line sits in
        var byId = lines.ToDictionary(l => l.LineKey);
        foreach (var f in follows)
        {
            var name = names.GetValueOrDefault(f.UserId, "?");
            if (f.LineKey is var lineId and not 0)
            {
                if (byId.TryGetValue(lineId, out var line) && line.Followers.All(x => x.UserId != f.UserId))
                    line.Followers.Add(new FollowerRef(f.UserId, name, null));
                continue;
            }
            var path = GroupPath.Of(f);
            var through = new[] { path.G1, path.G2, path.G3 }.LastOrDefault(g => g.Length > 0);
            foreach (var line in lines.Where(path.Contains))
                if (line.Followers.All(x => x.UserId != f.UserId))
                    line.Followers.Add(new FollowerRef(f.UserId, name, through));
        }

        await AddDocumentsAsync(db, projectId, userId, byId);
        foreach (var line in lines) line.Tracking = tracking.GetValueOrDefault(line.LineKey);
        await AddPlanAndProgressAsync(db, projectId, byId);
        if (schema.ProgressReady)
            foreach (var p in await LoadProgressAsync(db, projectId))
                if (byId.TryGetValue(p.LineKey, out var line)) line.Entered = p;
        foreach (var (lineId, target) in await LoadTargetsAsync(db, schema, projectId))
            if (lineId > 0 && byId.TryGetValue(lineId, out var line)) line.TrackingTarget = target;   // a tracked line has its own target
        var today = DateOnly.FromDateTime(DateTime.Today);
        foreach (var line in lines) (line.Proposed, line.ProposedWhy) = ActivityStatuses.Propose(line, today);
        var issues = await IssueService.OpenMarksAsync(db, projectId);
        foreach (var g in issues.Where(m => m.LineKey != 0).GroupBy(m => m.LineKey))
            if (byId.TryGetValue(g.Key, out var line))
            {
                line.OpenIssues = g.Count();
                line.SeriousIssue = g.Any(m => IssueTexts.IsSerious(m.Severity));
                line.CriticalIssue = g.Any(m => m.Severity == "Critical");
            }
        var locations = await db.Locations.AsNoTracking().OrderBy(l => l.LocationName).ToListAsync();

        // what the user may change on each line: Edit on the tracker, or as a follower, or as the supervisor of a follower
        var editAll = await pages.EditBlockedAsync(userId, AppPages.ActivityTracker) is null;
        var rights = new Dictionary<int, LineRight>();
        if (!editAll)
        {
            var supervisorOf = await db.ProjectTeamMembers.AsNoTracking().Where(m => m.ProjectId == projectId && m.IsActive)
                .ToDictionaryAsync(m => m.UserId, m => m.SupervisorUserId);
            foreach (var line in lines)
            {
                var active = line.Followers.Where(f => supervisorOf.ContainsKey(f.UserId)).ToList();
                if (active.Any(f => supervisorOf[f.UserId] == userId)) rights[line.LineKey] = LineRight.Full;
                else if (active.Any(f => f.UserId == userId)) rights[line.LineKey] = LineRight.Follower;
            }
        }

        return new TrackerData
        {
            Project = project, Lines = lines, Templates = templates, Team = team, Follows = follows, UserNames = names,
            Locations = locations, OnTeam = team.Any(m => m.UserId == userId), Issues = issues,
            EditAll = editAll, LineRights = rights, Indicators = await IndicatorLinkService.LoadIndicatorsAsync(db, schema, projectId),
            MayAddLines = schema.TrackedLinesReady && !HasEnded(project) && await MayManageTrackedLinesAsync(projectId, userId),
            TrackedReady = schema.TrackedLinesReady,
            ProgressReady = schema.ProgressReady,
            TargetReady = schema.AccessReady
        };
    }

    /// <summary>
    /// The tracking targets set on the project's lines (alter_34; read with SQL so the app runs without it). A line without one
    /// uses its budget quantity.
    /// </summary>
    public static async Task<Dictionary<int, decimal>> LoadTargetsAsync(ErbDbContext db, SchemaStatus schema, int projectId)
    {
        if (!schema.AccessReady) return new();
        try
        {
            // budget lines only: a tracked line keeps its target in ProjectTrackedLines.TargetQuantity (alter_35)
            return (await db.Database.SqlQuery<LineTarget>($"""
                SELECT t.BudgetLineId, t.TrackingTarget AS Target
                FROM dbo.ActivityTracking t
                JOIN dbo.BudgetLines b ON b.BudgetLineId = t.BudgetLineId
                WHERE b.ProjectId = {projectId} AND t.TrackingTarget IS NOT NULL
                """).ToListAsync()).ToDictionary(x => x.BudgetLineId, x => x.Target);
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 207 or 208) { return new(); }   // alter_34 not run after all
    }

    /// <summary>A tracking target as read with SQL.</summary>
    public sealed record LineTarget(int BudgetLineId, decimal Target);

    /// <summary>The progress typed on the project's lines, with who typed and confirmed it (alter_33; read with SQL so the app runs without it).</summary>
    private static async Task<List<LineProgress>> LoadProgressAsync(ErbDbContext db, int projectId)
    {
        try
        {
            return await db.Database.SqlQuery<LineProgress>($"""
                SELECT ISNULL(t.BudgetLineId, -t.TrackedLineId) AS LineKey, t.ProgressPercent AS [Percent], t.EnteredAchievedQuantity AS Quantity,
                       t.ProgressEnteredById AS EnteredById, e.FullName AS EnteredBy, t.ProgressEnteredAt AS EnteredAt, t.ProgressReviewed AS Reviewed,
                       r.FullName AS ReviewedBy, t.ProgressReviewedAt AS ReviewedAt
                FROM dbo.ActivityTracking t
                LEFT JOIN dbo.BudgetLines b ON b.BudgetLineId = t.BudgetLineId
                LEFT JOIN dbo.ProjectTrackedLines p ON p.TrackedLineId = t.TrackedLineId
                LEFT JOIN dbo.Users e ON e.UserId = t.ProgressEnteredById
                LEFT JOIN dbo.Users r ON r.UserId = t.ProgressReviewedById
                WHERE (b.ProjectId = {projectId} OR p.ProjectId = {projectId}) AND (t.ProgressPercent IS NOT NULL OR t.EnteredAchievedQuantity IS NOT NULL)
                """).ToListAsync();
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 207 or 208) { return new(); }   // alter_33 not run after all
    }

    /// <summary>The documents on the project's lines that the user may open (the location rule and the role rules of each list).</summary>
    private static async Task AddDocumentsAsync(ErbDbContext db, int projectId, int userId, Dictionary<int, TrackerLine> lines)
    {
        var scope = await LocationRules.ScopeAsync(db, userId);
        if (scope.RoleName.Length == 0) return;
        var docs = new List<(int LineId, TrackerDoc Doc)>();

        foreach (var kind in new[] { "PR", "PO" })
        {
            var visible = db.PurchaseDocuments.AsNoTracking().Where(d => d.DocType == kind).InScope(db, scope, kind);
            var items = await (from i in db.PurchaseDocumentItems.AsNoTracking()
                               join b in db.BudgetLines on i.BudgetLineId equals b.BudgetLineId
                               join d in visible on i.DocumentId equals d.DocumentId
                               where b.ProjectId == projectId && d.Status != "Rejected" && d.Status != "Cancelled"
                               select new
                               {
                                   i.BudgetLineId, d.DocumentId, d.DocNumber, d.DocDate, d.Status, d.FulfilmentType,
                                   i.Quantity, i.Frequency, i.EstimatedTotal, i.AgreedUnitPrice, i.EstimatedUnitPrice, i.ActualTotal
                               }).ToListAsync();
            foreach (var g in items.GroupBy(x => new { x.BudgetLineId, x.DocumentId }))
            {
                var first = g.First();
                var amount = g.Sum(x => kind == "PO"
                    ? Math.Round(x.Quantity * x.Frequency * (x.AgreedUnitPrice ?? x.EstimatedUnitPrice), 2)
                    : x.ActualTotal ?? x.EstimatedTotal ?? 0m);
                var status = first.FulfilmentType == "DirectPurchase" ? $"{first.Status} (direct purchase)" : first.Status;
                docs.Add((g.Key.BudgetLineId, new TrackerDoc(kind, first.DocumentId, first.DocNumber, first.DocDate, status, amount,
                    $"/{kind.ToLowerInvariant()}/{first.DocumentId}")));
            }
        }

        var receipts = await (from l in db.GoodsReceiptLines.AsNoTracking()
                              join g in db.GoodsReceipts.AsNoTracking().InScope(db, scope) on l.GRId equals g.GRId
                              join i in db.PurchaseDocumentItems on l.ItemId equals i.ItemId
                              join b in db.BudgetLines on i.BudgetLineId equals b.BudgetLineId
                              where b.ProjectId == projectId && g.Status == "Confirmed"
                              select new { i.BudgetLineId, g.GRId, g.GRNumber, g.ReceiptDate, g.Status }).Distinct().ToListAsync();
        docs.AddRange(receipts.Select(r => (r.BudgetLineId, new TrackerDoc("GR", r.GRId, r.GRNumber, r.ReceiptDate, r.Status, null, $"/receipts/{r.GRId}"))));

        // vouchers: Administrator, Finance and Procurement see all of their offices; anyone else the ones they prepared, are paid by or were sent
        IQueryable<PaymentVoucher> vouchers = db.PaymentVouchers.AsNoTracking();
        if (scope.RoleName is LocationRules.AdminRole or "Finance Officer" or "Procurement Officer")
            vouchers = vouchers.InScope(db, scope);
        else
        {
            var routed = LocationRules.Routed(db, "PV", userId);
            vouchers = vouchers.Where(v => v.PreparedById == userId || v.PayeeUserId == userId || routed.Contains(v.PVId));
        }
        var pv = await (from l in db.PaymentVoucherLines.AsNoTracking()
                        join v in vouchers on l.PVId equals v.PVId
                        join b in db.BudgetLines on l.BudgetLineId equals b.BudgetLineId
                        where b.ProjectId == projectId && v.Status != "Rejected" && v.Status != "Cancelled"
                        select new { l.BudgetLineId, v.PVId, v.PVNumber, v.PVDate, v.PaymentDate, v.Status, l.Amount }).ToListAsync();
        foreach (var g in pv.GroupBy(x => new { x.BudgetLineId, x.PVId }))
        {
            var first = g.First();
            docs.Add((g.Key.BudgetLineId, new TrackerDoc("PV", first.PVId, first.PVNumber, first.PaymentDate ?? first.PVDate, first.Status,
                g.Sum(x => x.Amount), $"/pv/{first.PVId}")));
        }

        // settlements: Administrator and Finance see all of their offices; anyone else their own or the ones sent to them
        IQueryable<AdvanceSettlement> settlements = db.AdvanceSettlements.AsNoTracking();
        if (scope.RoleName is LocationRules.AdminRole or "Finance Officer")
            settlements = settlements.InScope(db, scope);
        else
        {
            var routed = LocationRules.Routed(db, "SE", userId);
            settlements = settlements.Where(s => s.CreatedById == userId || routed.Contains(s.SettlementId));
        }
        var se = await (from l in db.AdvanceSettlementLines.AsNoTracking()
                        join s in settlements on l.SettlementId equals s.SettlementId
                        join b in db.BudgetLines on l.BudgetLineId equals b.BudgetLineId
                        where b.ProjectId == projectId && s.Status != "Rejected" && s.Status != "Cancelled"
                        select new { l.BudgetLineId, s.SettlementId, s.SettlementNumber, s.SettlementDate, s.Status, l.Amount }).ToListAsync();
        foreach (var g in se.GroupBy(x => new { x.BudgetLineId, x.SettlementId }))
        {
            var first = g.First();
            docs.Add((g.Key.BudgetLineId, new TrackerDoc("SE", first.SettlementId, first.SettlementNumber, first.SettlementDate, first.Status,
                g.Sum(x => x.Amount), $"/settlements/{first.SettlementId}")));
        }

        foreach (var (lineId, doc) in docs.OrderBy(d => d.Doc.Date).ThenBy(d => d.Doc.Number))
            if (lines.TryGetValue(lineId, out var line)) line.Docs.Add(doc);
    }

    /// <summary>
    /// The tree Output (group level 1) > Activity (level 2) > Sub-activity (level 3) > budget line. A level a line leaves empty is skipped:
    /// the line then sits directly under the level above. Lines without any group sit at the root. Each node adds up the lines below it.
    /// </summary>
    public static TrackerNode BuildTree(IEnumerable<TrackerLine> lines)
    {
        var root = new TrackerNode { Level = 0 };
        var nodes = new Dictionary<string, TrackerNode>();
        foreach (var line in lines)
        {
            var parent = root;
            string g1 = "", g2 = "", g3 = "";
            var levels = new[] { line.G1, line.G2, line.G3 };
            for (var level = 1; level <= 3; level++)
            {
                var value = levels[level - 1];
                if (level == 1) g1 = value; else if (level == 2) g2 = value; else g3 = value;
                if (value.Length == 0) continue;
                var path = new GroupPath(g1, g2, g3);
                if (!nodes.TryGetValue(path.Key, out var node))
                {
                    nodes[path.Key] = node = new TrackerNode { Level = level, Title = value, Path = path };
                    parent.Children.Add(node);
                }
                parent = node;
            }
            parent.Lines.Add(line);
        }
        root.RollUp();
        return root;
    }

    /// <summary>Puts the group followers on their nodes (the tree of <see cref="BuildTree"/>).</summary>
    public static void AddGroupFollowers(TrackerNode root, TrackerData data)
    {
        var all = new Dictionary<string, TrackerNode>();
        void Walk(TrackerNode n) { if (n.Level > 0) all[n.Key] = n; foreach (var c in n.Children) Walk(c); }
        Walk(root);
        foreach (var f in data.Follows.Where(f => f.BudgetLineId is null && f.TrackedLineId is null))
            if (all.TryGetValue(GroupPath.Of(f).Key, out var node) && node.Followers.All(x => x.UserId != f.UserId))
                node.Followers.Add(new FollowerRef(f.UserId, data.UserNames.GetValueOrDefault(f.UserId, "?"), null));
    }

    // ------------------------------------------------------------ bulk actions on the tracker

    /// <summary>Sets (or clears, with null) the template of budget lines of one project. Main office, Edit on the tracker.</summary>
    public async Task<Result> SetTemplateAsync(int projectId, IReadOnlyCollection<int> lineIds, int? templateId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.ActivityTracker) is { } denied) return denied;
        if (await scope.BlockedAsync(userId, projectId) is { } noAccess) return noAccess;
        await using var db = await factory.CreateDbContextAsync();
        if (await LocationRules.SetupBlockedAsync(db, userId) is { } blocked) return blocked;
        if (await EndedBlockedAsync(db, projectId) is { } ended) return ended;
        if (lineIds.Count == 0) return Result.Fail("Choose the lines or groups first.");
        if (templateId is int tid && !await db.TrackingTemplates.AnyAsync(t => t.TemplateId == tid && t.IsActive))
            return Result.Fail("This template no longer exists or is not active.");

        // a template says how a budget line is bought and paid: tracked lines (alter_35) have none
        var ids = lineIds.Where(k => k > 0).Distinct().ToList();
        if (ids.Count == 0) return Result.Fail("Templates are for budget lines only: the chosen lines are tracked lines without a budget line.");
        var valid = await db.BudgetLines.Where(b => b.ProjectId == projectId && ids.Contains(b.BudgetLineId)).Select(b => b.BudgetLineId).ToListAsync();
        if (valid.Count != ids.Count) return Result.Fail("Some of the chosen lines are not in this project any more. Reload the page.");

        var existing = (await db.ActivityTrackings.Where(t => t.BudgetLineId != null && ids.Contains(t.BudgetLineId.Value)).ToListAsync())
            .ToDictionary(t => t.BudgetLineId!.Value);
        var now = DateTime.Now;
        foreach (var id in ids)
        {
            if (!existing.TryGetValue(id, out var row))
                db.ActivityTrackings.Add(row = new ActivityTracking { BudgetLineId = id });
            row.TemplateId = templateId;
            row.UpdatedAt = now;
            row.UpdatedById = userId;
        }
        return await db.TrySaveAsync();
    }

    /// <summary>
    /// Makes a team member follow (or stop following) lines and groups. Following a group covers every line in it.
    /// Unfollowing a group also removes what the person follows inside it.
    /// </summary>
    public async Task<Result> SetFollowAsync(int projectId, int followerUserId, IReadOnlyCollection<int> lineIds, IReadOnlyCollection<GroupPath> groups,
                                             bool follow, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.ActivityTracker) is { } denied) return denied;
        if (await scope.BlockedAsync(userId, projectId) is { } noAccess) return noAccess;
        if (lineIds.Count == 0 && groups.Count == 0) return Result.Fail("Choose the lines or groups first.");
        await using var db = await factory.CreateDbContextAsync();
        if (await EndedBlockedAsync(db, projectId) is { } ended) return ended;
        if (follow && !await db.ProjectTeamMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == followerUserId && m.IsActive))
            return Result.Fail("Only active members of the project team can follow its activities. Add the person on the Project team page first.");

        var ids = lineIds.Distinct().ToList();
        // the groups of every line of the project: a line followed directly may lie inside a chosen group
        var groupsOf = (await TrackLines.OfProjectAsync(db, projectId, activeOnly: false)).ToDictionary(l => l.Key, l => l.Probe());
        if (ids.Any(id => !groupsOf.ContainsKey(id))) return Result.Fail("Some of the chosen lines are not in this project any more. Reload the page.");
        var paths = groups.Select(g => new GroupPath(Clip(g.G1), Clip(g.G2), Clip(g.G3)))
            .Where(g => g.G1.Length + g.G2.Length + g.G3.Length > 0).DistinctBy(g => g.Key).ToList();

        var mine = await db.ActivityFollowers.Where(f => f.ProjectId == projectId && f.UserId == followerUserId).ToListAsync();
        bool LineIn(GroupPath path, int lineId) => groupsOf.TryGetValue(lineId, out var l) && path.Contains(l);

        if (follow)
        {
            // a chosen group already covers the chosen lines and groups inside it
            var top = paths.Where(p => !paths.Any(o => o.Key != p.Key && o.Covers(p))).ToList();
            foreach (var p in top)
                if (!mine.Any(f => f.LineKey == 0 && GroupPath.Of(f).Key == p.Key))
                    db.ActivityFollowers.Add(new ActivityFollower
                    {
                        ProjectId = projectId, UserId = followerUserId, BudgetGroup = p.G1, BudgetGroup2 = p.G2, BudgetGroup3 = p.G3
                    });
            foreach (var id in ids.Where(id => !top.Any(p => LineIn(p, id))))
                if (!mine.Any(f => f.LineKey == id))
                    db.ActivityFollowers.Add(new ActivityFollower
                    {
                        ProjectId = projectId, UserId = followerUserId, BudgetLineId = LineKeys.Budget(id), TrackedLineId = LineKeys.Tracked(id)
                    });
        }
        else
        {
            foreach (var f in mine)
            {
                var remove = f.LineKey is var lineId and not 0
                    ? ids.Contains(lineId) || paths.Any(p => LineIn(p, lineId))
                    : paths.Any(p => p.Covers(GroupPath.Of(f)));
                if (remove) db.ActivityFollowers.Remove(f);
            }
        }
        return await db.TrySaveAsync();
    }

    private static string Clip(string? s)
    {
        var t = (s ?? "").Trim();
        return t.Length > 150 ? t[..150] : t;
    }

    // ------------------------------------------------------------ the project team

    /// <summary>The team of a project; empty when the user may not see the project.</summary>
    public async Task<List<TeamRow>> GetTeamAsync(int projectId, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return new();
        await using var db = await factory.CreateDbContextAsync();
        var members = await db.ProjectTeamMembers.AsNoTracking().Where(m => m.ProjectId == projectId).ToListAsync();
        var ids = members.Select(m => m.UserId).Concat(members.Where(m => m.SupervisorUserId is not null).Select(m => m.SupervisorUserId!.Value)).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => ids.Contains(u.UserId))
            .Select(u => new { u.UserId, u.FullName, u.Role.RoleName }).ToDictionaryAsync(u => u.UserId);
        var follows = await db.ActivityFollowers.AsNoTracking().Where(f => f.ProjectId == projectId)
            .GroupBy(f => f.UserId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        return members.Select(m => new TeamRow(m,
                users.TryGetValue(m.UserId, out var u) ? u.FullName : "?",
                users.TryGetValue(m.UserId, out var r) ? r.RoleName : "",
                m.SupervisorUserId is int s && users.TryGetValue(s, out var sup) ? sup.FullName : null,
                follows.GetValueOrDefault(m.UserId)))
            .OrderBy(r => r.Name).ToList();
    }

    /// <summary>Active users, for the member and supervisor lists.</summary>
    public async Task<List<PersonPick>> GetPeopleAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.FullName)
            .Select(u => new PersonPick(u.UserId, u.FullName, u.Role.RoleName)).ToListAsync();
    }

    public async Task<Result> SaveTeamMemberAsync(ProjectTeamMember input, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.ProjectTeam) is { } denied) return denied;
        if (await scope.BlockedAsync(userId, input.ProjectId) is { } noAccess) return noAccess;
        await using var db = await factory.CreateDbContextAsync();
        if (await LocationRules.SetupBlockedAsync(db, userId) is { } blocked) return blocked;

        var role = (input.TeamRole ?? "").Trim();
        if (role.Length > MaxTeamRoleLength) return Result.Fail($"The team role can have at most {MaxTeamRoleLength} characters.");
        if (input.UserId == 0) return Result.Fail("Choose the employee.");
        if (input.SupervisorUserId == input.UserId) return Result.Fail("A member cannot be their own supervisor.");
        if (input.EndDate is DateOnly end && end < input.StartDate) return Result.Fail("The end date cannot be before the start date.");
        if (!await db.Projects.AnyAsync(p => p.ProjectId == input.ProjectId)) return Result.Fail("This project no longer exists.");
        if (input.TeamMemberId == 0 && !await db.Users.AnyAsync(u => u.UserId == input.UserId && u.IsActive))
            return Result.Fail("This user is not active.");
        if (input.SupervisorUserId is int sup && !await db.Users.AnyAsync(u => u.UserId == sup && u.IsActive))
            return Result.Fail("The supervisor is not an active user.");
        if (await db.ProjectTeamMembers.AnyAsync(m => m.ProjectId == input.ProjectId && m.UserId == input.UserId && m.TeamMemberId != input.TeamMemberId))
            return Result.Fail("This person is already on the project team.");

        ProjectTeamMember entity;
        if (input.TeamMemberId == 0)
        {
            entity = new ProjectTeamMember { ProjectId = input.ProjectId, UserId = input.UserId };
            db.ProjectTeamMembers.Add(entity);
        }
        else
        {
            var found = await db.ProjectTeamMembers.FirstOrDefaultAsync(m => m.TeamMemberId == input.TeamMemberId && m.ProjectId == input.ProjectId);
            if (found is null) return Result.Fail("This team member was removed by someone else. Reload the page.");
            entity = found;
            db.Entry(entity).Property(e => e.RowVersion).OriginalValue = input.RowVersion;
            entity.UserId = input.UserId;
        }
        entity.TeamRole = role.Length == 0 ? null : role;
        entity.SupervisorUserId = input.SupervisorUserId;
        entity.StartDate = input.StartDate;
        entity.EndDate = input.EndDate;
        entity.IsActive = input.IsActive;
        var saved = await db.TrySaveAsync();
        if (saved.Ok) scope.Forget();
        return saved;
    }

    /// <summary>Removes a member from the team, with what they follow in this project.</summary>
    public async Task<Result> DeleteTeamMemberAsync(int teamMemberId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.ProjectTeam) is { } denied) return denied;
        await using var db = await factory.CreateDbContextAsync();
        if (await LocationRules.SetupBlockedAsync(db, userId) is { } blocked) return blocked;
        var member = await db.ProjectTeamMembers.FirstOrDefaultAsync(m => m.TeamMemberId == teamMemberId);
        if (member is null) return Result.Success();
        if (await scope.BlockedAsync(userId, member.ProjectId) is { } noAccess) return noAccess;
        db.ActivityFollowers.RemoveRange(await db.ActivityFollowers.Where(f => f.ProjectId == member.ProjectId && f.UserId == member.UserId).ToListAsync());
        db.ProjectTeamMembers.Remove(member);
        return await db.TrySaveAsync();
    }
}
