namespace ErbWeb.Data.Entities;

// Activity tracking, step 1 (hand-written; mapped in ErbDbContext.Custom.cs). See ngo_procurement_alter_28_activity_tracking.sql.
// For reporting only: nothing here changes accounts, budget amounts or documents.
// A re-scaffold adds these classes itself: then remove this file and the "Activity tracking" block of ErbDbContext.Custom.cs.

/// <summary>What kind of follow-up a budget line needs: which tracks apply to it.</summary>
public partial class TrackingTemplate
{
    public int TemplateId { get; set; }
    public string TemplateName { get; set; } = null!;
    public bool UsesProcurement { get; set; }
    public bool UsesPayment { get; set; }
    public bool UsesStock { get; set; }
    public bool UsesLogistics { get; set; }
    public bool IsActive { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

/// <summary>The tracking settings of one budget line (one optional row per line): its template (alter_28), baseline, status and progress (alter_29).</summary>
public partial class ActivityTracking
{
    /// <summary>alter_35: the row's own key (it was the budget line).</summary>
    public int TrackingId { get; set; }
    /// <summary>The budget line, or null for a tracked line (alter_35: exactly one of the two).</summary>
    public int? BudgetLineId { get; set; }
    public int? TrackedLineId { get; set; }
    /// <summary>The line key of the app (see <see cref="LineKeys"/>): the budget line, or minus the tracked line (alter_35).</summary>
    public int LineKey => LineKeys.Of(BudgetLineId, TrackedLineId);
    public int? TemplateId { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public byte[] RowVersion { get; set; } = null!;

    // alter_29
    public DateTime? BaselineSavedAt { get; set; }
    /// <summary>The status a user chose (an override of the proposed status); null = the app's proposed status is shown.</summary>
    public string? Status { get; set; }
    /// <summary>"User" when a user chose <see cref="Status"/>; "System" when a user cleared their choice.</summary>
    public string? StatusSetBy { get; set; }
    public string? StatusReason { get; set; }
    public int? StatusSetById { get; set; }
    public DateTime? StatusSetAt { get; set; }
    /// <summary>The sum of the achieved quantities of the reviewed progress reports.</summary>
    public decimal? AchievedQuantity { get; set; }
    public DateOnly? ActualStart { get; set; }
    public DateOnly? ActualEnd { get; set; }
    public bool AtRisk { get; set; }
}

/// <summary>A week (Sunday to Thursday; WeekStart is the Sunday) a budget line is planned in. IsBaseline rows are the saved baseline.</summary>
public partial class ActivityWeek
{
    public int WeekId { get; set; }
    public int? BudgetLineId { get; set; }
    public int? TrackedLineId { get; set; }
    /// <summary>The line key of the app (see <see cref="LineKeys"/>): the budget line, or minus the tracked line (alter_35).</summary>
    public int LineKey => LineKeys.Of(BudgetLineId, TrackedLineId);
    public DateOnly WeekStart { get; set; }
    public decimal? PlannedQuantity { get; set; }
    public int? LocationId { get; set; }
    public string? Note { get; set; }
    public bool IsBaseline { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>A weekly or monthly progress report of a team member, reviewed by their supervisor.</summary>
public partial class ActivityReport
{
    public int ReportId { get; set; }
    public int ProjectId { get; set; }
    /// <summary>Week or Month.</summary>
    public string PeriodKind { get; set; } = "Week";
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public int WrittenById { get; set; }
    /// <summary>Draft, Submitted, Reviewed or Returned.</summary>
    public string Status { get; set; } = "Draft";
    public DateTime? SubmittedAt { get; set; }
    public int? ReviewedById { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewComment { get; set; }
    public string? Narrative { get; set; }
    public DateTime CreatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

public partial class ActivityReportLine
{
    public int ReportLineId { get; set; }
    public int ReportId { get; set; }
    public int? BudgetLineId { get; set; }
    public int? TrackedLineId { get; set; }
    /// <summary>The line key of the app (see <see cref="LineKeys"/>): the budget line, or minus the tracked line (alter_35).</summary>
    public int LineKey => LineKeys.Of(BudgetLineId, TrackedLineId);
    public decimal? AchievedQuantity { get; set; }
    public string? Narrative { get; set; }
    /// <summary>The line's status when the report was submitted.</summary>
    public string? StatusAtTime { get; set; }
}

/// <summary>A note on a budget line (BudgetLineId set, the groups empty) or on a budget group (its path).</summary>
public partial class ActivityNote
{
    public int NoteId { get; set; }
    public int ProjectId { get; set; }
    public int? BudgetLineId { get; set; }
    public int? TrackedLineId { get; set; }
    /// <summary>The line key of the app (see <see cref="LineKeys"/>): the budget line, or minus the tracked line (alter_35).</summary>
    public int LineKey => LineKeys.Of(BudgetLineId, TrackedLineId);
    public string BudgetGroup { get; set; } = "";
    public string BudgetGroup2 { get; set; } = "";
    public string BudgetGroup3 { get; set; } = "";
    public string Body { get; set; } = "";
    public int WrittenById { get; set; }
    public DateTime WrittenAt { get; set; }
    public DateTime? EditedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

/// <summary>An employee who follows a project, with their role on it and their supervisor.</summary>
public partial class ProjectTeamMember
{
    public int TeamMemberId { get; set; }
    public int ProjectId { get; set; }
    public int UserId { get; set; }
    public string? TeamRole { get; set; }
    public int? SupervisorUserId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool IsActive { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

/// <summary>
/// Who follows what: a budget line (BudgetLineId set, the groups empty), or a budget group given by its path
/// (the group levels down to the one followed, "" below it).
/// </summary>
public partial class ActivityFollower
{
    public int FollowerId { get; set; }
    public int ProjectId { get; set; }
    public int UserId { get; set; }
    public int? BudgetLineId { get; set; }
    public int? TrackedLineId { get; set; }
    /// <summary>The line key of the app (see <see cref="LineKeys"/>): the budget line, or minus the tracked line (alter_35).</summary>
    public int LineKey => LineKeys.Of(BudgetLineId, TrackedLineId);
    public string BudgetGroup { get; set; } = "";
    public string BudgetGroup2 { get; set; } = "";
    public string BudgetGroup3 { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

/// <summary>The view vActivityProcurement: the documents on one budget line and the furthest stage they reached.</summary>
public partial class vActivityProcurement
{
    public int BudgetLineId { get; set; }
    public int PrCount { get; set; }
    public int PoCount { get; set; }
    public int GrCount { get; set; }
    public int PvCount { get; set; }
    public int SettlementCount { get; set; }
    public decimal OpenPrEstimate { get; set; }
    public DateOnly? LastDocumentDate { get; set; }
    public string FurthestStage { get; set; } = "None";
}

// ------------------------------------------------------------ step 3 (alter_30): issues, risks and action points

/// <summary>
/// An issue, risk or action point on a budget line (BudgetLineId), a budget group (the group path) or the whole project (neither).
/// CurrentHolderId is the person who must act next (the supervisor of the person who raised it, or higher after an escalation);
/// OwnerUserId is the person who fixes it.
/// </summary>
public partial class ActivityIssue
{
    public int IssueId { get; set; }
    public string IssueNumber { get; set; } = null!;
    public int ProjectId { get; set; }
    public int? BudgetLineId { get; set; }
    public int? TrackedLineId { get; set; }
    /// <summary>The line key of the app (see <see cref="LineKeys"/>): the budget line, or minus the tracked line (alter_35).</summary>
    public int LineKey => LineKeys.Of(BudgetLineId, TrackedLineId);
    public string BudgetGroup { get; set; } = "";
    public string BudgetGroup2 { get; set; } = "";
    public string BudgetGroup3 { get; set; } = "";
    /// <summary>Issue, Risk or ActionPoint.</summary>
    public string IssueType { get; set; } = "Issue";
    public string Category { get; set; } = "Other";
    /// <summary>Low, Medium, High or Critical.</summary>
    public string Severity { get; set; } = "Medium";
    /// <summary>Risks only: Low, Medium or High.</summary>
    public string? Likelihood { get; set; }
    public string Title { get; set; } = null!;
    public string? Description { get; set; }
    public int RaisedById { get; set; }
    public DateTime RaisedAt { get; set; }
    public int? OwnerUserId { get; set; }
    public int? CurrentHolderId { get; set; }
    public DateOnly? DueDate { get; set; }
    public string Status { get; set; } = "Open";
    public int EscalationLevel { get; set; }
    public string? Resolution { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public int? ResolvedById { get; set; }
    public DateTime? ClosedAt { get; set; }
    public int? ClosedById { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

/// <summary>A comment on an issue; StatusChangedTo is set when the comment changed the status. CreatedById null = the app.</summary>
public partial class ActivityIssueComment
{
    public int CommentId { get; set; }
    public int IssueId { get; set; }
    public string Body { get; set; } = null!;
    public int? CreatedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? StatusChangedTo { get; set; }
}

/// <summary>A person a comment asks to look.</summary>
public partial class ActivityIssueMention
{
    public int CommentId { get; set; }
    public int UserId { get; set; }
}

/// <summary>A file of an issue.</summary>
public partial class IssueAttachment
{
    public int AttachmentId { get; set; }
    public int IssueId { get; set; }
    public string FileName { get; set; } = null!;
    public string FilePath { get; set; } = null!;
    public int UploadedById { get; set; }
    public DateTime UploadedAt { get; set; }
    /// <summary>"File" or "Voice" (alter_33).</summary>
    public string Kind { get; set; } = "File";
    public string? MimeType { get; set; }
    public short? DurationSeconds { get; set; }
    public int? SizeBytes { get; set; }
    /// <summary>The comment a voice note belongs to.</summary>
    public int? CommentId { get; set; }
    public bool IsVoice => Kind == "Voice";
}

/// <summary>Someone listened to a voice note past half of it (alter_33).</summary>
public partial class IssueVoiceListen
{
    public int ListenId { get; set; }
    public int AttachmentId { get; set; }
    public int UserId { get; set; }
    public DateTime ListenedAt { get; set; }
}

// ------------------------------------------------------------ step 4 (alter_31): monthly snapshots and reporting settings

/// <summary>
/// A month of a project frozen for the donor report (the DIP). A frozen month is never changed: freezing it again makes a new
/// version (Version + 1, with a reason) and the old one stays readable with IsCurrent = false.
/// </summary>
public partial class ActivitySnapshot
{
    public int SnapshotId { get; set; }
    public int ProjectId { get; set; }
    /// <summary>The first day of the month.</summary>
    public DateOnly Month { get; set; }
    public int Version { get; set; } = 1;
    public bool IsCurrent { get; set; } = true;
    public int FrozenById { get; set; }
    public DateTime FrozenAt { get; set; }
    public string? Note { get; set; }
    /// <summary>Why the month was frozen again (version 2 and later).</summary>
    public string? Reason { get; set; }
}

/// <summary>
/// A copied row of a snapshot: a budget line (RowLevel 0) or a group row (RowLevel 1 = output, 2 = activity, 3 = sub-activity).
/// It is also built, without saving, for the live (not frozen) export.
/// </summary>
public partial class ActivitySnapshotLine
{
    public int SnapshotLineId { get; set; }
    public int SnapshotId { get; set; }
    public int SortOrder { get; set; }
    public byte RowLevel { get; set; }
    public byte Depth { get; set; }
    public int? BudgetLineId { get; set; }
    /// <summary>alter_35: a tracked line (no budget line).</summary>
    public int? TrackedLineId { get; set; }
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public string SubActivity { get; set; } = "";
    public string Currency { get; set; } = "";
    public decimal? Target { get; set; }
    public string? Unit { get; set; }
    public decimal? Achieved { get; set; }
    public decimal? Approved { get; set; }
    public decimal? Committed { get; set; }
    public decimal? Spent { get; set; }
    public string? Stage { get; set; }
    public string? PrNumber { get; set; }
    public DateOnly? PrDate { get; set; }
    public decimal? PrAmount { get; set; }
    public string? PrStatus { get; set; }
    public int PrMore { get; set; }
    public string? PoNumber { get; set; }
    public DateOnly? PoDate { get; set; }
    public decimal? PoAmount { get; set; }
    public string? PoStatus { get; set; }
    public int PoMore { get; set; }
    public string Status { get; set; } = "NotPlanned";
    public string? StatusReason { get; set; }
    public bool AtRisk { get; set; }
    public string? Followers { get; set; }
    public string? Narratives { get; set; }
    public int OpenIssues { get; set; }
    public string? IssueTitles { get; set; }
    public string? PlannedWeeks { get; set; }
    public string? DoneWeeks { get; set; }
    public string? OutOfPlan { get; set; }
    /// <summary>
    /// alter_32: the linked indicators of the row (latest actual against the target). Not in the EF model, so that the snapshots
    /// still open on a database without alter_32: ActivitySnapshotService reads and writes it with SQL when the column is there.
    /// </summary>
    public string? IndicatorProgress { get; set; }
}

/// <summary>Per project: weekly or monthly progress reports, and whether reminders are sent. No row = weekly, reminders on.</summary>
public partial class ActivityProjectSetting
{
    public int ProjectId { get; set; }
    /// <summary>Week or Month.</summary>
    public string ReportPeriod { get; set; } = "Week";
    public bool RemindersOn { get; set; } = true;
    public int? UpdatedById { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// ------------------------------------------------------------ alter_35: tracked lines (no budget line)

/// <summary>
/// A line of a project's tracker that has no budget line of its own: an activity followed only in the tracking tools. It may
/// point at a budget line of the same project for reference (that line's money is shown, never counted again). Lines are
/// switched off (IsActive = false), never deleted.
/// </summary>
public partial class ProjectTrackedLine
{
    public int TrackedLineId { get; set; }
    public int ProjectId { get; set; }
    public string Code { get; set; } = "";
    public string Description { get; set; } = "";
    public string BudgetGroup { get; set; } = "";
    public string BudgetGroup2 { get; set; } = "";
    public string BudgetGroup3 { get; set; } = "";
    public int? BudgetLineId { get; set; }
    public decimal? TargetQuantity { get; set; }
    public int? UnitId { get; set; }
    public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
    public int? MigratedFromNodeId { get; set; }
    public int CreatedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

/// <summary>
/// The app's one number for a line of the tracker (alter_35): a budget line is its BudgetLineId (above 0), a tracked line is
/// minus its TrackedLineId (below 0). Only the app uses it; in the database each table has the two columns BudgetLineId and
/// TrackedLineId, with a rule that only one is set.
/// </summary>
public static class LineKeys
{
    public static int Of(int? budgetLineId, int? trackedLineId) => budgetLineId ?? (trackedLineId is int t ? -t : 0);
    public static int? Budget(int key) => key > 0 ? key : null;
    public static int? Tracked(int key) => key < 0 ? -key : null;
    public static bool IsTracked(int key) => key < 0;
}

/// <summary>A row that belongs to a budget line or a tracked line (alter_35): at most one of the two is set.</summary>
public interface ILineRef
{
    int? BudgetLineId { get; }
    int? TrackedLineId { get; }
}

public partial class ActivityTracking : ILineRef { }
public partial class ActivityWeek : ILineRef { }
public partial class ActivityReportLine : ILineRef { }
public partial class ActivityNote : ILineRef { }
public partial class ActivityFollower : ILineRef { }
public partial class ActivityIssue : ILineRef { }
public partial class ActivitySnapshotLine : ILineRef { }
