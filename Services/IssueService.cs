using System.Globalization;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Activity tracking, step 3 (alter_30): issues, risks and action points, with escalation. For REPORTING ONLY: nothing here
// changes accounts, budget amounts or documents.
//
// The flow: a team member raises an issue; it goes to their supervisor on the project team (the holder). The holder accepts it,
// names the owner and the due date. The owner works on it and resolves it; the person who raised it or the holder closes it, or
// reopens it. Past its due date an open issue goes up one level: to the holder's own supervisor on the team, or to the project
// managers on the team. Every status change, assignment and escalation is a comment of the issue and a row of the audit log.

/// <summary>Names, labels and rules of issues.</summary>
public static class IssueTexts
{
    public static readonly string[] Types = ["Issue", "Risk", "ActionPoint"];
    public static readonly string[] Categories =
        ["ProcurementDelay", "FinanceCash", "AccessSecurity", "PartnerCoordination", "SuppliesStock", "StaffingHR", "DonorApproval", "Community", "Other"];
    public static readonly string[] Severities = ["Low", "Medium", "High", "Critical"];
    public static readonly string[] Likelihoods = ["Low", "Medium", "High"];
    /// <remarks>WithPM (alter_40): the holder asked a project manager of the project to take it.</remarks>
    public static readonly string[] Statuses = ["Open", "Accepted", "InProgress", "Waiting", "Escalated", "WithPM", "Resolved", "Closed", "Reopened", "WontFix"];

    /// <summary>The statuses of <see cref="IsOpen"/>, for queries.</summary>
    public static readonly string[] OpenStatuses = ["Open", "Accepted", "InProgress", "Waiting", "Escalated", "WithPM", "Reopened"];
    /// <summary>The statuses of <see cref="AwaitsHolder"/>, for queries.</summary>
    public static readonly string[] AwaitingStatuses = ["Open", "Escalated", "WithPM", "Reopened"];

    /// <summary>Not finished: someone still has to act.</summary>
    public static bool IsOpen(string status) => OpenStatuses.Contains(status);

    /// <summary>Waiting for the holder to accept it.</summary>
    public static bool AwaitsHolder(string status) => AwaitingStatuses.Contains(status);

    /// <summary>Accepted: the owner is working on it.</summary>
    public static bool InHand(string status) => status is "Accepted" or "InProgress" or "Waiting";

    /// <summary>Days to the due date, by severity.</summary>
    public static int DefaultDays(string severity) => severity switch { "Critical" => 2, "High" => 7, "Low" => 30, _ => 14 };

    public static bool IsSerious(string severity) => severity is "High" or "Critical";

    public static string TypeLabel(string t) => t switch { "Risk" => "Risk", "ActionPoint" => "Action point", _ => "Issue" };
    public static string TypeLabelAr(string t) => t switch { "Risk" => "مخاطرة", "ActionPoint" => "إجراء مطلوب", _ => "مشكلة" };

    public static string CategoryLabel(string c) => c switch
    {
        "ProcurementDelay" => "Procurement delay",
        "FinanceCash" => "Finance / cash",
        "AccessSecurity" => "Access / security",
        "PartnerCoordination" => "Partner coordination",
        "SuppliesStock" => "Supplies / stock",
        "StaffingHR" => "Staffing / HR",
        "DonorApproval" => "Donor approval",
        "Community" => "Community",
        _ => "Other"
    };

    public static string CategoryLabelAr(string c) => c switch
    {
        "ProcurementDelay" => "تأخير المشتريات",
        "FinanceCash" => "المالية / السيولة",
        "AccessSecurity" => "الوصول / الأمن",
        "PartnerCoordination" => "التنسيق مع الشركاء",
        "SuppliesStock" => "الإمدادات / المخزون",
        "StaffingHR" => "الموظفون / الموارد البشرية",
        "DonorApproval" => "موافقة المانح",
        "Community" => "المجتمع",
        _ => "أخرى"
    };

    public static string SeverityLabel(string s) => s;
    public static string SeverityLabelAr(string s) => s switch { "Low" => "منخفضة", "High" => "عالية", "Critical" => "حرجة", _ => "متوسطة" };
    public static string SeverityCss(string s) => "iss-sev " + s.ToLowerInvariant();

    public static string StatusLabel(string s) => s switch
    {
        "InProgress" => "In progress",
        "WontFix" => "Won't fix",
        "WithPM" => "With project manager",
        _ => s
    };

    public static string StatusLabelAr(string s) => s switch
    {
        "Open" => "مفتوحة",
        "Accepted" => "مقبولة",
        "InProgress" => "قيد المعالجة",
        "Waiting" => "بانتظار",
        "Escalated" => "مصعّدة",
        "WithPM" => "لدى مدير المشروع",
        "Resolved" => "تم الحل",
        "Closed" => "مغلقة",
        "Reopened" => "أعيد فتحها",
        "WontFix" => "لن تُعالج",
        _ => s
    };

    public static string StatusCss(string s) => "iss-st " + s.ToLowerInvariant();
}

/// <summary>One issue as the board and the lists show it.</summary>
public sealed record IssueCard(ActivityIssue Issue, string ProjectCode, string ProjectName, string Target, string RaisedByName,
                               string? OwnerName, string? HolderName, bool Overdue, int Comments)
{
    public bool IsOpen => IssueTexts.IsOpen(Issue.Status);
}

/// <summary>A comment or a status change of the timeline.</summary>
public sealed record IssueEvent(int CommentId, DateTime At, string Who, string Body, string? StatusChangedTo, List<string> Mentions, int? ById = null);

/// <summary>A person that can be named owner or mentioned.</summary>
public sealed record IssuePerson(int UserId, string Name);

public sealed class IssueBoard
{
    public List<IssueCard> Cards { get; init; } = new();
    /// <summary>The people the user supervises on a project team ("my team").</summary>
    public HashSet<int> MyTeam { get; init; } = new();
    public List<Project> Projects { get; init; } = new();
}

public sealed class IssueDetail
{
    public ActivityIssue Issue { get; init; } = null!;
    public Project Project { get; init; } = null!;
    public string Target { get; init; } = "";
    public string RaisedByName { get; init; } = "";
    public string? OwnerName { get; init; }
    public string? HolderName { get; init; }
    public string? ResolvedByName { get; init; }
    public string? ClosedByName { get; init; }
    public List<IssueEvent> Events { get; init; } = new();
    public List<IssueAttachment> Files { get; init; } = new();
    /// <summary>Voice notes (alter_33): who listened to each, by attachment.</summary>
    public Dictionary<int, List<string>> Listens { get; init; } = new();
    public IEnumerable<IssueAttachment> Documents => Files.Where(f => !f.IsVoice);
    /// <summary>The voice notes of a comment, or (null) those on the issue itself.</summary>
    public IEnumerable<IssueAttachment> Voices(int? commentId) => Files.Where(f => f.IsVoice && f.CommentId == commentId);
    /// <summary>The active project team: possible owners and people to mention.</summary>
    public List<IssuePerson> Team { get; init; } = new();
    public bool Overdue { get; init; }
    public bool Ended { get; init; }

    public bool IsRaiser { get; init; }
    public bool IsHolder { get; init; }
    public bool IsOwner { get; init; }
    public bool MayComment { get; init; }

    private string Status => Issue.Status;
    public bool MayAccept => !Ended && IsHolder && IssueTexts.IsOpen(Status);
    public bool MayWork => !Ended && (IsOwner || IsHolder) && IssueTexts.InHand(Status);
    public bool MayResolve => MayWork;
    /// <summary>Issue escalation is on for the company (alter_39); off: no Escalate, overdue issues stay with their holder.</summary>
    public bool EscalationOn { get; init; }
    /// <summary>A project manager on the team, or whoever may edit the tracker: may give the issue to another team member (escalation off).</summary>
    public bool IsManager { get; init; }
    public bool MayEscalate => EscalationOn && !Ended && (IsRaiser || IsHolder || IsOwner) && IssueTexts.IsOpen(Status);
    public bool MayReassign => !EscalationOn && !Ended && IsManager && IssueTexts.IsOpen(Status);
    public bool MayWontFix => !Ended && IsHolder && IssueTexts.IsOpen(Status);
    /// <summary>The project managers on the team (except the holder): "Ask the project manager" (alter_40).</summary>
    public List<IssuePerson> ManagersToAsk { get; init; } = new();
    /// <summary>The user is a project manager on the project team (by role).</summary>
    public bool IsProjectManager { get; init; }
    /// <summary>The holder, if not a project manager, passes the issue to one (alter_40); never automatic.</summary>
    public bool MayAskPm => !Ended && IsHolder && !IsProjectManager && IssueTexts.IsOpen(Status) && Status != "WithPM";
    public bool MayClose => !Ended && (IsRaiser || IsHolder) && Status == "Resolved";
    public bool MayReopen => !Ended && (IsRaiser || IsHolder) && Status is "Resolved" or "Closed" or "WontFix";
}

/// <summary>A new issue: on a line (its key, alter_35: a budget line or minus a tracked line), a group, or the whole project.</summary>
public sealed record IssueNew(int ProjectId, int? LineKey, GroupPath? Group, string Type, string Category, string Severity,
                              string? Likelihood, string Title, string? Description);

/// <summary>Open issues of a project, for the tracker: per line, and the group issues.</summary>
/// <remarks>LineKey: the line (budget line id, or minus the tracked line id); 0 for a group or the whole project.</remarks>
public sealed record IssueMark(int IssueId, int LineKey, GroupPath? Group, string Severity, DateOnly? DueDate)
{
    public bool Overdue => DueDate < DateOnly.FromDateTime(DateTime.Today);
}

public sealed record IssueCounts(int Open, int Serious, int Overdue);

public sealed class IssueService(IDbContextFactory<ErbDbContext> factory, PageAccess pages, FileStore files, ProjectScope scope)
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 4000;
    public const int MaxCommentLength = 4000;
    public const int MaxResolutionLength = 2000;
    public const int MaxFiles = 10;
    public const string NoticeType = "IS";

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private static bool MissingTable(SqlException ex) => ex.Number is 208 or 207;   // alter_30 (table) or alter_35 (TrackedLineId) not run yet

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string Clip(string? s)
    {
        var t = (s ?? "").Trim();
        return t.Length > 150 ? t[..150] : t;
    }

    // ============================================================ who may see and act

    /// <summary>A user who may edit the tracker sees every issue; others the issues of their project teams and the ones they are part of.</summary>
    private async Task<bool> SeesAllAsync(int userId) => await pages.EditBlockedAsync(userId, AppPages.ActivityTracker) is null;

    private static Task<bool> OnTeamAsync(ErbDbContext db, int projectId, int userId) =>
        db.ProjectTeamMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == userId && m.IsActive);

    /// <summary>
    /// Only on a project the user may see (ProjectScope, alter_34); then the team, the people of the issue and the tracker editors.
    /// Never to someone who received a request to main office made from this issue (alter_40), even with "See all projects", unless
    /// they are on the project team or one of the people of the issue (or the administrator).
    /// </summary>
    private async Task<bool> MaySeeAsync(ErbDbContext db, ActivityIssue i, int userId) =>
        await scope.CanSeeAsync(userId, i.ProjectId) && !await HiddenAsReceiverAsync(db, i, userId)
        && (i.RaisedById == userId || i.OwnerUserId == userId || i.CurrentHolderId == userId
        || await OnTeamAsync(db, i.ProjectId, userId)
        || await (from m in db.ActivityIssueMentions join c in db.ActivityIssueComments on m.CommentId equals c.CommentId
                  where c.IssueId == i.IssueId && m.UserId == userId select m).AnyAsync()
        || await SeesAllAsync(userId));

    private static Task<bool> IsAdminAsync(ErbDbContext db, int userId) =>
        db.Users.AnyAsync(u => u.UserId == userId && u.IsActive && u.Role.RoleName == AppPages.AdminRole);

    /// <summary>
    /// The issues that requests to main office received by the user came from (alter_40): the receiver now, before a reassignment, or anyone who wrote on the request.
    /// Empty for the administrator and before alter_40.
    /// </summary>
    internal static async Task<HashSet<int>> ReceivedSourceIssuesAsync(ErbDbContext db, int userId)
    {
        try
        {
            if (await IsAdminAsync(db, userId)) return new();
            return (await db.MainOfficeRequests.AsNoTracking()
                .Where(r => r.SourceIssueId != null
                            && (r.RecipientId == userId
                                || db.MainOfficeRequestMessages.Any(m => m.RequestId == r.RequestId
                                                                         && (m.ToUserId == userId || m.FromUserId == userId || m.UserId == userId))))
                .Select(r => r.SourceIssueId!.Value).Distinct().ToListAsync()).ToHashSet();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }

    private static async Task<bool> HiddenAsReceiverAsync(ErbDbContext db, ActivityIssue i, int userId) =>
        i.RaisedById != userId && i.OwnerUserId != userId && i.CurrentHolderId != userId
        && (await ReceivedSourceIssuesAsync(db, userId)).Contains(i.IssueId) && !await OnTeamAsync(db, i.ProjectId, userId);

    /// <summary>The issues of the projects the user may see (ProjectScope).</summary>
    private async Task<IQueryable<ActivityIssue>> InScopeAsync(IQueryable<ActivityIssue> issues, int userId)
    {
        var info = await scope.ForUserAsync(userId);
        if (info.All) return issues;
        var ids = info.ProjectIds.ToList();
        return issues.Where(i => ids.Contains(i.ProjectId));
    }

    private static async Task<string?> EndedOnAsync(ErbDbContext db, int projectId)
    {
        var p = await db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.ProjectId == projectId);
        return p is not null && ActivityTrackingService.HasEnded(p) ? $"This project ended on {p.EndDate:dd MMM yyyy}. Its issues can be read but not changed." : null;
    }

    /// <summary>The supervisor of a person on the project team (an active user), or null.</summary>
    private static async Task<int?> SupervisorOnTeamAsync(ErbDbContext db, int projectId, int userId) =>
        await (from m in db.ProjectTeamMembers
               join u in db.Users on m.SupervisorUserId equals u.UserId
               where m.ProjectId == projectId && m.UserId == userId && m.IsActive && u.IsActive
               select (int?)u.UserId).FirstOrDefaultAsync();

    /// <summary>The active project managers on the project team (by the user's role), except the given people.</summary>
    private static async Task<List<int>> ProjectManagersAsync(ErbDbContext db, int projectId, params int?[] except) =>
        (await (from m in db.ProjectTeamMembers
                join u in db.Users on m.UserId equals u.UserId
                join r in db.Roles on u.RoleId equals r.RoleId
                where m.ProjectId == projectId && m.IsActive && u.IsActive && r.RoleName == "Project Manager"
                orderby u.FullName
                select u.UserId).ToListAsync()).Where(id => !except.Contains(id)).ToList();

    private static async Task<string> NameAsync(ErbDbContext db, int? userId) =>
        userId is int id ? await db.Users.AsNoTracking().Where(u => u.UserId == id).Select(u => u.FullName).FirstOrDefaultAsync() ?? "?" : "";

    private static async Task<string> NextNumberAsync(ErbDbContext db, int year)
    {
        var prefix = $"ISS-{year}-";
        var numbers = await db.ActivityIssues.AsNoTracking().Where(i => i.IssueNumber.StartsWith(prefix)).Select(i => i.IssueNumber).ToListAsync();
        var max = numbers.Select(n => int.TryParse(n.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0)
            .DefaultIfEmpty(0).Max();
        return prefix + (max + 1).ToString("D4", CultureInfo.InvariantCulture);
    }

    private static async Task<string> TargetAsync(ErbDbContext db, ActivityIssue i)
    {
        if (i.BudgetLineId is int id)
        {
            var b = await db.BudgetLines.AsNoTracking().Where(x => x.BudgetLineId == id)
                .Select(x => new { x.BudgetCode, x.Description, x.SubActivity }).FirstOrDefaultAsync();
            return b is null ? "" : $"{b.BudgetCode.Trim()} {((b.Description ?? "").Trim() is { Length: > 0 } d ? d : (b.SubActivity ?? "").Trim())}".Trim();
        }
        if (i.TrackedLineId is int tid)   // alter_35
        {
            var p = await db.ProjectTrackedLines.AsNoTracking().Where(x => x.TrackedLineId == tid).Select(x => new { x.Code, x.Description }).FirstOrDefaultAsync();
            return p is null ? "" : $"{p.Code.Trim()} {p.Description.Trim()}".Trim();
        }
        return GroupText(i);
    }

    private static string GroupText(ActivityIssue i)
    {
        var parts = new[] { i.BudgetGroup, i.BudgetGroup2, i.BudgetGroup3 }.Where(g => g.Length > 0).ToList();
        return parts.Count == 0 ? "Whole project" : string.Join(" > ", parts);
    }

    // ============================================================ notices and history

    /// <summary>
    /// A notice in the Inbox of each person (alter_27's WorkflowNotices, DocType 'IS'), except the one who acted, and only to the people
    /// who may see the project (ProjectScope): someone who left the team gets no more notices of it.
    /// </summary>
    private static async Task NotifyAsync(ErbDbContext db, ActivityIssue i, string message, int? actorId, IEnumerable<int?> people)
    {
        var text = message;   // the Inbox shows the issue number in its own column
        if (text.Length > 500) text = text[..499] + "…";
        var now = DateTime.Now;
        var candidates = people.Where(p => p is not null && p != actorId).Select(p => p!.Value).Distinct().ToList();
        var allowed = await ProjectScope.WhoSeesAsync(db, i.ProjectId, candidates);
        foreach (var userId in candidates.Where(allowed.Contains))
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO dbo.WorkflowNotices (UserId, InstanceId, DocType, DocumentId, Message, CreatedAt)
                VALUES ({0}, NULL, {1}, {2}, {3}, {4});
                """, userId, NoticeType, i.IssueId, text, now);
    }

    private static void Audit(ErbDbContext db, ActivityIssue i, string action, string? before, string? after, int? actorId) =>
        db.AuditLogs.Add(new AuditLog
        {
            TableName = "ActivityIssues", RecordId = i.IssueId, Action = action, OldValue = before, NewValue = after,
            ChangedById = actorId, ChangedAt = DateTime.Now
        });

    private static ActivityIssueComment Comment(ActivityIssue i, string body, int? actorId, string? status)
    {
        var text = body.Trim();
        if (text.Length > MaxCommentLength) text = text[..MaxCommentLength];
        return new ActivityIssueComment { IssueId = i.IssueId, Body = text, CreatedById = actorId, CreatedAt = DateTime.Now, StatusChangedTo = status };
    }

    // ============================================================ reading

    /// <summary>The issues the user may see, newest first.</summary>
    public async Task<IssueBoard> GetBoardAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            // only the projects the user may see (ProjectScope); in them, as before: the tracker editors all issues, the team its
            // project's issues, anyone the issues they raised, hold, own or are mentioned in
            var info = await scope.ForUserAsync(userId);
            var all = await SeesAllAsync(userId);
            var teamProjects = await ProjectScope.TeamProjectIds(db, userId).Distinct().ToListAsync();
            var mentioned = await (from m in db.ActivityIssueMentions join c in db.ActivityIssueComments on m.CommentId equals c.CommentId
                                   where m.UserId == userId select c.IssueId).Distinct().ToListAsync();
            var issues = await (await InScopeAsync(db.ActivityIssues.AsNoTracking(), userId))
                .Where(i => all || teamProjects.Contains(i.ProjectId) || i.RaisedById == userId || i.OwnerUserId == userId
                            || i.CurrentHolderId == userId || mentioned.Contains(i.IssueId))
                .OrderByDescending(i => i.IssueId).Take(1000).ToListAsync();
            // alter_40: the issues behind requests the user received stay hidden from them (unless on the team or one of its people)
            if (await ReceivedSourceIssuesAsync(db, userId) is { Count: > 0 } received)
                issues = issues.Where(i => !received.Contains(i.IssueId) || teamProjects.Contains(i.ProjectId)
                                           || i.RaisedById == userId || i.OwnerUserId == userId || i.CurrentHolderId == userId).ToList();
            var myTeam = (await db.ProjectTeamMembers.AsNoTracking().Where(m => m.SupervisorUserId == userId && m.IsActive)
                .Select(m => m.UserId).ToListAsync()).ToHashSet();
            var projectIds = issues.Select(i => i.ProjectId).Union(teamProjects).Distinct().ToList();
            var projects = (await db.Projects.AsNoTracking().Where(p => (all && info.All) || projectIds.Contains(p.ProjectId)).OrderBy(p => p.ProjectCode).ToListAsync())
                .Where(p => info.Can(p.ProjectId)).ToList();
            return new IssueBoard { Cards = await CardsAsync(db, issues), MyTeam = myTeam, Projects = projects };
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new IssueBoard(); }
    }

    private static async Task<List<IssueCard>> CardsAsync(ErbDbContext db, List<ActivityIssue> issues)
    {
        if (issues.Count == 0) return new();
        var projectIds = issues.Select(i => i.ProjectId).Distinct().ToList();
        var projects = await db.Projects.AsNoTracking().Where(p => projectIds.Contains(p.ProjectId))
            .ToDictionaryAsync(p => p.ProjectId, p => new { p.ProjectCode, p.ProjectName });
        var userIds = issues.SelectMany(i => new[] { (int?)i.RaisedById, i.OwnerUserId, i.CurrentHolderId }).Where(x => x is not null)
            .Select(x => x!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var lineIds = issues.Where(i => i.BudgetLineId is not null).Select(i => i.BudgetLineId!.Value).Distinct().ToList();
        var lines = await db.BudgetLines.AsNoTracking().Where(b => lineIds.Contains(b.BudgetLineId))
            .ToDictionaryAsync(b => b.BudgetLineId, b => b.BudgetCode.Trim() + " " + ((b.Description ?? "").Trim() is { Length: > 0 } d ? d : (b.SubActivity ?? "").Trim()));
        var trackedIds = issues.Where(i => i.TrackedLineId is not null).Select(i => i.TrackedLineId!.Value).Distinct().ToList();
        var tracked = trackedIds.Count == 0 ? new Dictionary<int, string>()
            : await db.ProjectTrackedLines.AsNoTracking().Where(p => trackedIds.Contains(p.TrackedLineId))
                .ToDictionaryAsync(p => p.TrackedLineId, p => p.Code.Trim() + " " + p.Description.Trim());
        var ids = issues.Select(i => i.IssueId).ToList();
        var comments = await db.ActivityIssueComments.AsNoTracking().Where(c => ids.Contains(c.IssueId))
            .GroupBy(c => c.IssueId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        var today = Today;
        return issues.Select(i =>
        {
            var p = projects.GetValueOrDefault(i.ProjectId);
            return new IssueCard(i, p?.ProjectCode.Trim() ?? "", p?.ProjectName ?? "",
                i.BudgetLineId is int l ? lines.GetValueOrDefault(l, "")!.Trim() : i.TrackedLineId is int tl ? tracked.GetValueOrDefault(tl, "")!.Trim() : GroupText(i),
                names.GetValueOrDefault(i.RaisedById, "?"),
                i.OwnerUserId is int o ? names.GetValueOrDefault(o) : null,
                i.CurrentHolderId is int h ? names.GetValueOrDefault(h) : null,
                IssueTexts.IsOpen(i.Status) && i.DueDate < today,
                comments.GetValueOrDefault(i.IssueId));
        }).ToList();
    }

    /// <summary>The open issues where it is the user's turn: to accept (holder), to work on (owner) or to close (raised by them, resolved).</summary>
    public async Task<List<IssueCard>> GetWaitingForMeAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            var issues = await (await InScopeAsync(db.ActivityIssues.AsNoTracking(), userId))
                .Where(i => (i.CurrentHolderId == userId && IssueTexts.AwaitingStatuses.Contains(i.Status))
                            || (i.OwnerUserId == userId && (i.Status == "Accepted" || i.Status == "InProgress" || i.Status == "Waiting"))
                            || (i.RaisedById == userId && i.Status == "Resolved"))
                .ToListAsync();
            var cards = await CardsAsync(db, issues);
            return cards.OrderByDescending(c => c.Overdue).ThenByDescending(c => Array.IndexOf(IssueTexts.Severities, c.Issue.Severity))
                .ThenBy(c => c.Issue.DueDate ?? DateOnly.MaxValue).ToList();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }

    /// <summary>How many issues wait for the user (the menu count).</summary>
    public async Task<int> GetWaitingCountAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            return await (await InScopeAsync(db.ActivityIssues, userId)).CountAsync(i =>
                (i.CurrentHolderId == userId && IssueTexts.AwaitingStatuses.Contains(i.Status))
                || (i.OwnerUserId == userId && (i.Status == "Accepted" || i.Status == "InProgress" || i.Status == "Waiting"))
                || (i.RaisedById == userId && i.Status == "Resolved"));
        }
        catch (SqlException ex) when (MissingTable(ex)) { return 0; }
    }

    /// <summary>The open issues of a project (for the tracker's at-risk flags and counts). Empty before alter_30.</summary>
    public static async Task<List<IssueMark>> OpenMarksAsync(ErbDbContext db, int projectId)
    {
        try
        {
            var rows = await db.ActivityIssues.AsNoTracking()
                .Where(i => i.ProjectId == projectId && IssueTexts.OpenStatuses.Contains(i.Status))
                .Select(i => new { i.IssueId, i.BudgetLineId, i.TrackedLineId, i.BudgetGroup, i.BudgetGroup2, i.BudgetGroup3, i.Severity, i.DueDate }).ToListAsync();
            return rows.Select(r => new IssueMark(r.IssueId, LineKeys.Of(r.BudgetLineId, r.TrackedLineId),
                r.BudgetLineId is null && r.TrackedLineId is null && (r.BudgetGroup + r.BudgetGroup2 + r.BudgetGroup3).Length > 0
                    ? new GroupPath(r.BudgetGroup, r.BudgetGroup2, r.BudgetGroup3) : null,
                r.Severity, r.DueDate)).ToList();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }

    /// <summary>The issues of a line (lineId) or a group (path) of a project, open first.</summary>
    public async Task<List<IssueCard>> GetForTargetAsync(int projectId, int? lineId, GroupPath? group, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return new();
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            var q = db.ActivityIssues.AsNoTracking().Where(i => i.ProjectId == projectId);
            if (lineId is int id) q = q.OfLine(id);
            else if (group is { } g) q = q.Where(i => i.BudgetLineId == null && i.TrackedLineId == null && i.BudgetGroup == g.G1 && i.BudgetGroup2 == g.G2 && i.BudgetGroup3 == g.G3);
            else q = q.Where(i => i.BudgetLineId == null && i.TrackedLineId == null && i.BudgetGroup == "" && i.BudgetGroup2 == "" && i.BudgetGroup3 == "");
            var cards = await CardsAsync(db, await q.ToListAsync());
            return cards.OrderByDescending(c => c.IsOpen).ThenByDescending(c => c.Overdue).ThenByDescending(c => c.Issue.IssueId).ToList();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }

    /// <summary>Open issues of a project that the person raised or owns (the report writer's update boxes).</summary>
    public async Task<List<IssueCard>> GetOpenOfPersonAsync(int projectId, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return new();
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            var issues = await db.ActivityIssues.AsNoTracking()
                .Where(i => i.ProjectId == projectId && (i.RaisedById == userId || i.OwnerUserId == userId)
                            && IssueTexts.OpenStatuses.Contains(i.Status))
                .OrderBy(i => i.IssueId).ToListAsync();
            return await CardsAsync(db, issues);
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }

    public static IssueCounts Count(IEnumerable<IssueCard> cards)
    {
        var open = cards.Where(c => c.IsOpen).ToList();
        return new IssueCounts(open.Count, open.Count(c => IssueTexts.IsSerious(c.Issue.Severity)), open.Count(c => c.Overdue));
    }

    /// <summary>True when the issue exists but its project is not one the user may see (the page then says "No access").</summary>
    public async Task<bool> OutOfScopeAsync(int issueId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            var projectId = await db.ActivityIssues.AsNoTracking().Where(i => i.IssueId == issueId).Select(i => (int?)i.ProjectId).FirstOrDefaultAsync();
            return projectId is int p && !await scope.CanSeeAsync(userId, p);
        }
        catch (SqlException ex) when (MissingTable(ex)) { return false; }
    }

    public async Task<IssueDetail?> GetAsync(int issueId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var i = await db.ActivityIssues.AsNoTracking().FirstOrDefaultAsync(x => x.IssueId == issueId);
        if (i is null || !await MaySeeAsync(db, i, userId)) return null;
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.ProjectId == i.ProjectId);
        var comments = await (from c in db.ActivityIssueComments.AsNoTracking()
                              join u in db.Users on c.CreatedById equals u.UserId into us
                              from u in us.DefaultIfEmpty()
                              where c.IssueId == issueId
                              orderby c.CreatedAt, c.CommentId
                              select new { c, Who = u == null ? "The app" : u.FullName }).ToListAsync();
        var commentIds = comments.Select(x => x.c.CommentId).ToList();
        var mentions = await (from m in db.ActivityIssueMentions.AsNoTracking()
                              join u in db.Users on m.UserId equals u.UserId
                              where commentIds.Contains(m.CommentId)
                              select new { m.CommentId, u.FullName }).ToListAsync();
        var team = await (from m in db.ProjectTeamMembers.AsNoTracking()
                          join u in db.Users on m.UserId equals u.UserId
                          where m.ProjectId == i.ProjectId && m.IsActive && u.IsActive
                          orderby u.FullName
                          select new IssuePerson(u.UserId, u.FullName)).ToListAsync();
        var onTeam = team.Any(t => t.UserId == userId);
        var managers = await ProjectManagersAsync(db, i.ProjectId);
        var ended = ActivityTrackingService.HasEnded(project);
        var involved = i.RaisedById == userId || i.OwnerUserId == userId || i.CurrentHolderId == userId
                       || mentions.Count > 0 && await db.ActivityIssueMentions.AnyAsync(m => commentIds.Contains(m.CommentId) && m.UserId == userId);
        return new IssueDetail
        {
            Issue = i, Project = project, Target = await TargetAsync(db, i),
            RaisedByName = await NameAsync(db, i.RaisedById),
            OwnerName = i.OwnerUserId is null ? null : await NameAsync(db, i.OwnerUserId),
            HolderName = i.CurrentHolderId is null ? null : await NameAsync(db, i.CurrentHolderId),
            ResolvedByName = i.ResolvedById is null ? null : await NameAsync(db, i.ResolvedById),
            ClosedByName = i.ClosedById is null ? null : await NameAsync(db, i.ClosedById),
            Events = comments.Select(x => new IssueEvent(x.c.CommentId, x.c.CreatedAt, x.Who, x.c.Body, x.c.StatusChangedTo,
                mentions.Where(m => m.CommentId == x.c.CommentId).Select(m => m.FullName).ToList(), x.c.CreatedById)).ToList(),
            Files = await db.IssueAttachments.AsNoTracking().Where(f => f.IssueId == issueId).OrderBy(f => f.AttachmentId).ToListAsync(),
            Listens = (await (from l in db.IssueVoiceListens.AsNoTracking()
                              join f in db.IssueAttachments on l.AttachmentId equals f.AttachmentId
                              join u in db.Users on l.UserId equals u.UserId
                              where f.IssueId == issueId
                              orderby l.ListenedAt
                              select new { l.AttachmentId, u.FullName }).ToListAsync())
                .GroupBy(x => x.AttachmentId).ToDictionary(g => g.Key, g => g.Select(x => x.FullName).ToList()),
            Team = team,
            EscalationOn = await EscalationOnAsync(),
            IsManager = await IsManagerAsync(db, i.ProjectId, userId),
            IsProjectManager = (await ProjectManagersAsync(db, i.ProjectId)).Contains(userId),
            ManagersToAsk = team.Where(p => managers.Contains(p.UserId) && p.UserId != i.CurrentHolderId).ToList(),
            Overdue = IssueTexts.IsOpen(i.Status) && i.DueDate < Today,
            Ended = ended,
            IsRaiser = i.RaisedById == userId,
            IsHolder = i.CurrentHolderId == userId,
            IsOwner = i.OwnerUserId == userId,
            MayComment = !ended && (involved || onTeam || await SeesAllAsync(userId))
        };
    }

    // ============================================================ raising

    /// <summary>
    /// Raises an issue. Active members of the project team may, and whoever may edit the tracker. It goes to the raiser's supervisor
    /// on the team, or to the team's project managers when there is none.
    /// </summary>
    public async Task<(Result Result, int IssueId)> RaiseAsync(IssueNew e, int userId)
    {
        var title = Clean(e.Title);
        if (title is null) return (Result.Fail("Give the issue a short title."), 0);
        if (title.Length > MaxTitleLength) return (Result.Fail($"The title can have at most {MaxTitleLength} characters."), 0);
        var description = Clean(e.Description);
        if (description?.Length > MaxDescriptionLength) return (Result.Fail($"The description can have at most {MaxDescriptionLength} characters."), 0);
        if (!IssueTexts.Types.Contains(e.Type)) return (Result.Fail("Choose the type."), 0);
        if (!IssueTexts.Categories.Contains(e.Category)) return (Result.Fail("Choose the category."), 0);
        if (!IssueTexts.Severities.Contains(e.Severity)) return (Result.Fail("Choose the severity."), 0);
        var likelihood = e.Type == "Risk" ? e.Likelihood : null;
        if (e.Type == "Risk" && !IssueTexts.Likelihoods.Contains(likelihood ?? "")) return (Result.Fail("Choose how likely the risk is."), 0);

        await using var db = await factory.CreateDbContextAsync();
        if (await EndedOnAsync(db, e.ProjectId) is { } ended) return (Result.Fail(ended), 0);
        if (!await db.Projects.AnyAsync(p => p.ProjectId == e.ProjectId)) return (Result.Fail("Choose the project."), 0);
        if (await scope.BlockedAsync(userId, e.ProjectId) is { } noAccess) return (noAccess, 0);
        if (!await OnTeamAsync(db, e.ProjectId, userId) && !await SeesAllAsync(userId))
            return (Result.Fail("Only members of the project team (and those who may edit the tracker) can raise issues."), 0);

        var issue = new ActivityIssue
        {
            ProjectId = e.ProjectId, IssueType = e.Type, Category = e.Category, Severity = e.Severity, Likelihood = likelihood,
            Title = title, Description = description, RaisedById = userId, RaisedAt = DateTime.Now, Status = "Open",
            DueDate = Today.AddDays(IssueTexts.DefaultDays(e.Severity))
        };
        if (e.LineKey is int lineId and not 0)
        {
            if (await TrackLines.OneAsync(db, e.ProjectId, lineId) is null) return (Result.Fail(TrackLines.NotInProject), 0);
            issue.BudgetLineId = LineKeys.Budget(lineId);
            issue.TrackedLineId = LineKeys.Tracked(lineId);
        }
        else if (e.Group is { } g)
        {
            issue.BudgetGroup = Clip(g.G1);
            issue.BudgetGroup2 = Clip(g.G2);
            issue.BudgetGroup3 = Clip(g.G3);
        }

        var holder = await SupervisorOnTeamAsync(db, e.ProjectId, userId);
        if (holder is null && await ProjectManagersAsync(db, e.ProjectId, userId) is { Count: > 0 } managers) holder = managers[0];
        if (holder is null)
            return (Result.Fail("Nobody on the project team can receive this issue: set your supervisor on the Project team page (or add a project manager to the team)."), 0);
        issue.CurrentHolderId = holder;

        await using var tx = await db.Database.BeginTransactionAsync();
        issue.IssueNumber = await NextNumberAsync(db, DateTime.Now.Year);
        db.ActivityIssues.Add(issue);
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);
        var holderName = await NameAsync(db, holder);
        db.ActivityIssueComments.Add(Comment(issue, $"Raised the {IssueTexts.TypeLabel(issue.IssueType).ToLowerInvariant()} and gave it to {holderName}.", userId, "Open"));
        Audit(db, issue, "Raise", null, $"{issue.Severity} {issue.IssueType}: {title} | holder {holderName} | due {issue.DueDate:yyyy-MM-dd}", userId);
        await NotifyAsync(db, issue, $"{await NameAsync(db, userId)} raised \"{title}\" ({issue.Severity}). It waits for you to accept it.", userId, [holder]);
        saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);
        await tx.CommitAsync();
        return (Result.Success(), issue.IssueId);
    }

    // ============================================================ acting on an issue

    private sealed record Ctx(ErbDbContext Db, ActivityIssue Issue, int UserId);

    /// <summary>Loads the issue for a change: it exists, it was not changed meanwhile and its project has not ended.</summary>
    private async Task<Result> ActAsync(int issueId, byte[] rowVersion, int userId, Func<Ctx, Task<Result>> action)
    {
        await using var db = await factory.CreateDbContextAsync();
        var issue = await db.ActivityIssues.FirstOrDefaultAsync(i => i.IssueId == issueId);
        if (issue is null) return Result.Fail("This issue no longer exists.");
        if (await scope.BlockedAsync(userId, issue.ProjectId) is { } noAccess) return noAccess;
        if (await EndedOnAsync(db, issue.ProjectId) is { } ended) return Result.Fail(ended);
        if (!issue.RowVersion.SequenceEqual(rowVersion)) return Result.Fail("Someone changed this issue meanwhile. Reload the page and try again.");
        db.Entry(issue).Property(i => i.RowVersion).OriginalValue = rowVersion;
        await using var tx = await db.Database.BeginTransactionAsync();
        var result = await action(new Ctx(db, issue, userId));
        if (!result.Ok) return result;
        result = await db.TrySaveAsync();
        if (result.Ok) await tx.CommitAsync();
        return result;
    }

    /// <summary>A comment, optionally moving an accepted issue to In progress or Waiting (owner or holder), and naming people to notify.</summary>
    public Task<Result> CommentAsync(int issueId, string? body, string? newStatus, IReadOnlyCollection<int> mentions, byte[] rowVersion, int userId) =>
        ActAsync(issueId, rowVersion, userId, async c =>
        {
            var text = Clean(body);
            if (text is null) return Result.Fail("Write the comment first.");
            if (text.Length > MaxCommentLength) return Result.Fail($"A comment can have at most {MaxCommentLength} characters.");
            var i = c.Issue;
            var detail = await GetAsync(i.IssueId, c.UserId);
            if (detail is null || !detail.MayComment) return Result.Fail("Only the project team and the people of this issue can comment on it.");
            string? status = null;
            if (newStatus is { Length: > 0 } && newStatus != i.Status)
            {
                if (newStatus is not ("InProgress" or "Waiting") || !detail.MayWork)
                    return Result.Fail("Only the owner or the holder of an accepted issue can mark it in progress or waiting.");
                Audit(c.Db, i, "Status", i.Status, newStatus, c.UserId);
                i.Status = status = newStatus;
            }
            var comment = Comment(i, text, c.UserId, status);
            c.Db.ActivityIssueComments.Add(comment);
            var saved = await c.Db.TrySaveAsync();
            if (!saved.Ok) return saved;
            var people = mentions.Distinct().ToList();
            if (people.Count > 0)
            {
                var valid = await c.Db.Users.Where(u => people.Contains(u.UserId) && u.IsActive).Select(u => u.UserId).ToListAsync();
                foreach (var m in valid) c.Db.ActivityIssueMentions.Add(new ActivityIssueMention { CommentId = comment.CommentId, UserId = m });
                await NotifyAsync(c.Db, i, $"{await NameAsync(c.Db, c.UserId)} mentioned you: \"{Short(text)}\"", c.UserId, valid.Select(v => (int?)v));
            }
            var others = new[] { (int?)i.RaisedById, i.OwnerUserId, i.CurrentHolderId }.Where(p => p is not null && !people.Contains(p.Value));
            await NotifyAsync(c.Db, i, status is null
                ? $"{await NameAsync(c.Db, c.UserId)} commented: \"{Short(text)}\""
                : $"{await NameAsync(c.Db, c.UserId)} set it to {IssueTexts.StatusLabel(status)}: \"{Short(text)}\"", c.UserId, others);
            return Result.Success();
        });

    private static string Short(string s) => s.Length > 120 ? s[..119] + "…" : s;

    /// <summary>
    /// The holder accepts the issue (or, once accepted, changes the owner or the due date): an owner from the project team, a due
    /// date not in the past, and the severity (a change needs a comment).
    /// </summary>
    public Task<Result> AcceptAsync(int issueId, int ownerId, DateOnly? dueDate, string severity, string? comment, byte[] rowVersion, int userId) =>
        ActAsync(issueId, rowVersion, userId, async c =>
        {
            var i = c.Issue;
            if (i.CurrentHolderId != c.UserId || !IssueTexts.IsOpen(i.Status)) return Result.Fail("Only the person holding an open issue can accept or assign it.");
            if (!IssueTexts.Severities.Contains(severity)) return Result.Fail("Choose the severity.");
            var note = Clean(comment);
            if (severity != i.Severity && note is null) return Result.Fail("Say why the severity changes.");
            if (note?.Length > MaxCommentLength) return Result.Fail($"A comment can have at most {MaxCommentLength} characters.");
            var due = dueDate ?? Today.AddDays(IssueTexts.DefaultDays(severity));
            if (due < Today) return Result.Fail("The due date cannot be in the past.");
            if (ownerId != c.UserId && !await c.Db.ProjectTeamMembers.AnyAsync(m => m.ProjectId == i.ProjectId && m.UserId == ownerId && m.IsActive))
                return Result.Fail("The owner must be an active member of the project team.");

            var before = $"{IssueTexts.StatusLabel(i.Status)}; owner {await NameAsync(c.Db, i.OwnerUserId)}; due {i.DueDate:yyyy-MM-dd}; {i.Severity}";
            var accepting = IssueTexts.AwaitsHolder(i.Status);
            var ownerChanged = i.OwnerUserId != ownerId;
            var oldOwner = i.OwnerUserId;
            if (accepting) i.Status = "Accepted";
            i.OwnerUserId = ownerId;
            i.DueDate = due;
            i.Severity = severity;
            var ownerName = await NameAsync(c.Db, ownerId);
            var after = $"{IssueTexts.StatusLabel(i.Status)}; owner {ownerName}; due {due:yyyy-MM-dd}; {severity}";
            if (before == after && note is null) return Result.Fail("Nothing changed.");
            Audit(c.Db, i, accepting ? "Accept" : "Assign", before, after, c.UserId);
            var text = (accepting ? "Accepted" : "Changed the assignment") + $": owner {ownerName}, due {due:dd MMM yyyy}, {severity}." + (note is null ? "" : " " + note);
            c.Db.ActivityIssueComments.Add(Comment(i, text, c.UserId, accepting ? "Accepted" : null));
            if (ownerChanged) await NotifyAsync(c.Db, i, $"You are the owner of \"{i.Title}\", due {due:dd MMM yyyy}.", c.UserId, [ownerId]);
            await NotifyAsync(c.Db, i, $"{(accepting ? "Accepted" : "Re-assigned")} by {await NameAsync(c.Db, c.UserId)}: owner {ownerName}, due {due:dd MMM yyyy}.",
                c.UserId, [i.RaisedById, ownerChanged ? oldOwner : null]);
            return Result.Success();
        });

    /// <summary>Escalates by hand (the raiser, the holder or the owner, with a note). Only while escalation is on (alter_39).</summary>
    public Task<Result> EscalateAsync(int issueId, string? note, byte[] rowVersion, int userId) =>
        ActAsync(issueId, rowVersion, userId, async c =>
        {
            if (!await EscalationOnAsync()) return Result.Fail(EscalationOffText);
            var i = c.Issue;
            if (!IssueTexts.IsOpen(i.Status) || (i.RaisedById != c.UserId && i.CurrentHolderId != c.UserId && i.OwnerUserId != c.UserId))
                return Result.Fail("Only the people of an open issue can escalate it.");
            var why = Clean(note);
            if (why is null) return Result.Fail("Say why the issue is escalated.");
            if (why.Length > MaxCommentLength) return Result.Fail($"A note can have at most {MaxCommentLength} characters.");
            return await EscalateCoreAsync(c.Db, i, c.UserId, why);
        });

    /// <summary>
    /// One level up: the holder's supervisor on the project team; when there is none, the project managers on the team. The issue
    /// becomes Escalated, with a new due date by its severity.
    /// </summary>
    private static async Task<Result> EscalateCoreAsync(ErbDbContext db, ActivityIssue i, int? actorId, string why)
    {
        var from = i.CurrentHolderId ?? i.RaisedById;
        var target = await SupervisorOnTeamAsync(db, i.ProjectId, from);
        if (target is null)
        {
            var managers = await ProjectManagersAsync(db, i.ProjectId, from, i.CurrentHolderId);
            if (managers.Count > 0) target = managers[0];
        }
        var newDue = DateOnly.FromDateTime(DateTime.Today).AddDays(IssueTexts.DefaultDays(i.Severity));
        var fromName = await NameAsync(db, from);
        if (target is null)
        {
            if (actorId is not null) return Result.Fail($"There is nobody above {fromName} on the project team to escalate to. Set a supervisor on the Project team page.");
            // automatic: keep the holder, try again after the new due date
            i.Status = "Escalated";
            i.DueDate = newDue;
            db.ActivityIssueComments.Add(Comment(i, $"Past its due date, but there is nobody above {fromName} on the project team to escalate to. {why}", null, "Escalated"));
            Audit(db, i, "Escalate", fromName, fromName + " (nobody above)", null);
            await NotifyAsync(db, i, $"\"{i.Title}\" is past its due date and could not go higher than {fromName}.", null, [i.CurrentHolderId, i.RaisedById, i.OwnerUserId]);
            return Result.Success();
        }

        var targetName = await NameAsync(db, target);
        var before = $"{IssueTexts.StatusLabel(i.Status)}; holder {fromName}; level {i.EscalationLevel}";
        var previous = i.CurrentHolderId;
        i.EscalationLevel += 1;
        i.CurrentHolderId = target;
        i.Status = "Escalated";
        i.DueDate = newDue;
        Audit(db, i, "Escalate", before, $"Escalated; holder {targetName}; level {i.EscalationLevel}" + (actorId is null ? " (automatic)" : ""), actorId);
        db.ActivityIssueComments.Add(Comment(i, $"Escalated to {targetName} (level {i.EscalationLevel}). {why}", actorId, "Escalated"));
        await NotifyAsync(db, i, $"Escalated to you (level {i.EscalationLevel}): \"{i.Title}\". {Short(why)}", actorId, [target]);
        await NotifyAsync(db, i, $"Escalated to {targetName} (level {i.EscalationLevel}).", actorId, [i.RaisedById, i.OwnerUserId, previous]);
        return Result.Success();
    }

    /// <summary>The owner (or the holder) resolves the issue, saying how.</summary>
    public Task<Result> ResolveAsync(int issueId, string? resolution, byte[] rowVersion, int userId) =>
        ActAsync(issueId, rowVersion, userId, async c =>
        {
            var i = c.Issue;
            if ((i.OwnerUserId != c.UserId && i.CurrentHolderId != c.UserId) || !IssueTexts.InHand(i.Status))
                return Result.Fail("Only the owner or the holder of an accepted issue can resolve it.");
            var text = Clean(resolution);
            if (text is null) return Result.Fail("Say how the issue was resolved.");
            if (text.Length > MaxResolutionLength) return Result.Fail($"The resolution can have at most {MaxResolutionLength} characters.");
            Audit(c.Db, i, "Status", i.Status, "Resolved | " + text, c.UserId);
            i.Status = "Resolved";
            i.Resolution = text;
            i.ResolvedAt = DateTime.Now;
            i.ResolvedById = c.UserId;
            c.Db.ActivityIssueComments.Add(Comment(i, "Resolved: " + text, c.UserId, "Resolved"));
            await NotifyAsync(c.Db, i, $"Resolved by {await NameAsync(c.Db, c.UserId)}. Close it, or reopen it if it is not solved.", c.UserId, [i.RaisedById, i.CurrentHolderId]);
            return Result.Success();
        });

    /// <summary>The raiser or the holder closes a resolved issue.</summary>
    public Task<Result> CloseAsync(int issueId, string? comment, byte[] rowVersion, int userId) =>
        ActAsync(issueId, rowVersion, userId, async c =>
        {
            var i = c.Issue;
            if ((i.RaisedById != c.UserId && i.CurrentHolderId != c.UserId) || i.Status != "Resolved")
                return Result.Fail("Only the person who raised it or its holder can close a resolved issue.");
            var note = Clean(comment);
            if (note?.Length > MaxCommentLength) return Result.Fail($"A comment can have at most {MaxCommentLength} characters.");
            Audit(c.Db, i, "Status", i.Status, "Closed", c.UserId);
            i.Status = "Closed";
            i.ClosedAt = DateTime.Now;
            i.ClosedById = c.UserId;
            c.Db.ActivityIssueComments.Add(Comment(i, "Closed." + (note is null ? "" : " " + note), c.UserId, "Closed"));
            await NotifyAsync(c.Db, i, $"Closed by {await NameAsync(c.Db, c.UserId)}.", c.UserId, [i.RaisedById, i.OwnerUserId, i.CurrentHolderId]);
            return Result.Success();
        });

    /// <summary>The raiser or the holder reopens a resolved, closed or "won't fix" issue, saying why. It goes back to the holder.</summary>
    public Task<Result> ReopenAsync(int issueId, string? comment, byte[] rowVersion, int userId) =>
        ActAsync(issueId, rowVersion, userId, async c =>
        {
            var i = c.Issue;
            if ((i.RaisedById != c.UserId && i.CurrentHolderId != c.UserId) || i.Status is not ("Resolved" or "Closed" or "WontFix"))
                return Result.Fail("Only the person who raised it or its holder can reopen a finished issue.");
            var why = Clean(comment);
            if (why is null) return Result.Fail("Say why the issue is reopened.");
            if (why.Length > MaxCommentLength) return Result.Fail($"A comment can have at most {MaxCommentLength} characters.");
            Audit(c.Db, i, "Status", i.Status, "Reopened | " + why, c.UserId);
            i.Status = "Reopened";
            i.ClosedAt = null;
            i.ClosedById = null;
            i.DueDate = Today.AddDays(IssueTexts.DefaultDays(i.Severity));
            c.Db.ActivityIssueComments.Add(Comment(i, "Reopened: " + why, c.UserId, "Reopened"));
            await NotifyAsync(c.Db, i, $"Reopened by {await NameAsync(c.Db, c.UserId)}: \"{Short(why)}\"", c.UserId, [i.CurrentHolderId, i.OwnerUserId, i.RaisedById]);
            return Result.Success();
        });

    /// <summary>The holder decides not to act on an open issue, with the reason.</summary>
    public Task<Result> WontFixAsync(int issueId, string? reason, byte[] rowVersion, int userId) =>
        ActAsync(issueId, rowVersion, userId, async c =>
        {
            var i = c.Issue;
            if (i.CurrentHolderId != c.UserId || !IssueTexts.IsOpen(i.Status)) return Result.Fail("Only the person holding an open issue can mark it \"won't fix\".");
            var why = Clean(reason);
            if (why is null) return Result.Fail("Say why the issue will not be fixed.");
            if (why.Length > MaxCommentLength) return Result.Fail($"A reason can have at most {MaxCommentLength} characters.");
            Audit(c.Db, i, "Status", i.Status, "WontFix | " + why, c.UserId);
            i.Status = "WontFix";
            i.ClosedAt = DateTime.Now;
            i.ClosedById = c.UserId;
            c.Db.ActivityIssueComments.Add(Comment(i, "Won't fix: " + why, c.UserId, "WontFix"));
            await NotifyAsync(c.Db, i, $"Marked \"won't fix\" by {await NameAsync(c.Db, c.UserId)}: \"{Short(why)}\"", c.UserId, [i.RaisedById, i.OwnerUserId]);
            return Result.Success();
        });

    // ============================================================ automatic escalation

    private static readonly SemaphoreSlim EscalationGate = new(1, 1);
    private static DateTime _lastEscalationRun = DateTime.MinValue;

    /// <summary>
    /// Escalates the open issues past their due date (projects that have not ended). It runs when the issue pages, the tracker or
    /// the Inbox open, at most once every ten minutes for the whole app (the app has no background jobs).
    /// </summary>
    /// <remarks>
    /// With escalation off (alter_39, the default) nothing moves: <see cref="RemindOverdueAsync"/> reminds the holder (and the owner)
    /// of each overdue issue instead, at most once a day per issue.
    /// </remarks>
    public async Task EscalateOverdueAsync(bool force = false)
    {
        if (!force && DateTime.Now - _lastEscalationRun < TimeSpan.FromMinutes(10)) return;
        if (!await EscalationGate.WaitAsync(0)) return;
        try
        {
            _lastEscalationRun = DateTime.Now;
            if (!await EscalationOnAsync()) { await RemindOverdueAsync(); return; }
            await using var db = await factory.CreateDbContextAsync();
            var today = Today;
            List<int> ids;
            try
            {
                ids = await db.ActivityIssues.AsNoTracking()
                    .Where(i => i.DueDate != null && i.DueDate < today
                                && IssueTexts.OpenStatuses.Contains(i.Status))
                    .Select(i => i.IssueId).ToListAsync();
            }
            catch (SqlException ex) when (MissingTable(ex)) { return; }

            foreach (var id in ids)
            {
                await using var one = await factory.CreateDbContextAsync();
                var issue = await one.ActivityIssues.FirstOrDefaultAsync(i => i.IssueId == id);
                if (issue is null || await EndedOnAsync(one, issue.ProjectId) is not null) continue;
                await using var tx = await one.Database.BeginTransactionAsync();
                var result = await EscalateCoreAsync(one, issue, null, $"It was due on {issue.DueDate:dd MMM yyyy}.");
                if (result.Ok && (await one.TrySaveAsync()).Ok) await tx.CommitAsync();
            }
        }
        finally { EscalationGate.Release(); }
    }

    // ============================================================ ask the project manager (alter_40)

    /// <summary>
    /// The holder of an open issue (not a project manager) passes it to a project manager on the project team, with a note. The issue
    /// becomes "With project manager" and waits for them to accept it, with a new due date by its severity. Never automatic.
    /// </summary>
    public Task<Result> AskProjectManagerAsync(int issueId, int managerId, string? note, byte[] rowVersion, int userId) =>
        ActAsync(issueId, rowVersion, userId, async c =>
        {
            var i = c.Issue;
            if (i.CurrentHolderId != c.UserId) return Result.Fail("Only the person who holds the issue can ask the project manager.");
            if (!IssueTexts.IsOpen(i.Status) || i.Status == "WithPM") return Result.Fail("This issue is not open, or is already with the project manager.");
            var managers = await ProjectManagersAsync(c.Db, i.ProjectId);
            if (managers.Contains(c.UserId)) return Result.Fail("You are a project manager of this project: accept the issue and work on it, or send a request to main office.");
            if (managers.Count == 0) return Result.Fail("This project has no project manager on its team. Add one on the Project team page.");
            if (!managers.Contains(managerId)) return Result.Fail("Choose a project manager of this project.");
            var why = Clean(note);
            if (why is null) return Result.Fail("Write why you ask the project manager.");
            if (why.Length > MaxCommentLength) return Result.Fail($"A note can have at most {MaxCommentLength} characters.");

            var fromName = await NameAsync(c.Db, c.UserId);
            var toName = await NameAsync(c.Db, managerId);
            var before = $"{IssueTexts.StatusLabel(i.Status)}; holder {fromName}; due {i.DueDate:yyyy-MM-dd}";
            i.CurrentHolderId = managerId;
            i.Status = "WithPM";
            i.DueDate = Today.AddDays(IssueTexts.DefaultDays(i.Severity));
            Audit(c.Db, i, "AskPM", before, $"With project manager; holder {toName}; due {i.DueDate:yyyy-MM-dd} | {why}", c.UserId);
            c.Db.ActivityIssueComments.Add(Comment(i, $"Asked the project manager {toName} to take it. {why}", c.UserId, "WithPM"));
            await NotifyAsync(c.Db, i, $"{fromName} asks you to take \"{i.Title}\": {Short(why).TrimEnd('.')}. It waits for you to accept it.", c.UserId, [managerId]);
            await NotifyAsync(c.Db, i, $"{fromName} passed \"{i.Title}\" to the project manager {toName}.", c.UserId, [i.OwnerUserId]);
            return Result.Success();
        });

    // ============================================================ escalation on/off (alter_39)

    public const string EscalationOffText = "Escalation is switched off. An overdue issue stays with its holder; a project manager of the project can give it to someone else.";
    public const string OverduePrefix = "Overdue: ";

    private static bool? _escalationOn;
    private static DateTime _escalationReadAt = DateTime.MinValue;

    /// <summary>
    /// Whether issue escalation is on for the company (ActivityIssueSettings, alter_39). Off by default, and off while the table is
    /// missing. Read again at most every 30 seconds.
    /// </summary>
    public async Task<bool> EscalationOnAsync()
    {
        if (_escalationOn is bool cached && DateTime.Now - _escalationReadAt < TimeSpan.FromSeconds(30)) return cached;
        await using var db = await factory.CreateDbContextAsync();
        bool on;
        try
        {
            on = await db.Database.SqlQueryRaw<bool>("SELECT TOP (1) EscalationOn AS Value FROM dbo.ActivityIssueSettings ORDER BY SettingId").FirstOrDefaultAsync();
        }
        catch (SqlException ex) when (MissingTable(ex)) { on = false; }
        _escalationOn = on;
        _escalationReadAt = DateTime.Now;
        return on;
    }

    /// <summary>The setting row exists (alter_39 was run).</summary>
    public async Task<bool> EscalationSettingReadyAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Database.SqlQueryRaw<int>("SELECT CASE WHEN OBJECT_ID(N'dbo.ActivityIssueSettings', N'U') IS NULL THEN 0 ELSE 1 END AS Value").SingleAsync() == 1;
    }

    /// <summary>Main office turns escalation on or off (administrators, on the Activity reporting settings page). Written to the audit log.</summary>
    public async Task<Result> SetEscalationAsync(bool on, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var isAdmin = await db.Users.AnyAsync(u => u.UserId == userId && u.IsActive && u.Role.RoleName == AppPages.AdminRole);
        if (!isAdmin) return Result.Fail("Only an administrator can turn issue escalation on or off.");
        if (!await EscalationSettingReadyAsync()) return Result.Fail("The database needs ngo_procurement_alter_39_issue_escalation_setting.sql first.");
        var before = await EscalationOnAsync();
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE dbo.ActivityIssueSettings SET EscalationOn = {0}, UpdatedById = {1}, UpdatedAt = SYSDATETIME();
            IF @@ROWCOUNT = 0 INSERT INTO dbo.ActivityIssueSettings (SettingId, EscalationOn, UpdatedById, UpdatedAt) VALUES (1, {0}, {1}, SYSDATETIME());
            """, on, userId);
        db.AuditLogs.Add(new AuditLog
        {
            TableName = "ActivityIssueSettings", RecordId = 1, Action = "Escalation",
            OldValue = before ? "On" : "Off", NewValue = on ? "On" : "Off", ChangedById = userId, ChangedAt = DateTime.Now
        });
        await db.SaveChangesAsync();
        _escalationOn = on;
        _escalationReadAt = DateTime.Now;
        return Result.Success();
    }

    /// <summary>A project manager on the project team (active, by role), or whoever may edit the tracker.</summary>
    private async Task<bool> IsManagerAsync(ErbDbContext db, int projectId, int userId) =>
        (await ProjectManagersAsync(db, projectId)).Contains(userId) || await SeesAllAsync(userId);

    /// <summary>
    /// Escalation off: an Inbox reminder to the holder and the owner of every open overdue issue (projects that have not ended), at
    /// most once a day per person and issue. It is an issue notice (DocType 'IS') whose text starts with "Overdue: "; the check and the
    /// insert run in one statement under a key-range lock, so two pages opening at the same moment add it once.
    /// </summary>
    public async Task<int> RemindOverdueAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var today = Today;
        List<ActivityIssue> overdue;
        try
        {
            overdue = await db.ActivityIssues.AsNoTracking()
                .Where(i => i.DueDate != null && i.DueDate < today
                            && IssueTexts.OpenStatuses.Contains(i.Status))
                .ToListAsync();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return 0; }
        var made = 0;
        var start = DateTime.Today;
        foreach (var i in overdue)
        {
            if (await EndedOnAsync(db, i.ProjectId) is not null) continue;
            var people = new[] { i.CurrentHolderId, i.OwnerUserId }.Where(p => p is not null).Select(p => p!.Value).Distinct().ToList();
            var allowed = await ProjectScope.WhoSeesAsync(db, i.ProjectId, people);
            var text = $"{OverduePrefix}\"{i.Title}\" was due on {i.DueDate:dd MMM yyyy}"
                       + (IssueTexts.AwaitsHolder(i.Status) ? ". It waits for you to accept it." : ". Update it, resolve it, or change its due date.");
            if (text.Length > 500) text = text[..499] + "…";
            foreach (var userId in people.Where(allowed.Contains))
                made += await db.Database.ExecuteSqlRawAsync("""
                    INSERT INTO dbo.WorkflowNotices (UserId, InstanceId, DocType, DocumentId, Message, CreatedAt)
                    SELECT {0}, NULL, {1}, {2}, {3}, SYSDATETIME()
                    WHERE NOT EXISTS (SELECT 1 FROM dbo.WorkflowNotices WITH (UPDLOCK, HOLDLOCK)
                                      WHERE UserId = {0} AND DocType = {1} AND DocumentId = {2} AND CreatedAt >= {4} AND Message LIKE N'Overdue: %');
                    """, userId, NoticeType, i.IssueId, text, start);
        }
        return made;
    }

    /// <summary>The open overdue issues of a project, most serious first (the Activity dashboard). Only on a project the user may see.</summary>
    public async Task<List<IssueCard>> GetOverdueAsync(int projectId, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return new();
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            var today = Today;
            var issues = await db.ActivityIssues.AsNoTracking()
                .Where(i => i.ProjectId == projectId && i.DueDate != null && i.DueDate < today
                            && IssueTexts.OpenStatuses.Contains(i.Status))
                .ToListAsync();
            return (await CardsAsync(db, issues)).OrderByDescending(c => Array.IndexOf(IssueTexts.Severities, c.Issue.Severity))
                .ThenBy(c => c.Issue.DueDate).ToList();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }

    /// <summary>Whether the user may give the project's issues to another team member, and the active team to choose from.</summary>
    public async Task<(bool May, List<IssuePerson> Team)> ReassignOptionsAsync(int projectId, int userId)
    {
        if (await EscalationOnAsync() || !await scope.CanSeeAsync(userId, projectId)) return (false, new());
        await using var db = await factory.CreateDbContextAsync();
        if (await EndedOnAsync(db, projectId) is not null || !await IsManagerAsync(db, projectId, userId)) return (false, new());
        var team = await (from m in db.ProjectTeamMembers.AsNoTracking()
                          join u in db.Users on m.UserId equals u.UserId
                          where m.ProjectId == projectId && m.IsActive && u.IsActive
                          orderby u.FullName
                          select new IssuePerson(u.UserId, u.FullName)).Distinct().ToListAsync();
        return (true, team);
    }

    /// <summary>
    /// Escalation off: a project manager of the project (or whoever may edit the tracker) gives an open issue to another active team
    /// member. The new holder gets a new due date by the severity. Written to the issue's history and the audit log; the new holder,
    /// the previous one, the raiser and the owner get a notice.
    /// </summary>
    public Task<Result> ReassignAsync(int issueId, int newHolderId, string? note, byte[] rowVersion, int userId) =>
        ActAsync(issueId, rowVersion, userId, async c =>
        {
            if (await EscalationOnAsync()) return Result.Fail("Escalation is on: the issue moves up through escalation. Giving it to someone else is for when escalation is off.");
            var i = c.Issue;
            if (!IssueTexts.IsOpen(i.Status)) return Result.Fail("Only an open issue can be given to someone else.");
            if (!await IsManagerAsync(c.Db, i.ProjectId, c.UserId)) return Result.Fail("Only a project manager of this project can give an issue to someone else.");
            if (newHolderId == i.CurrentHolderId) return Result.Fail("This person already holds the issue.");
            var onTeam = await (from m in c.Db.ProjectTeamMembers join u in c.Db.Users on m.UserId equals u.UserId
                                where m.ProjectId == i.ProjectId && m.UserId == newHolderId && m.IsActive && u.IsActive select m).AnyAsync();
            if (!onTeam) return Result.Fail("Choose an active member of the project team.");
            var why = Clean(note);
            if (why?.Length > MaxCommentLength) return Result.Fail($"A note can have at most {MaxCommentLength} characters.");

            var previous = i.CurrentHolderId;
            var fromName = previous is null ? "nobody" : await NameAsync(c.Db, previous);
            var toName = await NameAsync(c.Db, newHolderId);
            var byName = await NameAsync(c.Db, c.UserId);
            var oldDue = i.DueDate;
            i.CurrentHolderId = newHolderId;
            i.DueDate = Today.AddDays(IssueTexts.DefaultDays(i.Severity));
            Audit(c.Db, i, "Reassign", $"holder {fromName}; due {oldDue:yyyy-MM-dd}", $"holder {toName}; due {i.DueDate:yyyy-MM-dd}" + (why is null ? "" : " | " + why), c.UserId);
            c.Db.ActivityIssueComments.Add(Comment(i, $"Gave the issue to {toName} (it was with {fromName}), due {i.DueDate:dd MMM yyyy}." + (why is null ? "" : " " + why), c.UserId, null));
            await NotifyAsync(c.Db, i, $"{byName} gave you \"{i.Title}\", due {i.DueDate:dd MMM yyyy}." + (IssueTexts.AwaitsHolder(i.Status) ? " It waits for you to accept it." : ""), c.UserId, [newHolderId]);
            await NotifyAsync(c.Db, i, $"{byName} gave \"{i.Title}\" to {toName}.", c.UserId, new[] { previous, i.RaisedById, i.OwnerUserId }.Where(p => p != newHolderId));
            return Result.Success();
        });

    // ============================================================ files

    /// <summary>Adds a file to an issue: anyone who may comment on it.</summary>
    public async Task<Result> AddFileAsync(int issueId, IBrowserFile file, int userId)
    {
        var detail = await GetAsync(issueId, userId);
        if (detail is null || !detail.MayComment) return Result.Fail("Only the project team and the people of this issue can add files.");
        if (detail.Documents.Count() >= MaxFiles) return Result.Fail($"At most {MaxFiles} files can be attached.");
        var (saved, path) = await files.SaveAsync($"issues/{issueId}", file);
        if (!saved.Ok) return saved;
        await using var db = await factory.CreateDbContextAsync();
        var name = Path.GetFileName(file.Name);
        db.IssueAttachments.Add(new IssueAttachment
        {
            IssueId = issueId, FileName = name.Length > 260 ? name[^260..] : name, FilePath = path!, UploadedById = userId, UploadedAt = DateTime.Now
        });
        var result = await db.TrySaveAsync();
        if (!result.Ok) await files.DeleteAsync(path!);
        return result;
    }

    /// <summary>Removes a file: only the person who added it, while the project has not ended.</summary>
    public async Task<Result> DeleteFileAsync(int attachmentId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.IssueAttachments.FirstOrDefaultAsync(f => f.AttachmentId == attachmentId);
        if (row is null) return Result.Success();
        if (row.UploadedById != userId) return Result.Fail("Only the person who added a file can remove it.");
        var projectId = await db.ActivityIssues.Where(i => i.IssueId == row.IssueId).Select(i => i.ProjectId).FirstAsync();
        if (await scope.BlockedAsync(userId, projectId) is { } noAccess) return noAccess;
        if (await EndedOnAsync(db, projectId) is { } ended) return Result.Fail(ended);
        var path = row.FilePath;
        db.IssueAttachments.Remove(row);
        var result = await db.TrySaveAsync();
        if (result.Ok) await files.DeleteAsync(path);
        return result;
    }

    /// <summary>The file and its issue, when the user may see the issue (voice notes, alter_33).</summary>
    public async Task<(IssueAttachment File, IssueDetail Detail)?> FileForAsync(int attachmentId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.IssueAttachments.AsNoTracking().FirstOrDefaultAsync(f => f.AttachmentId == attachmentId);
        if (row is null) return null;
        var detail = await GetAsync(row.IssueId, userId);
        return detail is null ? null : (row, detail);
    }

    /// <summary>The stored path of a file, when the user may see its issue (the download address).</summary>
    public async Task<string?> FilePathAsync(int attachmentId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.IssueAttachments.AsNoTracking().FirstOrDefaultAsync(f => f.AttachmentId == attachmentId);
        if (row is null) return null;
        var issue = await db.ActivityIssues.AsNoTracking().FirstAsync(i => i.IssueId == row.IssueId);
        return await MaySeeAsync(db, issue, userId) ? row.FilePath : null;
    }

    /// <summary>Of the issues of a user's notices, the ones whose project the user may no longer see (ProjectScope, alter_34).</summary>
    public static async Task<HashSet<int>> OutOfScopeNoticesAsync(ErbDbContext db, IReadOnlyCollection<int> issueIds, int userId)
    {
        try
        {
            var projects = await db.ActivityIssues.AsNoTracking().Where(i => issueIds.Contains(i.IssueId)).Select(i => new { i.IssueId, i.ProjectId }).ToListAsync();
            var hidden = new HashSet<int>();
            foreach (var g in projects.GroupBy(p => p.ProjectId))
                if (!(await ProjectScope.WhoSeesAsync(db, g.Key, [userId])).Contains(userId))
                    foreach (var p in g) hidden.Add(p.IssueId);
            return hidden;
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }

    /// <summary>The issue numbers of notices (the Inbox).</summary>
    public static async Task<Dictionary<int, string>> NumbersAsync(ErbDbContext db, IReadOnlyCollection<int> ids)
    {
        try
        {
            return await db.ActivityIssues.AsNoTracking().Where(i => ids.Contains(i.IssueId)).ToDictionaryAsync(i => i.IssueId, i => i.IssueNumber);
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }
}
